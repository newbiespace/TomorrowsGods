# 阶段 B 第一阶段 C1+C3 定向只读验收报告

- 验收时间：2026-11-19
- 验收性质：正式验收前定向只读核验；不设计方案、不修复代码、不重跑 51 项测试、不执行真实仓库扫描
- 目标仓库：`D:\Work\GitHub\Tomorrow-s-Gods`
- 目标文件：`tools/guard-public-memory-readonly.ps1`
- 判定口径：每项限用「通过 / 有条件通过 / 不通过 / 证据不足」；对非「通过」项列代码证据，不提出未经授权的修改

---

## 1. 执行前保护检查

| 检查项 | 实测值 | 结论 |
|---|---|---|
| 仓库路径 | `D:\Work\GitHub\Tomorrow-s-Gods`（`/d/Work/GitHub/Tomorrow-s-Gods`） | 一致 |
| 分支 | `chore/unified-public-memory-governance` | 与报告 §1 一致 |
| HEAD | `3a038f16aad5a11b11b5ff38042266539507c4d8` | 已记录 |
| 目标脚本 SHA256 | `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc` | **与报告基线完全一致，停止条件未触发** |
| 实施报告 | 存在；SHA256 `707e902178729a55c41fed3c15858058690de9079939025ae89b58945195feb2`；CRLF=144 / 裸 LF=0 | 存在且格式合规 |
| 仓库外原始备份 | 存在；`C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1`；SHA256 `7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3` | 与报告 §8 一致 |
| Git 工作区 | 5 项已修改（AGENTS/BACKLOG/CHANGELOG/美术交接卡/memory）+ 4 项未跟踪（deliverables、美术清单、设计文档、目标脚本） | 与报告 §7 逐条一致 |
| 其他会话修改迹象 | 核验前后两次哈希相同；工作区无新增/丢失变动 | 无 |

**只读性自证**：全程仅读取脚本、实施报告、仓库外既有测试 JSON 样本；核验前后目标脚本 SHA256 恒为 `b571c592...`；未执行扫描、未重跑测试、未改动任何仓库文件。

---

## 2. C1 业务文档阈值核验

### 2.1 代码证据（精确行号与原文）

| 环节 | 行号 | 关键表达式 |
|---|---|---|
| 阈值定义 | 254 | `$minKnowledgeHits = 2` |
| 业务文档规则 | 205 | `$businessDocRule = '^docs/.+\.md$'` |
| knowledgeHits 计算 | 495–497 | `foreach ($mk in $knowledgeMarkers) { if ($lower.Contains($mk.ToLowerInvariant())) { $hits++ } }` → `$out.knowledgeHits = $hits` |
| 业务文档识别 | 831 | `$isBusinessDoc = ($Rel -match $businessDocRule)` |
| 知识证据基础记录 | 886 | `if ($info.knowledgeHits -ge $minKnowledgeHits) { $basis.Add(...) }` |
| **hasKnowledge 最终表达式** | 898 | `$hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $minKnowledgeHits)` |
| 风险分支使用 hasKnowledge | 901 / 907 / 926 | `if ($hrHit -and $hasKnowledge)` / `elseif ($info.toolContext -and $hasKnowledge -and -not $isBusinessDoc)` / `elseif ($hasKnowledge)` |
| **业务文档阈值4** | 927 | `$kb = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }` |
| 阈值应用 | 928 | `if ($info.knowledgeHits -ge $kb) { $risk='P2' ... } else { $risk='INFO'; ... 'business-doc-below-knowledge-threshold' }` |
| 元描述仅进 basis | 875–887 | `metaRuleHits` 累加后仅 `$basis.Add("...仅记录，不抵消知识证据、不参与风险判定")` |

### 2.2 从阈值到风险的调用链

`Get-ContentInfo`(495–497 统计 knowledgeHits) → `Judge-File`(831 判定 isBusinessDoc；898 计算 hasKnowledge) → 风险分支链(901–970)：
- 926–933：`elseif ($hasKnowledge)` 内以 `$kb` 决定 P2 / INFO —— **业务文档阈值4在此真正生效**（hits=2/3 → INFO；hits≥4 → P2）。
- 901：`$hrHit -and $hasKnowledge` → P0，此处用的是固定阈值2。
- 907：已含 `-not $isBusinessDoc`，明确排除业务文档 → 不构成绕过。

### 2.3 必答问题逐条回答

1. **普通文件是否实际使用阈值2？——是。** `$hasKnowledge`（898）与 `$kb` 的 else 分支（927）均为 2；886 行 basis 记录也用 2。
2. **业务文档是否实际使用阈值4？——是（在 long-term-context-markers 分支）。** 927–928 行 `$kb=4` 决定 P2/INFO，效果真实：业务文档需 4 个命中才判 P2。
3. **hasKnowledge 是否使用了按文件类型选择的最终阈值？——否。** 898 行 `hasKnowledge` 固定用 `$minKnowledgeHits`（2）；类型化阈值在下游 927 行 `$kb` 才计算。属"两段式"实现（hasKnowledge 用统一门槛，kb 用类型化定罪阈值）。
4. **是否存在后续分支绕过或覆盖该阈值？——存在一处需裁定的机制。** 901 行 P0 分支 `hrHit + hasKnowledge` 对业务文档仍用阈值2，未引入 `$kb`；若业务文档路径同时命中高风险路径判据（如 `docs/.../memory.md`，见 324–348 行 `Test-HighRiskPath` 的 346 行文件名判据），hits=2/3 也会走 P0。该分支属高风险路径独立强判据，是否视为"绕过业务文档阈值4"取决于确认单对阈值4适用范围的界定（仅约束 long-term-context-markers，还是约束所有知识判据）。907 行 P1 分支已正确排除业务文档。
5. **元描述是否仍能影响知识阈值或清除知识证据？——否。** 898 行 hasKnowledge 无 `isRuleDefText`/`metaRuleHits` 项；875–887 行 `metaRuleHits` 仅追加 basis。原抵消逻辑代码引用已清零。

### 2.4 结论：**有条件通过**

两个阈值均真实参与风险判定（非仅变量定义）；元描述不影响阈值、不清除证据。但（a）`hasKnowledge` 表达式本身未按文件类型选择阈值，类型化在下游 `$kb` 实现；（b）901 行 P0 分支对业务文档沿用阈值2。请评审裁定该两段式结构与 P0 分支是否符合确认单意图。本轮不修改。

---

## 3. JSON 字段映射核验

### 3.1 原定字段 vs 实际字段

| 原定（确认单） | 实际（生产脚本/JSON） | 落地位置 |
|---|---|---|
| finding 级 `copyAssessment` | finding 级 `copyEvaluation` | 991–998（Judge-File 写入 `$finalExtra`） |
| `copyDegradedMethods` | 无同名扁平字段；信息分散于 `copyEvaluation.targetMethods`、`copyEvaluation.methods[].state`、`comparisons[].methods`；stats 仅有计数 `copyMethodFailures` | 695–703、724、766、83 |
| `copyDegradedTargets` | 无同名全局清单；降级目标由 `finding.path` + 该 finding 的 `copyEvaluation.failedMethods/degradedBaselines` 关联体现；基线降级由 `comparisons[].baseline` + `degradedBaselines` 体现 | 596–597、766、805、831 |

**Grep 实证**：`copyAssessment` / `copyDegradedMethods` / `copyDegradedTargets` 三个标识符在目标脚本中**零匹配**；JSON 输出结构（1118–1132）的 stats 仅含 `copyMethodFailures`、`copyVerdicts`，findings 内仅含 `copyEvaluation`。

### 3.2 copyEvaluation 完整结构（991–998）

`verdict`、`risk`、`reason`、`targetMethods`（三方法状态）、`methods`（state/injected/fingerprint）、`comparisons`（逐基线逐方法）、`matchType/matchSource/matchRange/similarity`、`evaluatedMethods/comparableBaselines/failedMethods/degradedBaselines`。

### 3.3 必答问题逐条回答

- **copyEvaluation 是否可完整替代 copyAssessment？——语义上可以。** 四态 assessment（verdict/risk/reason）、方法状态、逐基线比较均完整承载，且比"assessment"更细。属命名差异 + 结构增强。
- **copyDegradedMethods 是否已完整实现？——信息可重建，但无独立字段。** 目标方法失败名可由 `methods[].state='failed'`/`targetMethods` 推导，基线方法失败名可由 `comparisons[].methods` 推导，注入与否由 `injected` 区分；但没有"降级方法名清单"字段，stats.copyMethodFailures 只记次数（不含方法名）。
- **copyDegradedTargets 是否已完整实现？——信息可重建，但无独立清单。** 降级目标 = 对应 finding 的 `path`；基线降级影响 = `comparisons[].baseline` + `degradedBaselines` 计数。要形成"全局降级目标清单"需遍历所有 finding 聚合，脚本未提供该汇总字段。
- **信息缺失/职责混淆/口径不一致？**
  - 信息未实质丢失，但字段职责从"独立降级清单"改为"嵌套状态位 + stats 计数"；
  - `copyMethodFailures` 口径（707–713）：仅统计**目标侧**三方法中 `state='failed'` 且 `injected=false` 的次数，跨文件累加；**不含基线侧失败**（基线失败体现在 `copyDetectionDegraded` 与 `degradedBaselines`）。注入失败仍无条件计入 `copyDetectionDegraded`（563/587），但该字段不参与任何判据。
  - `copyVerdicts` 口径（980–986）：按每个 finding 的 `copyEval.verdict` 四态各计 1 次。
- **纯命名差异还是实质性偏差？——命名差异 + 结构重组的混合。** `copyAssessment→copyEvaluation` 主要是命名差异；另两个原定字段未以约定形式落地，信息靠现有结构重建，属结构性偏差。

### 3.4 结论：**有条件通过**

原定字段的信息与语义基本可由实际结构重建，无实质信息丢失；但三个原定字段名均未按其约定形态实现，需评审确认是否接受"copyEvaluation 内嵌状态 + stats 计数"替代原定的三个显式字段。本轮不改名、不补字段。

---

## 4. 测试注入与实际降级核验

### 4.1 关键调用链

| 环节 | 行号 | 逻辑 |
|---|---|---|
| 注入识别 | 104–107 | `Test-CopyMethodInjected`：读 `env:GUARD_TEST_INJECT_HASH_FAIL -in @('both',$Which)`，仅 norm/para |
| 实际降级登记 | 109–111 | `Register-ActualCopyDegradation`：仅置 `$script:actualCopyDegraded=$true` |
| SHA256 | 536–546 | catch：Add-ScanError + Register（无条件）+ 返回 `state='failed'`、`injected=false` |
| NormHash | 548–567 | catch：Add-ScanError + `copyDetectionDegraded++` + `if(-not injected) Register` + 返回 `failed`/`injected=$injected` |
| ParaHashes | 569–591 | 同 NormHash |
| 副本评估 | 705–717 | `failedMethods` 统计全部 failed（含注入）；`copyMethodFailures` 仅非注入（712）；`evaluatedMethods` 仅 ok（716） |
| 四态判定 | 774–791 | `$anyFailed = failedMethods>0 或 degradedBaselines>0`（775，含注入失败）；`strong` 优先（781） |
| finding 风险 | 974–978 | `indeterminate 且 risk='INFO'` → 提升 P2，前缀 `copy-verdict-indeterminate` |
| 全局传播 | 1105–1107 | `actualCopyDegraded 且 scanStatus≠failed` → `Set-ScanStatus 'partial'` |

### 4.2 三条必验关系

- **A 测试注入失败**：方法状态记 failed（565/589）；未确认匹配时 `anyFailed=true`（注入失败计入 failedMethods）→ indeterminate → P2（974–978）；`if(-not injected)` 阻止 Register → 全局实际降级状态不被污染（564/588）。既有 JSON 样本佐证：C3-8/9/10/11/18 PASS。→ **满足**
- **B 真实失败**：方法状态 failed；indeterminate/P2；`actualCopyDegraded=true` → 收尾 `scanStatus=partial`（1105–1107）；Add-ScanError + MethodState.error/fingerprint 保留可审计信息。样本佐证：C3-12/13/17 PASS。→ **满足**
- **C 已确认副本**：`if ($strong)` 为四态判定首分支（781），confirmed-copy/P1 不受 anyFailed 或其他方法失败清除。样本佐证：C3-4/5/14、COMBO-1（`{verdict:confirmed-copy, risk:P1, tm:{sha256:ok, normHash:failed, paragraphHashes:failed}}`）PASS。→ **满足**

### 4.3 特别检查：injected 标记的作用域

injected 仅影响三处：712 行 stats.copyMethodFailures 计数、564/588 行是否 Register-ActualCopyDegradation、700 行 methods[].injected 可审计字段。它**未**参与：finding 风险豁免（注入失败照样 indeterminate→P2）、四态判定豁免（注入失败照样使 anyFailed=true）、方法失败记录豁免（methods[].state 仍为 failed）、no-match-complete 完整性豁免（注入失败使 anyFailed=true，阻止该态）。→ **满足**

### 4.4 附注（不构成不通过）

- SHA256 方法无注入钩子（注入仅 norm/para，104–107）；不影响 A/B/C 逻辑。
- 注入失败仍无条件增加 `copyDetectionDegraded`（563/587），属 stats 层痕迹，不影响判据与 scanStatus。
- 本项为静态调用链核验，未重跑测试；上述样本来自既有 `c3-results.json`（只读解析，22/22 PASS）。

### 4.5 结论：**通过**

---

## 5. no-match-complete 完整性核验

### 5.1 触发条件（774–791）

```
$strong      = $best -and ($best.type -in @('sha256-identical','normalized-identical'))
$anyFailed   = ($failedMethods -gt 0) -or ($degradedBaselines -gt 0)
$complete    = ($evaluatedMethods -ge 1)
判定：if strong → confirmed-copy
      elseif baseline.Count -eq 0 → not-evaluated
      elseif anyFailed -or -not complete → indeterminate
      else → no-match-complete
```

即 no-match-complete 的充分条件为：**无强匹配 + 有可比基线 + 零方法失败 + 零基线降级 + 至少一方法 ok**。

### 5.2 逐项核对（任务十问）

| # | 检查项 | 结论 | 证据 |
|---|---|---|---|
| 1 | 至少一个适用公共基线 | 满足 | 782 行 `baseline.Count -eq 0 → not-evaluated` |
| 2 | 检查所有适用公共基线 | 满足 | 719 行 `foreach ($b in $baseline)` 遍历全部基线 |
| 3 | 检查所有适用方法 | 满足（定义见下） | 692–694 三方法独立执行；每基线 727–764 做三方法比较 |
| 4 | SHA256 失败阻止完整 | 满足 | 730–731 记 failed → failedMethods++ → anyFailed → indeterminate |
| 5 | normHash 失败阻止完整 | 满足 | 743–744 同上 |
| 6 | paragraphHashes 失败阻止完整 | 满足 | 760–761 同上 |
| 7 | 基线读取/解码失败传播 | 满足 | 638–644 解码失败 → Register + norm/para=failed → 721 行 degradedBaselines++ → anyFailed |
| 8 | 目标未完成适用方法阻止完整 | 有条件 | failed 会阻止；`not-applicable` 不阻止（见 5.3） |
| 9 | 比较循环提前退出误判完整 | 满足 | 719–772 foreach 无 break/提前退出 |
| 10 | not-applicable/not-evaluated 计入成功完成 | 满足（未计入） | 716 行 evaluatedMethods 仅统计 `state='ok'`；not-applicable/not-evaluated 不计入 |

### 5.3 核心裁定点

`$complete = ($evaluatedMethods -ge 1)`（776 行）字面上即任务红线所述"至少一种方法成功"。但它**不是** no-match-complete 的单独充分条件——须同时满足 `anyFailed=false`（零方法失败、零基线降级），故"一方法成功 + 其他方法失败"不会误判完整（失败由 anyFailed 兜住）。真正的语义缺口在 `not-applicable`：若某方法因"正文无可比对单元"返回 not-applicable（530 行定义），它既不计入成功也不视为失败，不阻止 no-match-complete；若把 not-applicable 界定为"方法非适用"，则逻辑自洽；若界定为"未完成的方法"，则存在"单方法成功即判完整"的缺口。790 行 reason 将 `$evaluatedMethods` 表述为"适用方法"，与"成功方法"存在措辞出入。

### 5.4 结论：**有条件通过**

完整性条件实为"零失败 + 零基线降级 + 有基线 + ≥1 成功"的合取，方法失败与基线失败均能阻止错误完整判定，未发现"至少一种方法成功即忽略其他失败"的实际路径。请评审裁定 not-applicable 是否应视为"遗漏"，以及 evaluatedMethods≥1 的完整性定义是否满足确认单"所有适用方法均完成有效比较"的严格口径。本轮不修改。

---

## 6. 总体验收意见

| 核验项 | 判定 | 一句话理由 |
|---|---|---|
| 1. C1 业务文档阈值 | **有条件通过** | 阈值2/4 均真实生效、元描述不抵消；但 hasKnowledge 用固定2 + 下游 kb 两段式、901 行 P0 分支对业务文档用阈值2，待裁定 |
| 2. JSON 字段映射 | **有条件通过** | 信息可由 copyEvaluation + stats 重建，但原定三字段名零实现，属命名+结构偏差，待裁定 |
| 3. 测试注入/实际降级分流 | **通过** | A/B/C 三条关系与注入作用域均满足；注入不改变 finding 风险与四态 |
| 4. no-match-complete 门槛 | **有条件通过** | 失败/降级均能阻止错误完整判定；not-applicable 语义与 evaluatedMethods≥1 定义待裁定 |

---

## 7. 最终结论

1. **C1 是否可以验收？** —— 有条件通过后可验收。阈值效果达成、元描述抵消已清除；需先裁定 hasKnowledge 两段式结构与 P0 分支阈值口径是否被接受。
2. **C3 是否可以验收？** —— 有条件通过后可验收。注入/实际降级分流与四态风险传播符合要求；需先裁定 JSON 字段命名/结构偏差与 no-match-complete 完整性定义。
3. **是否需要独立最小修正轮？** —— 取决于上述三项裁定：若评审接受现状（两段式阈值、字段重组、not-applicable 属非适用），则不需要；若要求字段严格一致 / hasKnowledge 类型化 / no-match-complete 收紧，则应另立**独立最小修正轮**（本轮不得转化）。
4. **是否具备关闭阶段 B 第一阶段的条件？** —— 当前**不具备完全关闭条件**。须由用户先对三项"有条件"事项作出裁定；裁定为"接受现状"后方可关闭。

---

## 8. 停止条件声明

本报告为定向只读验收结果，未修改生产脚本、测试文件、实施报告、CHANGELOG、BACKLOG、AGENTS.md、memory 或任何其他仓库文件；未执行真实仓库扫描；未重跑 51 项测试；未创建 Tag / commit / push / 切换分支；未删除或覆盖任何备份；未触碰并行美术文件；未实施 C2/C4/C5；未根据核验结果自行修复任何问题。

本报告存于仓库外临时目录（`C:\Users\H\AppData\Local\Temp\guard-c1c3-acceptance-20261119\`），不写入仓库。**验收结论通过不代表获得后续代码修改、Git 提交或下一阶段实施授权。等待用户评审与裁定。**
