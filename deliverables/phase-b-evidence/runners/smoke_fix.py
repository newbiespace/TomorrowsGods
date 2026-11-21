# -*- coding: utf-8 -*-
import subprocess, json, os
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
CASE = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\c3_base"

def run(env=None):
    cmd=["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",SCRIPT,"-Path",CASE,"-Json"]
    e=os.environ.copy()
    if env:
        for k,v in env.items():
            if v is None: e.pop(k,None)
            else: e[k]=v
    p=subprocess.run(cmd,capture_output=True,text=True,encoding="utf-8",errors="replace",env=e)
    try: return json.loads(p.stdout)
    except Exception:
        print("PARSE_FAIL", repr(p.stdout[:500])); print("STDERR", repr(p.stderr[:500])); return None

d=run()
if d is None: raise SystemExit(1)
print("STATS keys:", sorted(d["stats"].keys()))
print("copyVerdicts:", d["stats"]["copyVerdicts"])
print("baselineDiscoveryComplete:", d["stats"].get("baselineDiscoveryComplete"))
print("baselineRequiredMissing:", d["stats"].get("baselineRequiredMissing"))
print("baselineEnumFailure:", d["stats"].get("baselineEnumFailure"))
f=next((x for x in d["findings"] if x["path"]=="tools/copy.json"),None)
if not f:
    print("NO FINDING"); print("findings:",[x["path"] for x in d["findings"]]); raise SystemExit(1)
print("finding keys:", sorted(f.keys()))
ca=f.get("copyAssessment"); ce=f.get("copyEvaluation")
print("has copyAssessment:", ca is not None, "has copyEvaluation:", ce is not None)
print("assessment same content:", ca==ce)
if ca:
    print("verdict:", ca["verdict"], "coverage:", ca["completedPairs"], "/", ca["requiredPairs"])
    print("assessment keys:", sorted(ca.keys()))
print("copyDegradedMethods:", f.get("copyDegradedMethods"))
print("copyDegradedTargets:", f.get("copyDegradedTargets"))
