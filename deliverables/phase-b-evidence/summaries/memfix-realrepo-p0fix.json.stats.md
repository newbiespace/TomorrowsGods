# 扫描统计摘要 — memfix-realrepo-p0fix.json

- 来源资产：`memfix-realrepo-p0fix.json`（Asset ID 773795478）
- 原件完整 SHA256：`46e9635051f8f3681d8459db8d6eb21dd6c5bdcbb7f8193db25edc458571e339`
- 原件字节数：559743
- 生成方法：只读解析原件 JSON（`json` 标准库），仅摘录实际存在的字段，不推断缺失字段。
- 生成工具：B-G2-R2B archive helper v1（Python 3.13.14）
- 声明：摘要**不替代原始证据**；以 Release 原件为唯一权威来源。

## 实际存在的统计字段

| 字段 | 含义 | 值 |
|---|---|---|
| `p0` | P0 风险数 | 0 |
| `p1` | P1 风险数 | 0 |
| `p2` | P2 风险数 | 2 |
| `info` | INFO 数 | 657 |
| `totalFiles` | 扫描文件总数 | 659 |
| `fullyScanned` | 完整扫描文件数 | 553 |
| `metadataScanned` | 元数据扫描数 | 105 |
| `notScanned` | 未扫描文件数 | 1 |
| `unparseable` | 不可解析文件数 | 1 |
| `overSizeLimit` | 超大文件数 | 36 |
| `overDepthDirs` | 超深度目录数 | 7 |
| `excludedDirs` | 排除目录数 | 4 |
| `enumerationFailures` | 枚举失败数 | 0 |
| `scanErrors` | 扫描错误数 | 1 |
| `unscannedRanges` | 未扫描范围数 | 14 |
| `scanStatus` | 全局扫描状态 | partial |
| `scanStatusReason` | 扫描状态原因 | 排除目录 unity-project/Logs 轻量检测达到 200 文件上限 |
| `branch` | 扫描时分支 | chore/unified-public-memory-governance |
| `ruleVersion` | 扫描规则版本 | guard-public-memory-readonly/1.1-fix |
| `copyDetectionDegraded` | 副本检测降级计数 | 0 |
| `scanComplete` | 扫描是否完成 | False |
| `timeLimitReached` | 是否达到时间上限 | False |
| `fileCountLimitReached` | 是否达到文件数上限 | False |
| `gitOptionalLocksRestored` | Git 可选锁恢复计数 | True |

## 源中不存在的字段（不推断）

`copyMethodFailures`、`copyVerdicts`、`baselineRequiredMissing`、`baselineEnumFailure`、`baselineMethodFailed`、`baselineDiscoveryComplete`
