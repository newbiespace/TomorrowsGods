# 阶段 B 第一阶段 C1+C3：验收缺陷独立最小修正实施报告

- 实施轮次：2026-11-20
- 实施依据：《阶段 B 第一阶段 C1+C3：验收缺陷最小修正方案最终定稿确认单》《阶段 B 第一阶段 C1+C3：最终确认单三项边界补充》《阶段 B 第一阶段 C1+C3：最终两项边界澄清》
- 实施授权：《阶段 B 第一阶段 C1+C3：验收缺陷独立最小修正实施授权》
- 仓库：`<REPO_ROOT>`
- 唯一允许修改的生产文件：`tools/guard-public-memory-readonly.ps1`
- 报告存放位置：仓库外 Temp 目录（未修改 `deliverables/`）

## 1. 实施前后分支、HEAD、工作区状态和脚本 SHA256

### 1.1 Git 基线

| 项目 | 实施前 | 实施后 |
|---|---|---|
| 分支 | `chore/unified-public-memory-governance` | `chore/unified-public-memory-governance` |
| HEAD | `3a038f16aad5a11b11b5ff38042266539507c4d8` | `3a038f16aad5a11b11b5ff38042266539507c4d8` |
| Git 写操作 | 无 | 无 commit / push / tag / merge / rebase / reset |

工作区状态实施前后一致，本轮未产生新的范围外变更：

```text
 M AGENTS.md
 M BACKLOG.md
 M CHANGELOG.md
 M docs/20-美术/07-第一批美术产出交接卡.md
 M memory/2026-11-19.md
?? deliverables/
?? docs/20-美术/M1-Gate/04-M1评审操作清单.md
?? docs/60-执行/17-阶段B公共记忆只读扫描器设计.md
?? tools/guard-public-memory-readonly.ps1
```

说明：`tools/guard-public-memory-readonly.ps1` 在实施前后均为未跟踪文件；本轮仅修改其内容，未改变 Git 跟踪状态。已跟踪的 5 个修改文件均为本轮前既存状态，本轮未触碰。

### 1.2 脚本 SHA256

| 版本 | 路径 | SHA256 |
|---|---|---|
| 历史原始备份 | `<EVIDENCE_TEMP_ROOT>\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1` | `7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3` |
| 本轮实施前备份 | `<EVIDENCE_TEMP_ROOT>\guard-c1c3-fix-backup-20261120-010054\guard-public-memory-readonly.ps1` | `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc` |
| 本轮实施后当前脚本 | `<REPO_ROOT>\tools\guard-public-memory-readonly.ps1` | `1d9e1558315ba3c8dd1e4892860c190ef89abc5c0db34f8594a3e6f072e3d151` |

### 1.3 编码与格式

| 版本 | BOM | CRLF | 裸 LF | 字节数 |
|---|---:|---:|---:|---:|
| 本轮实施前备份 | True | 1163 | 0 | 67976 |
| 本轮实施后当前脚本 | True | 1358 | 0 | 81863 |
| 历史原始备份 | True | 965 | 0 | 55800 |

结论：实施后仍为 UTF-8 BOM + CRLF，裸 LF 为 0；PowerShell 5.1 解析器检查 `SYNTAX_OK`。

## 2. 本轮备份路径及哈希

- 本轮独立备份目录：`<EVIDENCE_TEMP_ROOT>\guard-c1c3-fix-backup-20261120-010054\`
- 备份文件：`guard-public-memory-readonly.ps1`
- SHA256：`b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc`
- 备份完整性：与实施前保护检查要求的 SHA256 完全一致；备份未覆盖、未删除。
- 历史原始备份亦未触碰，SHA256 仍为 `7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3`。

回滚路径：如需回滚，仅用本轮备份还原 `tools/guard-public-memory-readonly.ps1`，校验 SHA256 回到 `b571c...`，并重跑必要回归。本轮未执行回滚。

## 3. 实际修改函数和逻辑

本轮只修改生产脚本 `tools/guard-public-memory-readonly.ps1`。按函数边界对比本轮备份与当前脚本：

| 函数 / 顶层区块 | 变更类型 | 主要逻辑 |
|---|---|---|
| 顶层 `$stats` | 修改 | 新增 `baselineRequiredMissing`、`baselineEnumFailure`、`baselineMethodFailed`、`baselineDiscoveryComplete` 四个完整性统计字段。 |
| 顶层公共基线区块 | 修改 | 新增 `$configTemplateNames`；按 `E_req = firstClass - 配置模板` 构建预期必需基线集合，构建时以规则为准而非 `Test-Path`；独立检查存在性并记录 `baseline-missing`。
| 顶层 `$validNAReasons` | 新增 | 合法 `not-applicable` reason 白名单：`normalized-input-empty`、`no-paragraph-unit`、`method-unsupported-filetype`。 |
| `New-MethodState` | 修改 | 结构化方法状态新增 `applicability` 与 `reason`；`ok` 默认 `applicable`，`not-applicable` 默认 `not-applicable`，失败为 `unknown`。 |
| `Get-MethodStatus` | 新增 | 三态判定：`comparable` / `excluded-valid` / `blocking`。仅合法状态+合法 reason 可排除组合；失败、未知、非法 reason 一律阻断。 |
| `Get-NormHash` | 修改 | 空规范化输入返回带 `reason='normalized-input-empty'` 的合法 `not-applicable`。 |
| `Get-ParaHashes` | 修改 | 无段落单元时返回带 `reason='no-paragraph-unit'` 的合法 `not-applicable`。 |
| `Add-Baseline` | 修改 | 基线方法计算失败时记录 `baseline-decode-failed`、登记实际降级、累计 `baselineMethodFailed`；逐基线写入三方法结构化状态。 |
| `New-NotEvaluatedCopyEval` | 修改 | `not-evaluated` 场景补齐覆盖率与阻断字段，保持字段语义一致。 |
| `Test-PublicCopy` | 修改 | 目标侧与基线侧双侧适用性判定；按 `(target, baseline, method)` 统计 `requiredPairs` / `completedPairs`；重复三元组阻断；强匹配优先；四态判定；降级对象数组收集。 |
| `Judge-File` | 修改 | C1 统一阈值与 `$hasKnowledge` 复用；合法 INFO reason；元描述只进 basis；`copyAssessment` / `copyEvaluation` 双写；降级数组落到 finding；`indeterminate` 提升 P2。 |
| `Register-ContentScanState`、`Add-Finding` 邻近注释与区块 | 修改 | 仅契约注释与公共基线区块说明更新，不改变既有扫描规则。 |

未修改第一类文件提前返回逻辑；未新增身份、路径或文件名白名单；未改变基线来源范围、目录排除规则或主扫描遍历上限。

## 4. C1、C3-A、C3-B 修正证据

### 4.1 C1 修正证据

关键实现：

```powershell
$knowledgeThreshold = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }
$hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $knowledgeThreshold)
```

- 普通文件阈值仍为 2，业务文档阈值仍为 4。
- `$hasKnowledge` 在统一阶段一次性计算，P0/P1/P2/INFO 分支统一复用，无下游重复阈值计算。
- `hrHit` 作为独立路径证据保留：业务文档 3 特征 + 高风险路径命中仍为 P1，不被阈值修正误升 P0。
- 元描述 `$metaRuleHits` 仅进入 `basis`，不参与阈值、不抵消知识证据、不改变风险等级。
- 合法 INFO 分支保留 `business-doc-below-knowledge-threshold`；该 reason 不覆盖更高风险证据。
- 第一类文件提前返回不变。

对应断言：`C1-1` 至 `C1-7` 全部 PASS；新增 `U-1` 至 `U-5` 全部 PASS。

### 4.2 C3-A 修正证据

关键实现：

```powershell
$finalExtra['copyAssessment'] = $assessment
$finalExtra['copyEvaluation'] = $assessment
$finalExtra['copyDegradedMethods'] = @($dmOut)
$finalExtra['copyDegradedTargets'] = @($dtOut)
```

- finding 级 `copyAssessment` 与 `copyEvaluation` 双写且内容一致。
- 无降级时 `copyDegradedMethods`、`copyDegradedTargets` 显式输出 `[]`，不省略字段。
- `copyDegradedMethods` 唯一键 `(injected, scope, objectPath, method)`。
- `copyDegradedTargets` 唯一键 `(injected, scope, targetPath, baselinePath, method)`。
- 同键载荷冲突记录 `degraded-dedup-conflict`，不静默覆盖。
- 真实失败与注入失败分列，不同 scope 不合并。
- 注入失败进入审计数组与四态判定，但不计入 `copyMethodFailures`、不触发实际降级、不改变全局 `scanStatus`。

对应断言：`J-1` 至 `J-5`、`DEDUP-1` 至 `DEDUP-3` 全部 PASS；`C3-17` / `C3-18` 验证实际降级与注入分流。

### 4.3 C3-B 修正证据

关键实现：

```powershell
$coverageComplete = ($requiredPairs -gt 0) -and ($completedPairs -eq $requiredPairs) -and (-not $duplicateComparison)
$integrityOk = $discoveryComplete -and (-not $targetBlocking) -and (-not $baselineBlocking) -and ($failedMethods -eq 0) -and ($degradedBaselines -eq 0)
```

四态优先级：

```powershell
if ($strong) { $verdict='confirmed-copy'; $risk='P1'; ... }
elseif ($baseline.Count -eq 0) { $verdict='not-evaluated'; $risk='INFO'; ... }
elseif ((-not $integrityOk) -or (-not $coverageComplete)) { $verdict='indeterminate'; $risk='P2'; ... }
else { $verdict='no-match-complete'; $risk='INFO'; ... }
```

- 强匹配优先：任一可靠 `sha256-identical` / `normalized-identical` 成立即 `confirmed-copy`，不被其他方法失败清除。
- 覆盖率使用 `(target, baseline, method)` 组合计数，不使用 `evaluatedMethods >= 1` 或 `comparisons[].length` 代替。
- 目标侧与基线侧均通过 `Get-MethodStatus` 判定；仅合法 `not-applicable` 可排除组合。
- `E_req` 按 `$firstClass` 排除 `.gitignore` / `.gitattributes` / `.editorconfig` 构建，不以 `Test-Path` 为前提；缺失时阻断 `no-match-complete`。
- `E_opt` 为 `memory/*.md`；枚举成功但空与枚举失败严格区分。
- 基线方法失败传播到受影响目标；失败、未知状态、非法 reason、遗漏比较和重复比较均不得支持 `no-match-complete`。
- 无强匹配且完整性无法证明时判 `indeterminate`（P2）。

对应断言：`C3-1` 至 `C3-20`、`COMBO-1/2`、`E1-1` 至 `E1-3`、`BA-1` 至 `BA-4`、`COV-1` 全部 PASS。

## 5. 全部测试数量、通过数量、失败数量及执行命令

### 5.1 汇总

| 套件 | 断言数 | 通过 | 失败 | 状态 |
|---|---:|---:|---:|---|
| C1（C1-1..C1-7） | 7 | 7 | 0 | PASS |
| C3 + COMBO（C3-1..C3-20、COMBO-1/2） | 22 | 22 | 0 | PASS |
| 原回归 T01..T20 | 21 | 21 | 0 | PASS |
| 原回归 F/G/H/I | 22 | 22 | 0 | PASS |
| 新增修正测试 U/J/DEDUP/E1/BA/COV | 21 | 21 | 0 | PASS |
| **合计** | **93** | **93** | **0** | **PASS** |

### 5.2 执行命令

```bash
python "<EVIDENCE_TEMP_ROOT>/guard-c1c3-test-20261119/c1_runner.py"
python "<EVIDENCE_TEMP_ROOT>/guard-c1c3-test-20261119/c3_runner.py"
python "<EVIDENCE_TEMP_ROOT>/guard-mem-fix-20261119/runner.py"
python "<EVIDENCE_TEMP_ROOT>/guard-mem-fix-20261119/runner_p0fix.py"
python "<EVIDENCE_TEMP_ROOT>/guard-c1c3-test-20261119/fix_runner.py"
python "<EVIDENCE_TEMP_ROOT>/guard-c1c3-test-20261119/json_compat.py"
python "<EVIDENCE_TEMP_ROOT>/guard-c1c3-test-20261119/realrepo_scan.py"
```

PowerShell 5.1 语法与编码检查使用 `[System.Management.Automation.Language.Parser]::ParseFile` 及字节级 BOM/CRLF/裸 LF 统计，结果见 1.3。

### 5.3 测试过程中的夹具修正说明

- `fix_runner.py` 首次执行为 19/21：`U-4`、`U-5` 因夹具缺少 `AGENTS.md` 必需基线，触发新契约 `baselineDiscoveryComplete=False`，合法地变为 `indeterminate`/P2。
- 处理方式为在仓库外夹具 `REQ` 中补齐 `AGENTS.md` 必需基线；断言未改、未跳过、未降低阈值。
- 重新执行后 `fix_runner.py` 为 21/21。
- 既有 C1/C3/43 项回归也曾因新 `E_req` 契约与旧夹具不一致而失败，处理方式同为仓库外夹具补齐必需基线，断言未改；最终全部通过。

## 6. JSON 兼容性与降级关联验证结果

### 6.1 旧字段零丢失、新字段仅增量

`json_compat.py` 对比历史原始备份脚本与当前脚本在同一夹具的输出：

```json
{
  "top_lost": [],
  "top_added": [],
  "stats_lost": [],
  "stats_added": [
    "baselineDiscoveryComplete",
    "baselineEnumFailure",
    "baselineMethodFailed",
    "baselineRequiredMissing",
    "copyMethodFailures",
    "copyVerdicts"
  ],
  "finding_lost": [],
  "finding_added": [
    "copyAssessment",
    "copyDegradedMethods",
    "copyDegradedTargets",
    "copyEvaluation"
  ],
  "PASS": true
}
```

结论：既有顶层字段、stats 字段、finding 字段零丢失；新增字段均为契约要求的增量字段。

### 6.2 降级关联验证

- `C3-17`：实际副本检测降级传播至全局 `scanStatus=partial`。
- `C3-18`：注入失败不改变全局 `scanStatus`，仍为 `complete`。
- `DEDUP-1`：注入失败进入 `copyDegradedMethods`，`injected=true`，唯一键无重复。
- `DEDUP-2`：真实失败与注入失败分开保留（真实 2 条，注入 1 条）。
- `DEDUP-3`：注入不计入 `copyMethodFailures`（注入场景与正常场景均为 0）。
- `BA-2`：基线方法失败 → `baselineBlocking=true` → `indeterminate`。
- `BA-3`：目标方法失败 → `targetBlocking=true` → `indeterminate`。
- `BA-4`：强匹配 + 注入失败 → `confirmed-copy` 优先，风险 P1。

## 7. 真实仓库只读扫描结果及变化解释

扫描命令使用 `realrepo_scan.py`，参数：`-Path <REPO_ROOT> -Json -MaxExecutionTimeSec 120 -MaxFileCount 20000 -MaxDepth 6`。

### 7.1 修复后扫描结果

```text
SUMMARY: scan=partial P0=0 P1=0 P2=5 INFO=655 | files=660 full=554 meta=105 notscanned=1 unparseable=1 oversize=36 overDepthDirs=7 excludedDirs=4 errors=1 degraded=0 methodFailures=0 verdicts[confirmed=0 nomatch=529 indet=0 notEval=106] unscannedRanges=14 | elapsed=12.02s
scanStatus: partial | reason: 排除目录 unity-project/Logs 轻量检测达到 200 文件上限
ruleVersion: guard-public-memory-readonly/1.1-fix
copyDetectionDegraded: 0 copyMethodFailures: 0
copyVerdicts: confirmedCopy=0, noMatchComplete=529, indeterminate=0, notEvaluated=106
scanErrors: 1 unscannedRanges: 14 blindSpots: 106
gitOptionalLocksRestored: True
finding-level verdict distribution: no-match-complete=529, not-evaluated=106, None=25
```

P0/P1/P2 明细：

```text
P2 deliverables/阶段B只读扫描器缺陷修正报告.md | verdict=no-match-complete | reason=long-term-context-markers
P2 deliverables/阶段B第一阶段C1+C3实施报告.md | verdict=no-match-complete | reason=unknown-purpose-or-incomplete-scan
P2 docs/20-美术/明日神明-美术方向板.miora | verdict=not-evaluated | reason=unparseable-or-unreadable
P2 docs/60-执行/17-阶段B公共记忆只读扫描器设计.md | verdict=no-match-complete | reason=long-term-context-markers
P2 tools/guard-public-memory-readonly.ps1 | verdict=no-match-complete | reason=long-term-context-markers
```

### 7.2 与修复前扫描对比

| 指标 | 修复前 | 修复后 | 解释 |
|---|---:|---:|---|
| P0 | 0 | 0 | 无变化。 |
| P1 | 0 | 0 | 无变化。 |
| P2 | 4 | 5 | 新增 1 个被扫描文件 `deliverables/阶段B第一阶段C1+C3实施报告.md`；既有 finding 无一风险升级。 |
| INFO | 655 | 655 | 无变化。 |
| files | 659 | 660 | 同上，仓库中多出一个 deliverables 报告文件。 |
| scanStatus | partial | partial | 原因一致：排除目录轻量检测 200 文件上限。 |
| scanErrors | 1 | 1 | 同一 `.miora` 文件解析失败，无新增错误。 |
| unscannedRanges | 14 | 14 | 分类一致：`excluded-dir=4`、`excluded-light-count=3`、`depth-limit=7`。 |
| blindSpots | 106 | 106 | 无变化。 |
| copyDetectionDegraded | 0 | 0 | 真实仓库无副本检测降级。 |
| copyVerdicts.noMatchComplete | 528 | 529 | 随新增文件增加 1。 |
| baselineRequiredMissing | 字段不存在 | 0 | 新契约字段，真实仓库必需基线齐备。 |
| baselineEnumFailure | 字段不存在 | 0 | 新契约字段，memory 枚举无失败。 |
| baselineMethodFailed | 字段不存在 | 0 | 新契约字段，基线方法计算无失败。 |
| baselineDiscoveryComplete | 字段不存在 | True | 新契约字段，基线发现完整。 |

路径级比较：新增路径 1 个（`deliverables/阶段B第一阶段C1+C3实施报告.md`），移除路径 0 个，共有路径中风险等级、reason、四态判定变化 0 个。因此 P2 增加 1 完全由仓库文件增加解释，不是 C1/C3 修正造成的误报或风险升级。

### 7.3 INFO、scanStatus、未扫描范围解释

- P0/P1：真实仓库未发现高风险私有记忆目录命中或强副本命中。
- P2：5 条均为保留盲区或项目知识特征/用途未确认，未自动清理。
- INFO：655 条为已核验公共治理文件、业务文档、正常项目资产或 `no-match-complete` 结果；`no-match-complete` 只表示完整比较后未发现副本，不等同于对所有盲区作安全保证。
- `not-evaluated`：106 条对应元数据扫描、超限、无法解析等未进入副本比较链的文件，明确保留盲区。
- `scanStatus=partial`：由既有排除目录轻量检测文件数上限触发，与副本检测降级无关（`copyDetectionDegraded=0`、`copyMethodFailures=0`）。
- 未扫描范围 14 项与修复前完全一致，未扩大或缩小扫描范围。

## 8. 剩余风险、异常和未完成事项

1. 真实仓库扫描仍为 `partial`，原因是排除目录轻量检测达到 200 文件上限及 7 个深度超限目录；这是既有扫描边界，本轮未改变。
2. `docs/20-美术/明日神明-美术方向板.miora` 仍解析失败并保留 P2/盲区，本轮未处理该并行美术文件。
3. 新增 `E_req` 契约会使缺少必需基线的测试夹具合法地进入 `indeterminate`/P2；已完成仓库外夹具补齐，不属于生产实现缺陷。
4. `copyDegradedMethods` / `copyDegradedTargets` 的冲突场景通过去重与 `degraded-dedup-conflict` scanError 记录，真实仓库未触发；测试覆盖为构造夹具验证。
5. 本轮未实施 C2/C4/C5，未修改治理文件、并行美术文件或 `deliverables/`，未执行任何 Git 写操作。
6. 本轮未宣布阶段 B 整体关闭，等待用户评审。

## 9. 是否满足本轮验收条件

**满足。**

- 实施前保护检查全部通过，SHA256 与授权要求一致。
- 仓库外独立备份已建立且哈希记录完整。
- 唯一修改的生产文件为 `tools/guard-public-memory-readonly.ps1`。
- C1、C3-A、C3-B 三份契约均已落实并有测试证据。
- 93 项测试断言全部通过，失败 0；无删除、跳过或降低断言。
- PowerShell 5.1 语法、UTF-8 BOM、CRLF、裸 LF 检查通过。
- JSON 旧字段零丢失，新字段仅增量。
- 仓库外测试夹具可复现：所有测试运行器与夹具均位于 `<EVIDENCE_TEMP_ROOT>\...`，仅引用生产脚本绝对路径；测试注入使用的 `GUARD_TEST_INJECT_HASH_FAIL` 在本轮实施前备份及历史原始备份中已存在，本轮未新增测试专用环境钩子。
- 真实仓库只读扫描已完成，P0/P1/P2、INFO、`scanStatus`、未扫描范围变化均已解释；共有路径无风险变化。
- 未提交、未推送、未创建 Tag、未修改治理文件、未宣布阶段 B 整体关闭。

报告完成，按要求停止，等待用户评审。
