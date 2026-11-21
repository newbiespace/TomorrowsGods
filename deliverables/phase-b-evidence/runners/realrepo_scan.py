# -*- coding: utf-8 -*-
# 真实仓库只读扫描：Python 捕获 stdout 直接写文件，避免 PS Out-File 编码破坏。
import subprocess, json, collections
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
REPO = r"D:\Work\GitHub\Tomorrow-s-Gods"
OUT = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\realrepo-scan.json"
cmd = ["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",SCRIPT,"-Path",REPO,"-Json",
       "-MaxExecutionTimeSec","120","-MaxFileCount","20000","-MaxDepth","6"]
p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace")
open(OUT,"w",encoding="utf-8").write(p.stdout)
print("RC=", p.returncode, "stdout_len=", len(p.stdout), "stderr=", repr(p.stderr[:200]))
d = json.loads(p.stdout)
s = d["stats"]
print("SUMMARY:", d["summary"])
print("scanStatus:", d["scanStatus"], "| reason:", d["scanStatusReason"])
print("ruleVersion:", s["ruleVersion"])
print("P0/P1/P2/INFO:", s["p0"], s["p1"], s["p2"], s["info"])
print("copyDetectionDegraded:", s["copyDetectionDegraded"], "copyMethodFailures:", s["copyMethodFailures"])
print("copyVerdicts:", s["copyVerdicts"])
print("scanErrors:", s["scanErrors"], "unscannedRanges:", s["unscannedRanges"], "blindSpots:", len(d["blindSpots"]))
print("gitOptionalLocksRestored:", s["gitOptionalLocksRestored"])
n=0
for f in d["findings"]:
    if f["riskLevel"] in ("P0","P1","P2") and n < 20:
        ce=f.get("copyEvaluation",{})
        print("  ", f["riskLevel"], f["path"], "| verdict=", ce.get("verdict"), "| reason=", f["reason"].split(";")[0])
        n+=1
vd=collections.Counter(f.get("copyEvaluation",{}).get("verdict") for f in d["findings"])
print("finding-level verdict distribution:", dict(vd))
