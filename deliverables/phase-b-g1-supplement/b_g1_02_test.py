# -*- coding: utf-8 -*-
# PHASE-B-G1-03 item(2): strong-match + REAL baseline method failure coexistence.
# Real failure only: no GUARD_TEST_INJECT_* env vars are set.
import json, os, subprocess, shutil
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\fixcases")
CASE = "b_g1_02"  # dedicated, hardcoded fixture name
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
GITSKELETON = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119\case19-full\.git")
OUT = Path(r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\b_g1_02-results.json")
PS = "powershell.exe"
BASE = ("本项目统一采用任务清单与变更记录治理方式，所有决策与进度写入公共文件供协作方查阅。"
        "第二段说明协作流程与验收边界，各工具共同遵守以保持事实来源一致。"
        "第三段记录任务认领与阶段交接，历史结论以公共记录为准长期有效。\n")
REQ = {"README.md": "项目说明文档。\n", "BACKLOG.md": "任务清单。\n",
       "CHANGELOG.md": "变更记录。\n", "LICENSE": "MIT License.\n",
       "memory/MEMORY.md": "公共记忆索引。\n"}

# ---- safety assertions: no rmtree outside the dedicated fixture dir ----
assert str(ROOT).lower() == r"c:\users\h\appdata\local\temp\guard-c1c3-test-20261119\fixcases".lower()
assert CASE == "b_g1_02"
assert GITSKELETON.exists(), "GITSKELETON missing"
assert Path(SCRIPT).exists(), "scanner missing"

def case(name):
    d = ROOT / name
    assert d.parent == ROOT, "refusing to delete outside ROOT"
    if d.exists(): shutil.rmtree(d)
    d.mkdir(parents=True)
    if GITSKELETON.exists(): shutil.copytree(GITSKELETON, d / ".git")
    return d

def w(d, rel, content):
    p = d / rel
    assert ".." not in rel
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_bytes(content if isinstance(content, bytes) else content.encode("utf-8"))

def full_baseline(d):
    for rel, txt in REQ.items():
        if not (d / rel).exists(): w(d, rel, txt)

def run(d, env=None):
    cmd = [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", SCRIPT, "-Path", str(d), "-Json"]
    e = os.environ.copy()
    # ensure no injection hooks leak in from environment
    for k in list(e.keys()):
        if k.startswith("GUARD_TEST_INJECT"): e.pop(k, None)
    if env:
        for k, v in env.items():
            if v is None: e.pop(k, None)
            else: e[k] = v
    p = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8", errors="replace", env=e)
    try:
        return json.loads(p.stdout)
    except Exception:
        return {"PARSE_FAIL": repr(p.stdout[:800]), "stderr": repr(p.stderr[:800])}

def finding(r, path):
    for f in r.get("findings", []):
        if f.get("path") == path: return f
    return None

# ---- fixture construction: real baseline failure + strong match, SAME scan ----
d = case(CASE)
# 1) REAL baseline failure: corrupt AGENTS.md bytes (DEDUP-2/BA-2 design, injected=false)
w(d, "AGENTS.md", b"\x81\x82\x83bad\n")
# 2) strong-match source baseline: CHANGELOG.md = BASE (valid baseline)
w(d, "CHANGELOG.md", BASE)
# 3) fill remaining required baselines (does not overwrite already-written files)
full_baseline(d)
# 4) strong-match target: copy.json = BASE, sha256-identical to CHANGELOG.md baseline
w(d, "tools/copy.json", BASE)

# run scanner with NO injection env -> any method failure is real
r = run(d)
f = finding(r, "tools/copy.json")
ce = (f or {}).get("copyEvaluation")
ca = (f or {}).get("copyAssessment")

def g(obj, k, default=None):
    return obj.get(k, default) if isinstance(obj, dict) else default

verdict = g(ce, "verdict") or g(ca, "verdict")
risk = g(f, "riskLevel")
match_type = g(ce, "matchType")
dm = g(f, "copyDegradedMethods", []) or []
real_baseline_fail = [x for x in dm if x.get("scope") == "baseline" and x.get("injected") is False and x.get("state") == "failed"]
degraded_baselines = g(ce, "degradedBaselines")
scan = g(g(r, "stats", {}), "scanStatus")

checks = {
    "C1_verdict_confirmed_copy": verdict == "confirmed-copy",
    "C2_risk_P1": risk == "P1",
    "C3_real_baseline_fail_recorded_injected_false": len(real_baseline_fail) >= 1,
    "C4_degraded_baselines_reflect": isinstance(degraded_baselines, int) and degraded_baselines >= 1,
    "C5_incomplete_status_propagated_partial": scan == "partial",
    "C6_strong_match_evidence": match_type in ("sha256-identical", "normalized-identical"),
}
overall = "PASS" if all(checks.values()) else "FAIL"

out = {
    "test": "PHASE-B-G1-03 item(2): strong-match + REAL baseline method failure",
    "fixture_path": str(d),
    "scanner": SCRIPT,
    "command": [PS, "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", SCRIPT, "-Path", str(d), "-Json"],
    "inject_env_used": False,
    "target_finding": f,
    "copyAssessment": ca,
    "copyEvaluation": ce,
    "stats": g(r, "stats", {}),
    "scan_errors": g(r, "scanErrors", []),
    "real_baseline_failures": real_baseline_fail,
    "checks": checks,
    "overall": overall,
    "raw_scanner_keys": list(r.keys()) if isinstance(r, dict) else None,
}
OUT.write_text(json.dumps(out, ensure_ascii=False, indent=2), encoding="utf-8")
print(json.dumps({
    "overall": overall,
    "checks": checks,
    "verdict": verdict, "risk": risk, "match_type": match_type,
    "degraded_baselines": degraded_baselines, "scanStatus": scan,
    "real_baseline_fail_count": len(real_baseline_fail),
    "fixture": str(d),
    "output": str(OUT),
}, ensure_ascii=False, indent=2))
