# -*- coding: utf-8 -*-
import json, collections
p = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\realrepo-scan.json"
d = json.load(open(p, encoding="utf-8-sig"))
s = d["stats"]
print("SUMMARY:", d["summary"])
print("scanStatus:", d["scanStatus"], "| reason:", d["scanStatusReason"])
print("ruleVersion:", s["ruleVersion"])
print("P0/P1/P2/INFO:", s["p0"], s["p1"], s["p2"], s["info"])
print("copyDetectionDegraded:", s["copyDetectionDegraded"], "copyMethodFailures:", s["copyMethodFailures"])
print("copyVerdicts:", s["copyVerdicts"])
print("scanErrors:", s["scanErrors"], "unscannedRanges:", s["unscannedRanges"], "blindSpots:", len(d["blindSpots"]))
print("gitOptionalLocksRestored:", s["gitOptionalLocksRestored"])
# P0/P1/P2 明细（前 20 条）
n = 0
for f in d["findings"]:
    if f["riskLevel"] in ("P0","P1","P2") and n < 20:
        ce = f.get("copyEvaluation", {})
        print(" ", f["riskLevel"], f["path"], "| verdict=", ce.get("verdict"), "| reason=", f["reason"].split(";")[0])
        n += 1
# 四态分布（finding 级）
vd = collections.Counter(f.get("copyEvaluation",{}).get("verdict") for f in d["findings"])
print("finding-level verdict distribution:", dict(vd))
