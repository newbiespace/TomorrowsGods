# 阶段 B 公共记忆只读扫描器 · 第一版缺陷修正报告

- 报告生成时间：2026-11-19
- 修正对象：`tools/guard-public-memory-readonly.ps1`
- 规则版本：`guard-public-memory-readonly/1.1-fix`
- 执行分支：`chore/unified-public-memory-governance`（沿用现有分支，未新建/切换）
- 状态：缺陷修正完成，**未申请阶段 B 最终验收通过**（最终验收权归用户）
- 范围边界：仅阶段 B 缺陷修正；**未进入阶段 C/D/E**；未提交、未推送、未切换分支

---

## 1. 任务范围与授权依据

- 本轮为《阶段 B 公共记忆只读扫描器第一版缺陷修正》的执行轮，前置曾因 BACKLOG 认领条件未满足而暂停。
- 用户裁定采用方案 A：授权最小化修改 `BACKLOG.md`、沿用现有分支、不追查消失的 `guard-mem-verify` 临时目录、允许创建新夹具 `guard-mem-fix-20261119`、允许创建 `deliverables/` 存放本报告。
- 授权明确排除：不删/不移/不改 `.workbuddy/memory/` 历史私有记忆；不创建 Hook/CI；不修改 `.gitignore`；不提交/推送；不进入 C/D/E。

## 2. 执行前 Git 现场（前置检查结论）

- 分支：`chore/unified-public-memory-governance`
- 已修改（他人/前序轮次既有工作，本轮未触碰内容）：`AGENTS.md`、`BACKLOG.md`、`CHANGELOG.md`、`docs/20-美术/07-第一批美术产出交接卡.md`、`memory/2026-11-19.md`
- 未跟踪：`docs/20-美术/M1-Gate/04-M1评审操作清单.md`、`docs/60-执行/17-阶段B公共记忆只读扫描器设计.md`、`tools/guard-public-memory-readonly.ps1`
- `guard-mem-verify` 临时目录：按裁定不追查、不恢复，本轮未据此判定任何缺陷。

## 3. 修复缺陷清单

| 编号 | 缺陷类别 | 原始问题 | 修复方式 | 影响/验证 |
|---|---|---|---|---|
| F1 | 白名单与扫描状态分离 | 第一/二类白名单文件超限或无法解析时被无条件判 INFO，掩盖未扫描事实 | `Judge-File` 中用途分类（classification）与内容扫描状态（scanStatus）解耦；over-size/unparseable 时 P2，reason 同时携带 `classification=` 与 `scan_status=` | T01–T06 通过 |
| F2 | 扫描完整性与执行限制 | 缺 scanComplete/scanStatus/未扫描范围/结构化异常；时间或数量超限静默 | 增加 `scanComplete`、`scanStatus`、`scanStatusReason`、`unscannedRanges`、`scanErrors`；`Test-ScanBudget`/`Set-ScanStatus`/`Add-ScanError`/`Add-UnscannedRange` 统一记录 | T07/T08/T09/T19/T20 通过 |
| F3 | 精确路径排除 | 曾按 basename 全局排除 `Library`/`Logs`/`Temp` 等目录，误伤同名正常目录 | `$excludedDirRules` 改为仓库相对路径精确匹配（`.git`、`unity-project/Library|Temp|Obj|Logs|UserSettings`）；排除目录仅做受轻量上限约束的元数据检测 | T10 通过 |
| F4 | DeepScanHighRisk 生效 | 开关存在但不对高风险目录实际加深度 | `Walk-Dir` 对命中高风险目录名的子目录，将最大深度提升至 `MaxDepth+2` | T11a/T11b 通过 |
| F5 | 嵌套私有记忆识别 | 仅能识别仓库根的私有记忆目录 | `Test-HighRiskPath` 改为按路径段匹配，任意层级命中，大小写不敏感 | T12 通过 |
| F6 | 正常扩展名规则 | `.md`/`.txt`/`.json` 曾单独决定 INFO，导致伪装存储漏报 | 从 `$normalProjectExt` 移除通用文本扩展名；改为内容/Git/副本/扫描状态组合判定；业务文档单列 `business-document`（阈值提高） | T13 通过 |
| F7 | 环境变量恢复 | `GIT_OPTIONAL_LOCKS` 设置后未在异常路径恢复 | 保存原值，try/finally 双保险恢复；新增 `gitOptionalLocksRestored` 统计字段 | T14 通过；真实仓库验证为 True |
| F8 | 异常结构化记录 | Git 不可用、目录枚举失败、文件读取/解码失败等异常静默或污染 JSON | `Add-ScanError` 结构化 category/target/message/impact；所有辅助函数返回值统一 `Out-Null`，避免污染 stdout JSON | T09/T15/T16 通过 |
| F9 | 大小写/Git 重命名/副本解码一致性 | 中文路径大小写归一化、Git `-z` 重命名新旧路径顺序、BOM 解码不一致 | `Normalize-RelPath` 统一正斜杠；Git 重命名按"新路径\0旧路径\0"解析；`Read-ScanText` 支持 UTF-8/UTF-16LE/UTF-16BE BOM 与严格 UTF-8；公共副本基线统一走 `Read-ScanText` | T12/T17/T18 通过；详见 §3.1 |
| F10 | 中文输出编码（本轮新发现） | 中文路径在 JSON 输出中变 gb2312 字节，断言/下游按 UTF-8 解码乱码 | 将控制台编码恢复从输出前移到 finally 输出完成之后；拆出 `Restore-ConsoleEncoding` | T17 由 FAIL 转 PASS；详见 §3.2 |
| F11 | 已知二进制资源误报（本轮新发现） | 真实仓库中 105 个 PNG 美术资产因 restricted/over-size 兜底被判 P2 | 对 `$binaryExt`（美术/媒体资源）在受限/超限且无其他风险证据时按 INFO + 盲区处理；`.db`/`.zip`/`.dll` 等受限格式仍保守 P2 | 真实仓库 P2 由 123 降至 1；测试矩阵无回归 |
| F12 | 正常 Unity 项目文件误报（本轮新发现） | 对话 CSV、包清单 JSON、ProjectSettings JSON、Unity .gitignore/README、spriteatlas 被判 P2 | 补充 7 条精确路径第二类规则（非目录级豁免），仍受内容/Git/副本/扫描状态约束 | 真实仓库 P2 由 19 降至 1；测试矩阵无回归 |

### 3.1 T17 根因澄清（重要）

上一轮总结曾将 T17 失败归因于"Git 重命名新/旧路径顺序"，本轮只读诊断证明该判断有误：

- 诊断显示 finding 的 gitState 已正确为 `tracked+renamed-new+renamed-to=old name.txt+staged`，说明 Git `-z` 解析与中文路径匹配**在脚本内部均正确**；
- 真正失败是 **path 字段输出字节为 `\xd0\xc2 \xc3\xfb\xd7\xd6.txt`（gb2312）**，Python 以 UTF-8 解码得到 `' .txt'`，导致 `finding(d,"新 名字.txt")` 找不到匹配、gitState 记为 null；
- 探针确认脚本启动环境 `[Console]::OutputEncoding.WebName = gb2312`，而原脚本在输出 JSON **之前**（第 815 行）就恢复了控制台编码。
- 修复：拆出 `Restore-ConsoleEncoding`，仅在 finally 中、所有 stdout 输出完成后恢复。修复后 path 输出为 UTF-8 `\xe6\x96\xb0 \xe5\x90\x8d\xe5\xad\x97.txt`，T17 PASS。未降低任何测试断言。

### 3.2 关于 F11/F12 的边界说明

- F11/F12 均为**误报控制**修复，源于真实仓库定向验证，不是为压低数字而放宽：
  - T13「正常扩展名不得单独判安全」针对的是 `.md`/`.txt`/`.json`/无扩展名等**文本/未知类型**文件，本轮修复未触碰该逻辑（T13 仍 PASS）；
  - F11 仅涵盖 `$binaryExt` 中的已知美术/媒体资源，且要求无高风险路径、无可疑文件名、无知识特征；
  - F12 全部为逐字路径正则的第二类规则，不是目录级整体豁免，且第二类文件仍会读取内容、检测副本与 Git 状态。
- `.miora` 设计源文件因无法解析仍判 P2，符合"无法解析不得自动归 INFO"规则，予以保留。

## 4. 代码修改文件与函数位置

唯一代码改动文件：`tools/guard-public-memory-readonly.ps1`

- 顶部：环境变量与控制台编码保存/恢复（`Restore-GitOptionalLocks`、`Restore-ConsoleEncoding`、`Test-GitOptionalLocksRestored`）
- 统计与异常：`$stats` 完整性字段、`Add-ScanError`、`Add-UnscannedRange`、`Set-ScanStatus`、`Test-ScanBudget`
- 规则表：`$firstClass`、`$secondClassRules`（F12 新增 7 条）、`$excludedDirRules`、`$binaryExt`
- 工具函数：`Normalize-RelPath`、`Test-FirstClassPath`、`Test-SecondClassRule`、`Test-HighRiskDirName`、`Test-HighRiskPath`、`Get-ExcludedDirRule`
- Git：`Get-GitStateMap`（七态、重命名新/旧路径、编码）
- 内容：`Read-ScanText`（BOM 感知严格解码）、`Get-ContentInfo`、`Register-ContentScanState`
- 判定：`New-Finding`、`Add-Finding`、`Judge-File`（F1/F6/F11 核心）、`Test-PublicCopy`
- 遍历：`Walk-ExcludedLight`（受轻量上限约束）、`Walk-Dir`
- 输出：JSON 分支（移后编码恢复）

治理/文档文件：`BACKLOG.md` 仅新增 T05 认领一行（§2）。设计文档、AGENTS.md、CHANGELOG.md、memory 日志本轮未修改。

## 5. 测试用例矩阵与统计口径

- 测试夹具：`C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119`（独立新建，未清理，供人工复核）
- 运行器：`runner.py`；结果：`test-results.json`

| 口径 | 数值 | 说明 |
|---|---|---|
| 任务用例编号 | T01–T20 | 用户指令中的 20 个测试项 |
| 实际断言数 | 21 | T11 拆为 T11a、T11b 两个子断言 |
| executed | 21 | 全部执行 |
| passed | 21 | 全部通过 |
| failed | 0 | — |
| not_executed | 0 | — |

明细：T01 白名单正常 / T02 白名单超限 / T03 白名单无法解析 / T04 第二类正常 / T05 第二类超限 / T06 第二类无法解析 / T07 文件数量限制 / T08 执行时间限制 / T09 目录枚举异常 / T10 精确排除路径 / T11a 普通深度上限 / T11b 高风险深度开关 / T12 嵌套高风险与大小写 / T13 正常扩展名不得单独判安全 / T14 环境变量恢复 / T15 Git 失败结构化记录 / T16 文件读取异常 / T17 Git 重命名解析 / T18 公共副本编码一致性 / T19 扫描完整性完整状态 / T20 未扫描范围记录。

> 口径提示：用例编号 20 个与断言 21 条不矛盾（T11 双子项）；finding 数量与用例数量是不同维度，不再混用。

## 6. 真实仓库定向验证结果

- 方式：对当前仓库运行扫描器 `-Json`，参数受控：`-MaxExecutionTimeSec 120 -MaxFileCount 20000 -MaxDepth 6`
- 结果 JSON：`C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119\realrepo-scan.json`
- 摘要：`SUMMARY: scan=partial P0=1 P1=9 P2=1 INFO=657 | files=668 full=562 meta=105 notscanned=1 unparseable=1 oversize=36 overDepthDirs=7 excludedDirs=4 errors=1 unscannedRanges=14 | elapsed=6.42s`

| 指标 | 值 | 说明 |
|---|---|---|
| scanComplete | False | 受控限制导致 partial，非完整审计 |
| scanStatusReason | 排除目录 unity-project/Logs 轻量检测达到 200 文件上限 | 预期内的轻量检测上限 |
| P0 | 1 | `.workbuddy/memory/MEMORY.md`（高风险路径 + 知识内容） |
| P1 | 9 | `.workbuddy/memory/` 下 9 个日期日志（高风险路径） |
| P2 | 1 | `.miora` 设计源文件无法解析，符合规则保留 |
| gitOptionalLocksRestored | True | 环境变量恢复验证通过 |
| scanErrors | 1 | `.miora` 解码失败（file-parse-failed） |
| unscannedRanges | 14 | 排除目录/深度/上限导致的未扫描范围 |
| blindSpots | 106 | 受限格式 69 + 超限 36 + 无法解析 1 |

结论：核心发现（P0=1 + P1=9）准确定位了 `.workbuddy/memory/` 历史私有记忆，与治理事实一致；误报（P2）已从修复前 123 降至 1。**此为定向验证，不构成完整安全审计**；partial 状态及全部盲区已如实记录，未扫深度目录、未解析文件均未自动判安全。

## 7. 只读性与兼容性

- 只读性：扫描器只读文件、只输出报告；不创建/删除/修改任何被扫描文件；不修改 `.gitignore`/Git 配置/Hook；不 add/commit/reset/checkout/clean；不联网、不访问账户级记忆、不自动修复。退出码恒为 0。
- 环境变量：`GIT_OPTIONAL_LOCKS=0` 全程生效于 Git 只读命令，finally 恢复调用方原值；真实仓库验证 `gitOptionalLocksRestored=True`。
- 编码恢复：`GIT_OPTIONAL_LOCKS` 与控制台编码均在 finally 恢复；编码恢复已移至所有输出之后（F10）。
- PowerShell 5.1 兼容性：语法检查 `SYNTAX_OK`；脚本保持 **UTF-8 with BOM + CRLF**（最终 49,292 字节，BOM 存在，CRLF 891，裸 LF 0），满足 5.1 中文字符串解析要求。

## 8. 尚存问题与限制

- 定向验证为 partial（`.git` 元数据与 Unity 缓存目录仅轻量检测，非完整审计）；14 个未扫描范围与 106 个盲区已记录，未自动判安全。
- `docs/20-美术/明日神明-美术方向板.miora` 无法解析（受限格式），按规则保留 P2。
- 本轮未验证只读性假设："关键文件前后哈希严格一致性"此前因全仓库哈希耗时已放弃，未声称完成。
- `.workbuddy/memory/` 历史私有记忆按裁定保留，未删/移/改；不作为事实来源。
- 未清理历史临时目录与诊断脚本（含 `guard-mem-fix-20261119`、`enc_probe*`、各类 `diag*.py`），供人工复核。

## 9. 结论与建议

- 缺陷修正已完成：12 组缺陷全部修复，T01–T20（21 条断言）全部通过，真实仓库定向验证结果与治理事实一致。
- 唯一代码改动为 `tools/guard-public-memory-readonly.ps1`；`BACKLOG.md` 仅新增 T05 认领行。
- 建议：可进入用户主持的人工验收；本执行方**不自行宣布阶段 B 最终验收通过**。
- 未提交、未推送、未切换分支；未进入阶段 C/D/E；未创建 Hook/CI；未修改 `.gitignore`；未触碰 `.workbuddy/memory/`。
