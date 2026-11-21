import json, os, subprocess
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119")
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
PS = "powershell.exe"

def run(case, args=None, env_overrides=None, path=None):
    target = str(path) if path else str(ROOT / case)
    cmd = [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", SCRIPT, "-Path", target, "-Json"]
    if args: cmd += args
    env = os.environ.copy()
    if env_overrides:
        for k, v in env_overrides.items():
            if v is None: env.pop(k, None)
            else: env[k] = v
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=env)
    return json.loads(p.stdout), p.stderr, p.returncode

def finding(data, path):
    for f in data.get("findings", []):
        if f.get("path") == path: return f
    return None

def has_error(data, category):
    return any(e.get("category") == category for e in data.get("scanErrors", []))

def check(tid, name, ok, detail):
    return {"id": tid, "name": name, "status": "PASS" if ok else "FAIL", "detail": detail}

results = []

# ================= P0-1：第二类白名单不再豁免内容检测 =================
d,_,_ = run("p0-b1-secondclass-knowledge")
f=finding(d,"tools/config.json")
results.append(check("F01","第二类精确路径含私有记忆特征被检出",
    bool(f and f["riskLevel"]=="P2" and f["classification"]=="verified-project-file" and "long-term-context-markers" in f["reason"]),
    {"risk":f and f["riskLevel"],"class":f and f["classification"],"reason":f and f["reason"]}))

d,_,_ = run("p0-b2-secondclass-pattern-knowledge")
f=finding(d,"tools/helper.ps1")
results.append(check("F02","第二类路径模式含私有记忆特征被检出",
    bool(f and f["riskLevel"]=="P2" and "long-term-context-markers" in f["reason"]),
    {"risk":f and f["riskLevel"],"reason":f and f["reason"]}))

d,_,_ = run("p0-b3-secondclass-publiccopy")
f=finding(d,"tools/copy.json")
results.append(check("F03","第二类文件含公共记忆副本被检出",
    bool(f and f["riskLevel"]=="P1" and f.get("matchType") in ("sha256-identical","normalized-identical")),
    {"risk":f and f["riskLevel"],"match":f and f.get("matchType")}))

d,_,_ = run("p0-b4-secondclass-suspicious-name")
f=finding(d,"tools/private_memory_export.ps1")
results.append(check("F04","第二类文件名可疑特征被检出",
    bool(f and f["riskLevel"] in ("P1","P2") and f["riskLevel"]!="INFO"),
    {"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-b5-secondclass-normal")
f=finding(d,"tools/clean.ps1")
results.append(check("F05","第二类正常文件不误报",
    bool(f and f["riskLevel"]=="INFO" and f["classification"]=="verified-project-file" and f["scanStatus"]=="full"),
    {"risk":f and f["riskLevel"],"class":f and f["classification"]}))

d,_,_ = run("p0-b6-secondclass-unreadable")
f=finding(d,"tools/bad.ps1")
results.append(check("F06","第二类无法读取保留盲区判P2",
    bool(f and f["riskLevel"]=="P2" and f["scanStatus"]=="unparseable" and has_error(d,"file-parse-failed")),
    {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"]}))

d,_,_ = run("p0-b7-secondclass-oversize")
f=finding(d,"tools/big.ps1")
results.append(check("F07","第二类超限保留盲区判P2",
    bool(f and f["riskLevel"]=="P2" and f["scanStatus"]=="over-size" and d["stats"]["overSizeLimit"]>=1),
    {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"]}))

# ================= P0-2：AI 私有记忆目录识别 =================
d,_,_ = run("p0-d1-known-workbuddy")
f=finding(d,".workbuddy/memory/MEMORY.md")
results.append(check("G01","已知目录 .workbuddy/memory 检出",bool(f and f["riskLevel"] in ("P0","P1")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d2-known-workbuddy-ai")
f=finding(d,".workbuddy-ai/memory/notes.md")
results.append(check("G02","已知目录 .workbuddy-ai/memory 检出",bool(f and f["riskLevel"] in ("P0","P1")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d3-known-qoder")
f=finding(d,".qoder/memory/ctx.md")
results.append(check("G03","已知目录 .qoder/memory 检出",bool(f and f["riskLevel"] in ("P0","P1")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d4-variant-workbuddy2")
f=finding(d,".workbuddy2/memory/MEMORY.md")
results.append(check("G04","变体目录 .workbuddy2 检出",bool(f and f["riskLevel"] in ("P0","P1")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d5-variant-qodercn")
f=finding(d,".qoder-cn/memory/notes.md")
results.append(check("G05","变体目录 .qoder-cn 检出",bool(f and f["riskLevel"] in ("P0","P1")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d6-unknown-tool")
f=finding(d,".newai/memory/data.md")
results.append(check("G06","未知AI工具目录 .newai/memory 检出",
    bool(f and f["riskLevel"] in ("P0","P1","P2")),{"risk":f and f["riskLevel"]}))

d,_,_ = run("p0-d7-public-memory")
risks={p:(finding(d,p) or {}).get("riskLevel") for p in ["memory/MEMORY.md","memory/2026-11-19.md"]}
results.append(check("G07","公共memory/不误判私有记忆",
    risks["memory/MEMORY.md"]=="INFO" and risks["memory/2026-11-19.md"]=="INFO",risks))

d,_,_ = run("p0-d8-unity-runtime-memory")
risks={p:(finding(d,p) or {}).get("riskLevel") for p in
    ["unity-project/Assets/Scripts/CodexEntry.cs","unity-project/Assets/Art/ui_codex_childlike.png"]}
results.append(check("G08","Unity Runtime/Memory与游戏Codex资产不误报",
    risks["unity-project/Assets/Scripts/CodexEntry.cs"]=="INFO" and risks["unity-project/Assets/Art/ui_codex_childlike.png"]=="INFO",risks))

# ================= P1：哈希降级记录 =================
d,_,_ = run("p1-hash-degrade")
results.append(check("H01","正常文件哈希计算无降级",
    d["stats"]["copyDetectionDegraded"]==0 and d["stats"]["scanErrors"]==0,
    {"degraded":d["stats"]["copyDetectionDegraded"],"errors":d["stats"]["scanErrors"]}))

d,_,_ = run("p1-hash-degrade", env_overrides={"GUARD_TEST_INJECT_HASH_FAIL":"norm"})
norm_ok = d["stats"]["copyDetectionDegraded"]>=1 and has_error(d,"copy-detection-degraded")
results.append(check("H02","规范化哈希失败结构化记录",norm_ok,
    {"degraded":d["stats"]["copyDetectionDegraded"],"categories":[e["category"] for e in d["scanErrors"]]}))

d,_,_ = run("p1-hash-degrade", env_overrides={"GUARD_TEST_INJECT_HASH_FAIL":"para"})
para_ok = d["stats"]["copyDetectionDegraded"]>=1 and has_error(d,"copy-detection-degraded")
results.append(check("H03","段落哈希失败结构化记录",para_ok,
    {"degraded":d["stats"]["copyDetectionDegraded"],"categories":[e["category"] for e in d["scanErrors"]]}))

d,_,_ = run("p1-hash-degrade", env_overrides={"GUARD_TEST_INJECT_HASH_FAIL":"both"})
degrade_msgs=[e for e in d["scanErrors"] if e["category"]=="copy-detection-degraded"]
both_ok = (d["stats"]["copyDetectionDegraded"]>=2 and len(degrade_msgs)>=2
    and all("不得据此判定文件安全" in e["impact"] for e in degrade_msgs)
    and d["stats"]["scanStatus"]=="complete")  # 降级不中断整体扫描
results.append(check("H04","降级记录准确且不中断扫描",both_ok,
    {"degraded":d["stats"]["copyDetectionDegraded"],"msgs":len(degrade_msgs),"scan":d["stats"]["scanStatus"],
     "samples":[e["impact"] for e in degrade_msgs[:1]]}))

# ================= P2：repoPath 输出 =================
d,_,_ = run("p2-repopath-normal")
rp=d["stats"]["repoPath"]
results.append(check("I01","正常仓库repoPath非null",bool(rp) and rp.lower().endswith("p2-repopath-normal"),
    {"repoPath":rp}))

d,_,_ = run(None, path=ROOT/"p2 repo path with spaces")
rp=d["stats"]["repoPath"]
results.append(check("I02","带空格仓库路径repoPath正确",bool(rp) and "p2 repo path with spaces" in rp,
    {"repoPath":rp}))

d,_,_ = run("p2-non-git")
non_git_ok = ("repoPath" in d["stats"] and d["stats"].get("repoPath") is not None
    and has_error(d,"git-info-unavailable"))  # 非 git 输入：repoPath 正常输出且现有 git 错误处理保留
results.append(check("I03","非git输入现有错误处理保留",non_git_ok,
    {"repoPathSet":d["stats"].get("repoPath") is not None,
     "branch":d["stats"].get("branch"),
     "gitError":has_error(d,"git-info-unavailable")}))

report={"total":len(results),"executed":len(results),
    "passed":sum(1 for r in results if r["status"]=="PASS"),
    "failed":sum(1 for r in results if r["status"]=="FAIL"),
    "not_executed":0,"results":results}
(ROOT / "test-results-p0fix.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
print(json.dumps(report,ensure_ascii=False,indent=2))
