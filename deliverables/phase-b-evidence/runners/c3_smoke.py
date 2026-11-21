# -*- coding: utf-8 -*-
import subprocess, json
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
FIX = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\c1_2"
ps = ["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",SCRIPT,"-Path",FIX,"-Json"]
r = subprocess.run(ps, capture_output=True, text=True, encoding="utf-8", errors="replace")
d = json.loads(r.stdout)
print("ruleVersion=", d["stats"]["ruleVersion"])
print("top-level keys=", sorted(d.keys()))
print("stats.copyVerdicts=", d["stats"]["copyVerdicts"])
print("stats.copyMethodFailures=", d["stats"].get("copyMethodFailures"))
f = next(x for x in d["findings"] if x["path"] == "tools/rule_def.json")
print("finding keys=", sorted(f.keys()))
ce = f.get("copyEvaluation")
print("copyEvaluation.verdict=", ce["verdict"], "risk=", ce["risk"])
print("targetMethods=", ce["targetMethods"])
print("methods=", sorted(ce["methods"].keys()))
print("comparisons count=", len(ce["comparisons"]))
if ce["comparisons"]:
    c0 = ce["comparisons"][0]
    print("sample comparison keys=", sorted(c0.keys()))
    print("sample methods=", c0["methods"])
