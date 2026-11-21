# -*- coding: utf-8 -*-
# C1 阶段测试：C1-1 .. C1-7。夹具全部位于仓库外 Temp 目录；不修改生产脚本，不注入环境变量钩子。
import json, os, shutil, subprocess
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119")
SCRIPT_NEW = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
SCRIPT_OLD = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1"
GITSKELETON = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119\case19-full\.git")
PS = "powershell.exe"
UNIFIED = '已核验为正常项目文件或运行数据，仅记录不清理；保留既有扫描盲区，不作为安全结论或私有记忆违规判定'

def case(name):
    d = ROOT / name
    if d.exists(): shutil.rmtree(d)
    d.mkdir(parents=True)
    if GITSKELETON.exists(): shutil.copytree(GITSKELETON, d / ".git")
    return d

def w(d, rel, text):
    p = d / rel
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_bytes(text.encode("utf-8"))

def run(script, d, args=None):
    cmd = [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Path", str(d), "-Json"]
    if args: cmd += args
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    try:
        return json.loads(p.stdout)
    except Exception:
        return {"PARSE_FAIL": repr(p.stdout[:400]), "stderr": repr(p.stderr[:400])}

def finding(data, path):
    for f in data.get("findings", []):
        if f.get("path") == path: return f
    return None

def ck(tid, name, ok, detail):
    return {"id": tid, "name": name, "status": "PASS" if ok else "FAIL", "detail": detail}

results = []

# C1-1 hasKnowledge 判定：普通未知文件命中恰好2个知识词 -> P2 long-term-context-markers
d = case("c1_1"); w(d, "data.txt", "说明：跨会话复用 长期项目记忆。\n")
dn = run(SCRIPT_NEW, d); f = finding(dn, "data.txt")
results.append(ck("C1-1", "hasKnowledge判定(普通文件>=2触发P2)",
    bool(f and f["riskLevel"] == "P2" and "long-term-context-markers" in f["reason"]),
    {"risk": f and f["riskLevel"], "reason": f and f["reason"]}))

# C1-2 删除元描述抵消：同一文件旧脚本因 isRuleDefText 抵消为 INFO，新脚本仍 P2（核心对比）
rule_text = ("知识特征词包括 跨会话复用 长期项目记忆 私有记忆 工作日志。\n"
             "$knowledgeMarkers 与 minKnowledgeHits 定义阈值，Judge-File 使用判据维度与公共记忆副本检测。\n")
d = case("c1_2"); w(d, "tools/rule_def.json", rule_text)
do = run(SCRIPT_OLD, d); dn = run(SCRIPT_NEW, d)
fo = finding(do, "tools/rule_def.json"); fn = finding(dn, "tools/rule_def.json")
results.append(ck("C1-2", "删除元描述对知识证据的抵消(新旧对比)",
    bool(fo and fn and fo["riskLevel"] == "INFO" and fn["riskLevel"] == "P2"
         and "long-term-context-markers" in fn["reason"]),
    {"old_risk": fo and fo["riskLevel"], "new_risk": fn and fn["riskLevel"],
     "new_reason": fn and fn["reason"]}))

# C1-3 普通文件阈值2不变：1个知识词->INFO(第二类)，2个->P2
d = case("c1_3"); w(d, "tools/one.json", "私有记忆\n"); w(d, "tools/two.json", "私有记忆 工作日志\n")
dn = run(SCRIPT_NEW, d)
f1 = finding(dn, "tools/one.json"); f2 = finding(dn, "tools/two.json")
results.append(ck("C1-3", "普通文件阈值2保持不变",
    bool(f1 and f1["riskLevel"] == "INFO" and f2 and f2["riskLevel"] == "P2"
         and "long-term-context-markers" in f2["reason"]),
    {"one_risk": f1 and f1["riskLevel"], "two_risk": f2 and f2["riskLevel"]}))

# C1-4 业务文档阈值4不变：docs/下2个->INFO，4个->P2
d = case("c1_4"); w(d, "docs/biz2.md", "跨会话复用 长期项目记忆\n"); w(d, "docs/biz4.md", "跨会话复用 长期项目记忆 工作日志 决策留档\n")
dn = run(SCRIPT_NEW, d)
f2 = finding(dn, "docs/biz2.md"); f4 = finding(dn, "docs/biz4.md")
results.append(ck("C1-4", "业务文档阈值4保持不变",
    bool(f2 and f2["riskLevel"] == "INFO" and "business-doc-below-knowledge-threshold" in f2["reason"]
         and f4 and f4["riskLevel"] == "P2" and "long-term-context-markers" in f4["reason"]),
    {"biz2_risk": f2 and f2["riskLevel"], "biz2_reason": f2 and f2["reason"],
     "biz4_risk": f4 and f4["riskLevel"]}))

# C1-5 元描述只进入 basis：含元描述文件 basis 记录元描述，且风险由知识证据决定(P2)
d = case("c1_5"); w(d, "tools/rule_def.json", rule_text)
dn = run(SCRIPT_NEW, d); fn = finding(dn, "tools/rule_def.json")
has_basis = bool(fn and any("规则元描述词组" in b for b in fn.get("basis", [])))
results.append(ck("C1-5", "元描述只进入basis不参与风险判定",
    bool(has_basis and fn["riskLevel"] == "P2"),
    {"has_basis": has_basis, "basis": fn and fn.get("basis", []), "risk": fn and fn["riskLevel"]}))

# C1-6 统一 INFO 门禁表述：
#   确认单第5点要求统一 INFO 表述，第6点/停止条件要求第一类提前返回逻辑保持不变。
#   故正确断言 = 非第一类 INFO suggestion 全部统一 + 第一类 INFO suggestion 保持原值。
d = case("c1_6")
w(d, "AGENTS.md", "公共治理正文\n")
# 新契约 E_req：补齐必需公共基线，使夹具满足"基线齐备"前提（断言不变）
for _rel, _txt in {"README.md":"项目说明文档。\n","BACKLOG.md":"任务清单。\n","CHANGELOG.md":"变更记录。\n","LICENSE":"MIT License.\n","memory/MEMORY.md":"公共记忆索引。\n"}.items():
    if not (d / _rel).exists():
        (d / _rel).parent.mkdir(parents=True, exist_ok=True)
        w(d, _rel, _txt)
w(d, "tools/clean.ps1", "Write-Output 'ok'\n")
w(d, "docs/clean.md", "正常设计文档说明。\n")
w(d, "unity-project/ProjectSettings/ProjectVersion.txt", "6000.3.13f1\n")
dn = run(SCRIPT_NEW, d)
infos = [f for f in dn.get("findings", []) if f.get("riskLevel") == "INFO"]
non_first = [f for f in infos if f.get("classification") != "public-governance"]
first = [f for f in infos if f.get("classification") == "public-governance"]
non_first_unified = bool(non_first) and all(f.get("suggestion") == UNIFIED for f in non_first)
first_unchanged = bool(first) and all(f.get("suggestion") == "记录；如为预期修改无需处置" for f in first)
results.append(ck("C1-6", "统一INFO门禁表述(非第一类统一/第一类保持不变)",
    non_first_unified and first_unchanged,
    {"non_first_count": len(non_first),
     "non_first_distinct": sorted({f.get("suggestion") for f in non_first}),
     "first_count": len(first),
     "first_distinct": sorted({f.get("suggestion") for f in first})}))

# C1-7 第一类提前返回逻辑不变：正常->INFO；超限(-MaxContentBytes 5)->P2 over-size
d = case("c1_7"); w(d, "AGENTS.md", "公共治理正文\n")
dn = run(SCRIPT_NEW, d); f = finding(dn, "AGENTS.md")
dl = case("c1_7_limit"); w(dl, "AGENTS.md", "公共治理正文足够长\n")
dn2 = run(SCRIPT_NEW, dl, ["-MaxContentBytes", "5"]); fl = finding(dn2, "AGENTS.md")
results.append(ck("C1-7", "第一类文件提前返回逻辑保持不变",
    bool(f and f["riskLevel"] == "INFO" and f["classification"] == "public-governance"
         and fl and fl["riskLevel"] == "P2" and fl["scanStatus"] == "over-size"),
    {"normal": f and {"risk": f["riskLevel"], "class": f["classification"]},
     "oversize": fl and {"risk": fl["riskLevel"], "scan": fl["scanStatus"]}}))

report = {"phase": "C1", "total": len(results),
          "passed": sum(1 for r in results if r["status"] == "PASS"),
          "failed": sum(1 for r in results if r["status"] == "FAIL"), "results": results}
(ROOT / "c1-results.json").write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps(report, ensure_ascii=False, indent=2))
