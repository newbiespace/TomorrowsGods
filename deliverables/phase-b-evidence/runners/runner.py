import json, os, subprocess
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119")
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
PS = "powershell.exe"

def run(case, args=None, env_overrides=None, path_prefix=None):
    cmd = [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", SCRIPT,
           "-Path", str(ROOT / case), "-Json"]
    if args:
        cmd += args
    env = os.environ.copy()
    if env_overrides:
        for k, v in env_overrides.items():
            if v is None:
                env.pop(k, None)
            else:
                env[k] = v
    if path_prefix:
        env["PATH"] = path_prefix + os.pathsep + env.get("PATH", "")
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=env)
    data = json.loads(p.stdout)
    return data, p.stderr, p.returncode

def finding(data, path):
    for f in data.get("findings", []):
        if f.get("path") == path:
            return f
    return None

def has_error(data, category):
    return any(e.get("category") == category for e in data.get("scanErrors", []))

def check(tid, name, ok, detail):
    return {"id": tid, "name": name, "status": "PASS" if ok else "FAIL", "detail": detail}

results = []

d,_,_ = run("case01-whitelist-normal")
f=finding(d,"AGENTS.md")
results.append(check("T01","白名单正常文件", bool(f and f["riskLevel"]=="INFO" and f["classification"]=="public-governance" and f["scanStatus"]=="full" and d["stats"]["scanStatus"]=="complete"), {"risk":f and f["riskLevel"],"class":f and f["classification"],"scan":f and f["scanStatus"],"summary":d["summary"]}))

d,_,_ = run("case02-whitelist-oversize")
f=finding(d,"AGENTS.md")
results.append(check("T02","白名单超限文件", bool(f and f["riskLevel"]=="P2" and f["classification"]=="public-governance" and f["scanStatus"]=="over-size"), {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"],"summary":d["summary"]}))

d,_,_ = run("case03-whitelist-unparseable")
f=finding(d,"AGENTS.md")
results.append(check("T03","白名单无法解析", bool(f and f["riskLevel"]=="P2" and f["scanStatus"]=="unparseable" and has_error(d,"file-parse-failed")), {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"],"errors":[e["category"] for e in d["scanErrors"]]}))

d,_,_ = run("case04-secondclass-normal")
f=finding(d,"tools/ci-local-gate.ps1")
results.append(check("T04","第二类正常文件", bool(f and f["riskLevel"]=="INFO" and f["classification"]=="verified-project-file" and f["scanStatus"]=="full"), {"risk":f and f["riskLevel"],"class":f and f["classification"],"scan":f and f["scanStatus"]}))

d,_,_ = run("case05-secondclass-oversize")
f=finding(d,"tools/ci-local-gate.ps1")
results.append(check("T05","第二类超限文件", bool(f and f["riskLevel"]=="P2" and f["scanStatus"]=="over-size"), {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"]}))

d,_,_ = run("case06-secondclass-unparseable")
f=finding(d,"tools/ci-local-gate.ps1")
results.append(check("T06","第二类无法解析", bool(f and f["riskLevel"]=="P2" and f["scanStatus"]=="unparseable"), {"risk":f and f["riskLevel"],"scan":f and f["scanStatus"]}))

d,_,_ = run("case07-filecount", ["-MaxFileCount","3"])
results.append(check("T07","文件数量限制", bool(d["stats"]["fileCountLimitReached"] and d["stats"]["scanStatus"]=="partial" and d["stats"]["totalFiles"]<=3 and d["stats"]["unscannedRanges"]>0), {"totalFiles":d["stats"]["totalFiles"],"scan":d["stats"]["scanStatus"],"unscanned":d["stats"]["unscannedRanges"]}))

d,_,_ = run("case08-time-limit", ["-MaxExecutionTimeSec","0"])
results.append(check("T08","执行时间限制", bool(d["stats"]["timeLimitReached"] and d["stats"]["scanStatus"]=="partial" and d["stats"]["unscannedRanges"]>0), {"scan":d["stats"]["scanStatus"],"time":d["stats"]["timeLimitReached"],"unscanned":d["stats"]["unscannedRanges"]}))

d,_,_ = run("case09-enumfail")
enum_ok = has_error(d,"directory-enumeration-failed") and d["stats"]["scanStatus"]=="failed"
results.append(check("T09","目录枚举异常", enum_ok, {"scan":d["stats"]["scanStatus"],"errors":[e["category"] for e in d["scanErrors"]]}))

d,_,_ = run("case10-exclude-paths")
excluded = d.get("excludedPaths", [])
scan_paths = [f["path"] for f in d.get("findings", [])]
results.append(check("T10","精确排除路径", any(x.startswith(".git ") for x in excluded) and any(x.startswith("unity-project/Library ") for x in excluded) and not any(x.startswith(("docs/Logs ","tools/Temp ","docs/Library ")) for x in excluded) and "docs/Logs/MEMORY_context.md" in scan_paths and "tools/Temp/MEMORY_context.md" in scan_paths and "docs/Library/MEMORY_context.md" in scan_paths, {"excluded":excluded,"scanned_same_names":[p for p in scan_paths if "MEMORY_context.md" in p]}))

d,_,_ = run("case11-depth-highrisk-on")
deep_default = finding(d,".claude/a/b/c/d/e/f/memory.md")
results.append(check("T11a","普通深度上限关闭额外深入", deep_default is None and any(".claude" in x for x in d.get("overDepthPaths", [])), {"deep_finding":bool(deep_default),"overDepth":d.get("overDepthPaths",[])}))
d,_,_ = run("case11-depth-highrisk-on", ["-DeepScanHighRisk"])
deep_on = finding(d,".claude/a/b/c/d/e/f/memory.md")
results.append(check("T11b","高风险深度开关生效", bool(deep_on and any(".claude/a/b/c/d/e/f/g/h" in x for x in d.get("overDepthPaths", []))), {"deep_finding":bool(deep_on),"overDepth":d.get("overDepthPaths",[])}))

d,_,_ = run("case12-nested-highrisk")
c1=finding(d,"sub/.claude/memory.md"); c2=finding(d,"sub/.QODER/memory/notes.md"); fp=finding(d,"docs/foo.claude.md")
results.append(check("T12","嵌套高风险与大小写", bool(c1 and c2 and c1["riskLevel"]=="P1" and c2["riskLevel"]=="P1" and fp and fp["riskLevel"]!="P1"), {"claude":c1 and c1["riskLevel"],"qoder":c2 and c2["riskLevel"],"filename_only":fp and fp["riskLevel"]}))

d,_,_ = run("case13-normal-ext")
risks={p:(finding(d,p) or {}).get("riskLevel") for p in ["docs/normal.md","docs/bad.md","tools/config.json","config.json","notes.txt","unity-project/ProjectSettings/ProjectVersion.txt"]}
results.append(check("T13","正常扩展名不得单独判安全", risks["docs/normal.md"]=="INFO" and risks["docs/bad.md"]=="P2" and risks["tools/config.json"]=="INFO" and risks["config.json"]=="P2" and risks["notes.txt"]=="P2" and risks["unity-project/ProjectSettings/ProjectVersion.txt"]=="INFO", risks))

env_results=[]
for label,val in [("unset",None),("zero","0"),("other","keep")]:
    d,_,_ = run("case14-envrestore", env_overrides={"GIT_OPTIONAL_LOCKS":val})
    env_results.append({"case":label,"restored":d["stats"]["gitOptionalLocksRestored"]})
results.append(check("T14","环境变量恢复", all(x["restored"] for x in env_results), env_results))

d,_,_ = run("case15-git-fail", path_prefix=str(ROOT / "tools-fakegit"))
results.append(check("T15","Git 命令失败结构化记录", has_error(d,"git-info-unavailable"), {"errors":[e["category"] for e in d["scanErrors"]]}))

d,_,_ = run("case16-file-read")
read_err = any(e["category"] in ("file-read-failed","file-parse-failed") for e in d.get("scanErrors",[]))
results.append(check("T16","文件读取异常", read_err, {"errors":[e["category"] for e in d["scanErrors"]],"finding":finding(d,"secret.txt") and finding(d,"secret.txt")["scanStatus"]}))

d,_,_ = run("case17-git-rename")
newf=finding(d,"新 名字.txt")
results.append(check("T17","Git 重命名解析", bool(newf and "renamed-to=old name.txt" in newf["gitState"]), {"gitState":newf and newf["gitState"]}))

d,_,_ = run("case18-encoding-copy")
copyf=finding(d,"copy.md"); inv=finding(d,"invalid.md")
results.append(check("T18","公共副本编码一致性", bool(copyf and copyf["riskLevel"]=="P1" and copyf.get("matchType") in ("normalized-identical","sha256-identical") and inv and inv["scanStatus"]=="unparseable"), {"copy":copyf and copyf["riskLevel"],"match":copyf and copyf.get("matchType"),"invalid":inv and inv["scanStatus"]}))

d,_,_ = run("case19-full")
results.append(check("T19","扫描完整性完整状态", d["stats"]["scanStatus"]=="complete" and d["stats"]["scanComplete"] is True, {"scan":d["stats"]["scanStatus"],"complete":d["stats"]["scanComplete"],"summary":d["summary"]}))

d,_,_ = run("case07-filecount", ["-MaxFileCount","3"])
ranges=d.get("unscannedRanges",[])
results.append(check("T20","未扫描范围记录", bool(ranges and all(("target" in r and "reason" in r and "kind" in r) for r in ranges)), {"count":len(ranges),"sample":ranges[:2]}))

report={"total":len(results),"executed":len(results),"passed":sum(1 for r in results if r["status"]=="PASS"),"failed":sum(1 for r in results if r["status"]=="FAIL"),"not_executed":0,"results":results}
(ROOT / "test-results.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
print(json.dumps(report,ensure_ascii=False,indent=2))
