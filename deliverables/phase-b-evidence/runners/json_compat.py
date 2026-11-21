# -*- coding: utf-8 -*-
# JSON 兼容性：对同一夹具运行"修改前备份脚本"与"当前脚本"，确认既有字段零丢失。
import subprocess, json
OLD = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1"
NEW = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
FIX = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\c3_cmp_detail"
def run(sc):
    p = subprocess.run(["powershell.exe","-NoProfile","-ExecutionPolicy","Bypass","-File",sc,"-Path",FIX,"-Json"],
                       capture_output=True,text=True,encoding="utf-8",errors="replace")
    return json.loads(p.stdout)
o, n = run(OLD), run(NEW)
old_top, new_top = set(o.keys()), set(n.keys())
old_stats, new_stats = set(o["stats"].keys()), set(n["stats"].keys())
of = next(f for f in o["findings"] if f["path"]=="tools/clean.json")
nf = next(f for f in n["findings"] if f["path"]=="tools/clean.json")
old_f, new_f = set(of.keys()), set(nf.keys())
res = {
  "top_lost": sorted(old_top - new_top),
  "top_added": sorted(new_top - old_top),
  "stats_lost": sorted(old_stats - new_stats),
  "stats_added": sorted(new_stats - old_stats),
  "finding_lost": sorted(old_f - new_f),
  "finding_added": sorted(new_f - old_f),
}
res["PASS"] = (not res["top_lost"] and not res["stats_lost"] and not res["finding_lost"])
print(json.dumps(res, ensure_ascii=False, indent=2))
