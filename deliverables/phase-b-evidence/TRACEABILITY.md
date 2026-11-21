# 来源与验收环节追溯

来源位置以证据目录名表示（原始位置在仓库外的临时目录，可能随时失效）；外部大型原件以 R2A Draft Release Asset ID 标识。

| 归档文件 | 来源（相对目录名/资产） | 验收环节 |
|---|---|---|
| `reports/acceptance-readonly-review.md` | guard-c1c3-acceptance-20261119/阶段B第一阶段C1+C3定向只读验收报告.md | C1+C3 定向只读验收 |
| `reports/acceptance-dispute-verification.md` | guard-c1c3-acceptance-20261119/阶段B第一阶段C1+C3验收争议项补充核验报告.md | 争议项裁定核验 |
| `reports/acceptance-fix-design.md` | guard-c1c3-acceptance-20261119/阶段B第一阶段C1+C3验收缺陷最小修正设计方案.md | 修正设计定稿 |
| `test-results/c1-results.json` | guard-c1c3-test-20261119/c1-results.json | C1 7/7 |
| `test-results/c3-results.json` | guard-c1c3-test-20261119/c3-results.json | C3+COMBO 22/22 |
| `test-results/fix-results.json` | guard-c1c3-test-20261119/fix-results.json | 新增修正 21/21 |
| `test-results/test-results.json` | guard-mem-fix-20261119/test-results.json | 原回归 T 21/21 |
| `test-results/test-results-p0fix.json` | guard-mem-fix-20261119/test-results-p0fix.json | 原回归 F/G/H/I 22/22 |
| `runners/c1_runner.py` | guard-c1c3-test-20261119/c1_runner.py | C1 测试复现 |
| `runners/c3_runner.py` | guard-c1c3-test-20261119/c3_runner.py | C3 测试复现 |
| `runners/fix_runner.py` | guard-c1c3-test-20261119/fix_runner.py | 修正测试复现 |
| `runners/json_compat.py` | guard-c1c3-test-20261119/json_compat.py | JSON 字段兼容性 |
| `runners/add_req_baselines.py` | guard-c1c3-test-20261119/add_req_baselines.py | 夹具补齐 |
| `runners/smoke_fix.py` | guard-c1c3-test-20261119/smoke_fix.py | 修正后冒烟 |
| `runners/c3_smoke.py` | guard-c1c3-test-20261119/c3_smoke.py | C3 冒烟 |
| `runners/realrepo_scan.py` | guard-c1c3-test-20261119/realrepo_scan.py | 真实仓库扫描 |
| `runners/realrepo_report.py` | guard-c1c3-test-20261119/realrepo_report.py | 扫描摘要 |
| `runners/runner.py` | guard-mem-fix-20261119/runner.py | 原回归 T 复现 |
| `runners/runner_p0fix.py` | guard-mem-fix-20261119/runner_p0fix.py | F/G/H/I 复现 |
| `backups/guard-public-memory-readonly.original-20261119.ps1` | guard-c1c3-backup-20261119-200142/guard-public-memory-readonly.ps1 | T05 修复前回滚基线 |
| `reports/acceptance-fix-implementation.redacted.md` | guard-c1c3-acceptance-20261119/阶段B第一阶段C1+C3验收缺陷独立最小修正实施报告.md（路径脱敏派生） | 修正实施记录 |
| `summaries/realrepo-scan-after-fix.json.stats.md` | Draft Release Asset 773793545 (`realrepo-scan-after-fix.json`) | 扫描统计摘要 |
| `summaries/realrepo-scan-before-fix.json.stats.md` | Draft Release Asset 773794579 (`realrepo-scan-before-fix.json`) | 扫描统计摘要 |
| `summaries/memfix-realrepo-scan.json.stats.md` | Draft Release Asset 773795358 (`memfix-realrepo-scan.json`) | 扫描统计摘要 |
| `summaries/memfix-realrepo-p0fix.json.stats.md` | Draft Release Asset 773795478 (`memfix-realrepo-p0fix.json`) | 扫描统计摘要 |
| `summaries/memfix-post-cleanup-scan.json.stats.md` | Draft Release Asset 773795808 (`memfix-post-cleanup-scan.json`) | 扫描统计摘要 |
| `EXTERNAL-ASSETS.md` | Draft Release ID 453305649 | R2A 远程保全索引 |
