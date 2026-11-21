# -*- coding: utf-8 -*-
# C3 阶段测试：C3-1..C3-20 + COMBO-1/2。
# 夹具全部位于仓库外 Temp 目录；不修改生产脚本，不新增环境变量钩子。
# 注入仅沿用脚本既有的 GUARD_TEST_INJECT_HASH_FAIL（B-13 遗留，43 项回归依赖），本 runner 不改脚本。
import json, os, shutil, subprocess
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119")
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
GITSKELETON = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119\case19-full\.git")
PS = "powershell.exe"

# 一段足够长、无知识特征词的公共治理文本（作为副本基线）
BASE = ("本项目统一采用任务清单与变更记录治理方式，所有决策与进度写入公共文件供协作方查阅。"
        "第二段说明协作流程与验收边界，各工具共同遵守以保持事实来源一致。"
        "第三段记录任务认领与阶段交接，历史结论以公共记录为准长期有效。\n")
# 知识特征文本（用于触发 P2，避免 INFO 干扰四态读取——四态在 copyEvaluation 里读，与 risk 无关）
def case(name):
    d = ROOT / name
    if d.exists(): shutil.rmtree(d)
    d.mkdir(parents=True)
    if GITSKELETON.exists(): shutil.copytree(GITSKELETON, d / ".git")
    return d

def w(d, rel, text):
    p = d / rel
    p.parent.mkdir(parents=True, exist_ok=True)
    if isinstance(text, bytes): p.write_bytes(text)
    else: p.write_bytes(text.encode("utf-8"))

def full_baseline(d):
    # 新契约 E_req：补齐 6 个必需公共基线（AGENTS.md 由用例自行写入），使夹具满足"基线齐备"前提。
    # 仅用于"基线齐备"类场景；故意无基线(C3-7/COMBO-2)与故意损坏基线(C3-12/13)不调用。
    for rel, txt in {"README.md":"项目说明文档。\n","BACKLOG.md":"任务清单。\n",
                     "CHANGELOG.md":"变更记录。\n","LICENSE":"MIT License.\n",
                     "memory/MEMORY.md":"公共记忆索引。\n"}.items():
        if not (d / rel).exists(): w(d, rel, txt)

def run(d, env=None, args=None):
    cmd = [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", SCRIPT, "-Path", str(d), "-Json"]
    if args: cmd += args
    e = os.environ.copy()
    if env:
        for k, v in env.items():
            if v is None: e.pop(k, None)
            else: e[k] = v
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=e)
    try: return json.loads(p.stdout)
    except Exception: return {"PARSE_FAIL": repr(p.stdout[:300]), "stderr": repr(p.stderr[:300])}

def finding(d, path):
    for f in d.get("findings", []):
        if f.get("path") == path: return f
    return None

def ce(d, path):
    f = finding(d, path)
    return (f or {}).get("copyEvaluation")

def ck(tid, name, ok, detail):
    return {"id": tid, "name": name, "status": "PASS" if ok else "FAIL", "detail": detail}

results = []

# ---- C3-1..C3-3：结构化状态存在性（三种方法） ----
d = case("c3_base"); w(d, "AGENTS.md", BASE); w(d, "tools/copy.json", BASE)
r = run(d); ev = ce(r, "tools/copy.json")
results.append(ck("C3-1","三方法结构化状态均存在", bool(ev and set(ev["targetMethods"].keys())=={"sha256","normHash","paragraphHashes"}), {"targetMethods":ev and ev["targetMethods"]}))
results.append(ck("C3-2","每基线每方法状态记录(methods/comparisons)", bool(ev and len(ev["comparisons"])>=1 and set(ev["methods"].keys())=={"sha256","normHash","paragraphHashes"}), {"methods":ev and sorted(ev["methods"].keys()),"cmp0":ev and ev["comparisons"][0] if ev and ev["comparisons"] else None}))
results.append(ck("C3-3","状态取值合法(ok/failed/not-applicable/not-evaluated)", bool(ev and all(s in {"ok","failed","not-applicable","not-evaluated"} for s in ev["targetMethods"].values())), {"v":ev and ev["targetMethods"]}))

# ---- C3-4：sha256-identical → confirmed-copy ----
d = case("c3_sha"); w(d,"AGENTS.md",BASE); w(d,"tools/copy.json",BASE)
r = run(d); ev = ce(r,"tools/copy.json"); f = finding(r,"tools/copy.json")
results.append(ck("C3-4","SHA256相同→confirmed-copy且P1", bool(ev and ev["verdict"]=="confirmed-copy" and ev["matchType"]=="sha256-identical" and f["riskLevel"]=="P1"), {"verdict":ev and ev["verdict"],"matchType":ev and ev["matchType"],"risk":f and f["riskLevel"]}))

# ---- C3-5：normalized-identical（空白/换行不同）→ confirmed-copy ----
d = case("c3_norm"); w(d,"AGENTS.md",BASE)
# 规范化差异：行尾加空白 + 换行改 CRLF —— 规范化规则(合并空白/统一换行)后应与 BASE 一致，但 SHA 不同
copy_norm = "".join(line.rstrip("\n") + "   \r\n" for line in BASE.splitlines(keepends=True))
w(d,"tools/copy.json",copy_norm)
r = run(d); ev = ce(r,"tools/copy.json")
results.append(ck("C3-5","规范化相同→confirmed-copy", bool(ev and ev["verdict"]=="confirmed-copy" and ev["matchType"]=="normalized-identical"), {"verdict":ev and ev["verdict"],"matchType":ev and ev["matchType"]}))

# ---- C3-6：无匹配且基线可比 → no-match-complete ----
d = case("c3_nomatch"); w(d,"AGENTS.md",BASE); full_baseline(d); w(d,"tools/clean.json","完全无关的其他内容说明文本。\n")
r = run(d); ev = ce(r,"tools/clean.json")
results.append(ck("C3-6","无匹配+基线齐备→no-match-complete", bool(ev and ev["verdict"]=="no-match-complete"), {"verdict":ev and ev["verdict"],"reason":ev and ev["reason"]}))

# ---- C3-7：无基线 → not-evaluated ----
d = case("c3_nobase"); w(d,"tools/clean.json","普通内容说明文本。\n")
r = run(d); ev = ce(r,"tools/clean.json")
results.append(ck("C3-7","无基线→not-evaluated", bool(ev and ev["verdict"]=="not-evaluated"), {"verdict":ev and ev["verdict"]}))

# ---- C3-8：norm 注入失败 → targetMethods.normHash=failed ----
d = case("c3_inj_norm"); w(d,"AGENTS.md",BASE); w(d,"tools/clean.json","无关内容说明。\n")
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"norm"}); ev = ce(r,"tools/clean.json")
results.append(ck("C3-8","norm方法失败结构化标记", bool(ev and ev["targetMethods"]["normHash"]=="failed" and ev["methods"]["normHash"]["injected"] is True), {"tm":ev and ev["targetMethods"],"inj":ev and ev["methods"]["normHash"]["injected"]}))

# ---- C3-9：para 注入失败 → paragraphHashes=failed ----
d = case("c3_inj_para"); w(d,"AGENTS.md",BASE); w(d,"tools/clean.json","无关内容说明。\n")
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"para"}); ev = ce(r,"tools/clean.json")
results.append(ck("C3-9","para方法失败结构化标记", bool(ev and ev["targetMethods"]["paragraphHashes"]=="failed"), {"tm":ev and ev["targetMethods"]}))

# ---- C3-10：方法失败 → indeterminate ----
d = case("c3_indet"); w(d,"AGENTS.md",BASE); w(d,"tools/clean.json","无关内容说明。\n")
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); ev = ce(r,"tools/clean.json")
results.append(ck("C3-10","方法失败→indeterminate", bool(ev and ev["verdict"]=="indeterminate"), {"verdict":ev and ev["verdict"],"failedMethods":ev and ev["failedMethods"]}))

# ---- C3-11：indeterminate → P2（即使分类本应 INFO）----
d = case("c3_indet_p2"); w(d,"AGENTS.md",BASE); w(d,"tools/clean.ps1","Write-Output 'ok'\n")
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); f = finding(r,"tools/clean.ps1"); ev = ce(r,"tools/clean.ps1")
results.append(ck("C3-11","indeterminate→P2", bool(ev and ev["verdict"]=="indeterminate" and f and f["riskLevel"]=="P2"), {"verdict":ev and ev["verdict"],"risk":f and f["riskLevel"],"reason":f and f["reason"]}))

# ---- C3-12：SHA256失败不得静默转为no-match（注入仅norm，sha仍ok时确认sha不被降级）----
#     用"基线decode失败"构造 sha 方法失败：放一个无法UTF-8解码的 AGENTS.md 作为基线
d = case("c3_baseline_degrade")
# 非 BOM 开头的非法 UTF-8 字节，触发严格 UTF-8 解码失败（避免 \xff\xfe 被当成 UTF-16LE BOM）
w(d,"AGENTS.md", b"\x81\x82\x83bad bytes \xff\n")
w(d,"tools/clean.json","普通内容说明文本。\n")
r = run(d); ev = ce(r,"tools/clean.json")
results.append(ck("C3-12","基线解码失败→方法状态failed记录", bool(ev and ev["degradedBaselines"]>=1), {"degradedBaselines":ev and ev["degradedBaselines"],"degraded":r.get("stats",{}).get("copyDetectionDegraded")}))

# ---- C3-13：基线降级传播→受影响目标 indeterminate ----
results.append(ck("C3-13","基线降级传播至目标→indeterminate", bool(ev and ev["verdict"]=="indeterminate"), {"verdict":ev and ev["verdict"],"reason":ev and ev["reason"]}))

# ---- C3-14：已确认副本不被其他方法失败清除（sha相同 + norm注入失败）----
d = case("c3_confirm_vs_fail"); w(d,"AGENTS.md",BASE); w(d,"tools/copy.json",BASE)
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); ev = ce(r,"tools/copy.json"); f=finding(r,"tools/copy.json")
results.append(ck("C3-14","已确认副本不被失败清除(confirmed-copy优先)", bool(ev and ev["verdict"]=="confirmed-copy" and f and f["riskLevel"]=="P1"), {"verdict":ev and ev["verdict"],"risk":f and f["riskLevel"],"tm":ev and ev["targetMethods"]}))

# ---- C3-15：no-match-complete 仅在全部完成时允许（基线降级时禁止）----
d = case("c3_nomatch_forbid"); w(d,"AGENTS.md",BASE); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r_ok = run(d); ev_ok = ce(r_ok,"tools/clean.json")
d2 = case("c3_nomatch_forbid2"); w(d2,"AGENTS.md", b"\x81\x82\x83bad\n"); w(d2,"tools/clean.json","无关说明文本。\n")
r_bad = run(d2); ev_bad = ce(r_bad,"tools/clean.json")
results.append(ck("C3-15","no-match-complete门槛(降级时禁止)", bool(ev_ok and ev_ok["verdict"]=="no-match-complete" and ev_bad and ev_bad["verdict"]!="no-match-complete"), {"ok":ev_ok and ev_ok["verdict"],"degraded":ev_bad and ev_bad["verdict"]}))

# ---- C3-16：逐基线逐方法比较结果完整（comparisons[].methods 三键）----
d = case("c3_cmp_detail")
w(d,"AGENTS.md",BASE); w(d,"README.md",BASE+"补充段落说明用于构造第二个基线来源，保持文本长度足够以生成段落指纹。\n"); w(d,"tools/clean.json","无关说明文本。\n")
r = run(d); ev = ce(r,"tools/clean.json")
all_three = bool(ev and all(set(c["methods"].keys())=={"sha256","normHash","paragraphHashes"} for c in ev["comparisons"]))
results.append(ck("C3-16","逐基线逐方法比较完整", all_three and len(ev["comparisons"])>=2, {"cmp_count":ev and len(ev["comparisons"]),"sample":ev and ev["comparisons"][0] if ev and ev["comparisons"] else None}))

# ---- C3-17：实际降级传播全局 scanStatus=partial（基线decode失败，无注入）----
# baseline-decode-failed 计入 Register-ActualCopyDegradation；但 .md 解码失败同时产生 file-parse-failed→P2，scanStatus 由降级标志置 partial
results.append(ck("C3-17","实际降级→全局scanStatus=partial", bool(r_bad["stats"]["scanStatus"]=="partial"), {"scanStatus":r_bad["stats"]["scanStatus"],"reason":r_bad["stats"]["scanStatusReason"]}))

# ---- C3-18：测试注入不改变全局 scanStatus（H04语义保持）----
d = case("c3_inj_status"); w(d,"AGENTS.md",BASE); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r_inj = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"})
results.append(ck("C3-18","测试注入不改变全局scanStatus", bool(r_inj["stats"]["scanStatus"]=="complete"), {"scanStatus":r_inj["stats"]["scanStatus"],"degraded":r_inj["stats"]["copyDetectionDegraded"]}))

# ---- C3-19：JSON保留所有既有字段 + 新增字段 ----
legacy = {"scanTime","repoPath","branch","ruleVersion","parameters","totalFiles","fullyScanned","metadataScanned","notScanned","unparseable","overSizeLimit","overDepthDirs","excludedDirs","scanComplete","scanStatus","scanStatusReason","timeLimitReached","fileCountLimitReached","enumerationFailures","scanErrors","unscannedRanges","copyDetectionDegraded","gitOptionalLocksRestored","p0","p1","p2","info"}
newst = {"copyMethodFailures","copyVerdicts"}
results.append(ck("C3-19","JSON既有统计字段全保留+新字段", bool(legacy.issubset(set(r["stats"].keys())) and newst.issubset(set(r["stats"].keys())) and "copyEvaluation" in finding(r,"tools/clean.json")), {"missing_legacy":sorted(legacy-set(r["stats"].keys())),"new":sorted(newst)}))

# ---- C3-20：四态统计计数存在且自洽 ----
cv = r["stats"]["copyVerdicts"]
results.append(ck("C3-20","四态统计字段完整", bool(set(cv.keys())=={"confirmedCopy","noMatchComplete","indeterminate","notEvaluated"} and all(isinstance(v,int) for v in cv.values())), {"copyVerdicts":cv}))

# ---- COMBO-1：confirmed-copy + 注入失败同时存在，副本仍P1且confirmed优先 ----
d = case("combo1"); w(d,"AGENTS.md",BASE); full_baseline(d); w(d,"tools/copy.json",BASE)
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); ev = ce(r,"tools/copy.json"); f=finding(r,"tools/copy.json")
results.append(ck("COMBO-1","强副本+全局降级→confirmed优先P1", bool(ev and ev["verdict"]=="confirmed-copy" and f["riskLevel"]=="P1" and r["stats"]["scanStatus"]=="complete"), {"verdict":ev and ev["verdict"],"risk":f and f["riskLevel"],"scan":r["stats"]["scanStatus"]}))

# ---- COMBO-2：无基线 + 注入失败 → 仍 not-evaluated（不得误升级）----
d = case("combo2"); w(d,"tools/clean.json","无关说明文本。\n")
r = run(d, env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); ev = ce(r,"tools/clean.json")
results.append(ck("COMBO-2","无基线+注入→not-evaluated", bool(ev and ev["verdict"]=="not-evaluated"), {"verdict":ev and ev["verdict"],"reason":ev and ev["reason"]}))

report={"phase":"C3","total":len(results),"passed":sum(1 for x in results if x["status"]=="PASS"),"failed":sum(1 for x in results if x["status"]=="FAIL"),"results":results}
(ROOT/"c3-results.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
print(json.dumps(report,ensure_ascii=False,indent=2))
