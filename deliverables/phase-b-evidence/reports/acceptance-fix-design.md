# 阶段 B 第一阶段 C1+C3：验收缺陷最小修正设计方案

> 任务性质：独立的最小修正**设计**轮。本方案只做设计，不实施代码修改、不重跑测试、不真实扫描、不提交/推送/建 Tag。
> 依据：《实施报告》《定向只读验收报告》《验收争议项补充核验报告》及用户本轮正式裁定。
> 报告生成时间：2026-11-19

---

## 1. 当前实现与验收结论摘要

### 1.1 执行前保护检查

| 检查项 | 结果 |
|---|---|
| 仓库路径 | `D:\Work\GitHub\Tomorrow-s-Gods` |
| 当前分支 | `chore/unified-public-memory-governance` |
| HEAD | `3a038f16aad5a11b11b5ff38042266539507c4d8` |
| 目标脚本 SHA256 | `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc`（**与最近核验记录一致，停止条件未触发**） |
| 仓库外原始备份 | `C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1`，SHA256 `7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3`（完好） |
| 脚本格式 | BOM=True，CRLF=1163，裸 LF=0，BYTES=67976 |
| Git 工作区 | 9 项状态与前序轮次一致；本轮未做任何改动 |

### 1.2 三项验收结论回顾

| 争议项 | 补充核验结论 | 本轮裁定 |
|---|---|---|
| C1 业务文档阈值与 P0 链 | 不通过 | **必须修正** |
| C3-A JSON 字段结构差异 | 有条件通过（B 类：命名与层级调整，语义基本完整） | **必须明确字段接口** |
| C3-B no-match-complete 覆盖率 | 不通过（严格口径） | **必须收紧完整性判定** |

### 1.3 根因归纳

- **C1 根因**：类型化阈值（业务文档 4）与统一知识判定（`$hasKnowledge`）不在同一计算阶段——`$hasKnowledge`（L898）先按固定阈值 2 定稿，`$kb`（L927）在下游 P2 分支才计算，导致 P0（L901）、P1（L907）先于阈值 4 生效。
- **C3-A 根因**：确认单字段与实现字段是"改名 + 层级重组"，但没有显式的降级对象级清单（`copyDegradedMethods`/`copyDegradedTargets` 无对应实体），信息只能跨字段推导。
- **C3-B 根因**：`no-match-complete` 的完整性仅由 `$complete = ($evaluatedMethods -ge 1)`（L776）证明，未校验"所有适用方法对所有基线都产出明确 no-match"，且 `not-applicable` 在比较循环 `else` 分支（L733/746/763）被兜底产生，可能掩盖未执行的比较。

---

## 2. C1 最小修正设计

### 2.1 设计原则（严格对齐裁定）

1. 普通文件阈值 **2**、业务文档阈值 **4** 数值不变（禁止降低阈值）。
2. 阈值选择集中到**唯一一处**，在统一知识特征判定阶段完成。
3. `$hasKnowledge` 是知识判定的**唯一结果变量**，P0/P1/P2/INFO 全部复用它，任何分支不得自行重算阈值。
4. `$hrHit` 等独立路径证据的原有语义保持不变（P0 `hrHit∧hasKnowledge`、P1 独立 `hrHit` 分支均保留）。
5. 元描述仅进 basis，不参与知识判定、不抵消证据、不改变阈值。
6. 不新增任何身份白名单、路径白名单。

### 2.2 五阶段职责划分（裁定要求明确区分）

| 阶段 | 变量/位置 | 职责 |
|---|---|---|
| ① 文件类型识别 | `$isBusinessDoc`（L831，`$businessDocRule='^docs/.+\.md$'` L205） | 仅判定文件是否为业务文档，不接触阈值 |
| ② 知识特征计数 | `$info.knowledgeHits`（Get-ContentInfo L495–497） | 统计 `$knowledgeMarkers` 命中数，与文件类型无关 |
| ③ 类型化阈值选择 | **新增（统一阶段）** `$knowledgeThreshold = if ($isBusinessDoc) {4} else {$minKnowledgeHits}` | 唯一阈值定义点 |
| ④ hasKnowledge 最终结果 | `hasKnowledge = (state='full') ∧ (knowledgeHits ≥ knowledgeThreshold)` | 唯一知识判定结果 |
| ⑤ 风险等级判定 | L901/P0、L904/P1、L907/P1、L926/P2 等 | 只消费 ④，不重算阈值 |

### 2.3 具体代码变更（均在 `Judge-File` 内，1 个函数）

**变更 1 — L898 统一判定（替换原行）**

变更前：
```powershell
$hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $minKnowledgeHits)
```
变更后：
```powershell
# C1 统一知识特征判定：类型化阈值在此唯一选定，下游分支一律复用 $hasKnowledge
$knowledgeThreshold = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }
$hasKnowledge = ($info.state -eq 'full') -and ($info.knowledgeHits -ge $knowledgeThreshold)
```
（`$isBusinessDoc` 在 L831 已先行计算，此处可安全引用；元描述 `$metaRuleHits`（L875–879）仍只进 basis。）

**变更 2 — L926–932 移除下游阈值重算（简化）**

变更前：
```powershell
elseif ($hasKnowledge) {
    $kb = if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }
    if ($info.knowledgeHits -ge $kb) {
        $risk='P2'; ...; $reason='long-term-context-markers'; ...
    } else {
        $risk='INFO'; $reason='business-doc-below-knowledge-threshold'; $suggestion=$infoGateSuggestion
    }
}
```
变更后：
```powershell
elseif ($hasKnowledge) {
    # 阈值已在统一阶段按类型选定；到此处必然满足 knowledgeThreshold，不再重算
    $risk='P2'; $need=$true; $reason='long-term-context-markers'; $suggestion='含高置信项目记忆特征，人工核验是否为伪装存储'
}
```

**设计说明**：删除内层 `if/else` 后，`business-doc-below-knowledge-threshold` 这个 INFO reason 将不再从"知识分支"产生。业务文档 2–3 特征会落入 L954 `verified-business-document` INFO（或 L935 高相似 INFO），风险等级不变（仍为 INFO），仅 reason 口径变化。**此点列入 §13 需用户裁定**：是接受 reason 归并，还是要求保留独立 INFO reason（若保留，需在统一阶段后增加一个"达普通阈值但未达业务阈值"的显式 INFO 分支，仍不重算阈值）。

**变更 3 — L886 basis 展示（可选，不改判定）**

L886 `if ($info.knowledgeHits -ge $minKnowledgeHits) { $basis.Add(...) }` 仅为证据文字，不参与风险判定。建议**保持不变**（它记录"命中数≥2 的事实"，与阈值口径无关）；如需展示类型化阈值，可将文案改为 `知识特征 N 处（阈值 $knowledgeThreshold）`，但不得用它做任何分支判断。

### 2.4 五个场景静态推演（修正后）

| 场景 | 文件类型 | 知识特征数 | `$knowledgeThreshold` | `$hasKnowledge` | 知识分支 | 是否可能 P0/P2 | 其他分支 |
|---|---|---:|---:|---|---|---|---|
| A1 | 普通文件 | 2 | 2 | true | 满足 | hrHit→P0；无 hrHit→L926 **P2** | 否 |
| A2 | 普通文件 | 1 | 2 | false | 不满足 | 否（hrHit 仅走 L904 **P1**） | 分类 INFO / 兜底 P2 |
| A3 | 业务文档 | 4 | 4 | true | 满足 | hrHit→P0；无 hrHit→L926 **P2** | 否 |
| A4 | 业务文档 | 3 | 4 | false | **不满足** | **否**（hrHit 仅走 L904 **P1**，不再 P0） | L954 **INFO** |
| A5 | 业务文档 | 2 | 4 | false | **不满足** | **否**（hrHit 仅走 L904 **P1**） | L954 **INFO** |

关键修正效果：**A4/A5 在 `$hrHit=true` 时不再经 L901 进入 P0**（此前 $hasKnowledge 用阈值 2 会误进 P0），阈值 4 在 P0/P1/P2/INFO 全链路一致生效。

### 2.5 回归影响预判

- 既有 C1-1..C1-7、T/F/G/H/I 回归中，凡是断言"业务文档 2–3 特征 + hrHit → P0"的用例需按裁定更新（若有）；断言"业务文档仍 INFO"的用例保持 PASS。
- 阈值常量 `2`/`4` 数值不变，§C1 第 1、2 点满足；`$isRuleDefText` 已清零，元描述抵消仍不存在。

---

## 3. C3-A JSON 字段接口设计

### 3.1 需用户先确认的结构性问题（不自行假设）

裁定明确"不要自行假设原确认单未定义的字段结构"。以下 6 项须用户裁定后方可定稿：

| 编号 | 结构性问题 | 选项 A | 选项 B |
|---|---|---|---|
| Q1 | `copyAssessment` 与 `copyEvaluation` 关系 | 新增 `copyAssessment`，`copyEvaluation` 保留为别名（双写同一对象） | 直接改名，不保留旧名 |
| Q2 | `copyDegradedMethods` 层级与类型 | finding 级 `string[]`（本目标 failed 方法名） | 对象数组 `[{method, injected, scope}]` |
| Q3 | `copyDegradedTargets` 层级 | stats 级全局清单（所有降级目标文件） | finding 级（每 finding 自带，无全局清单） |
| Q4 | 目标级 vs 基线级降级的区分方式 | 两个独立清单：`copyDegradedTargets`（目标级）+ `copyDegradedBaselines`（基线级） | 单一清单带 `scope: target\|baseline` 字段 |
| Q5 | 注入失败是否进入降级清单 | 进入，但 `injected=true` 标记 | 不进入（仅实际降级进入） |
| Q6 | stats 级 `copyMethodFailures`/`copyVerdicts` 是否保留 | 保留（兼容下游） | 移除 |

### 3.2 建议方案（待裁定后实施）

**finding 级 `copyAssessment`** —— 与现 `copyEvaluation` 结构一致（改名即可无损替代）：

```
copyAssessment = {
  verdict: "confirmed-copy" | "no-match-complete" | "indeterminate" | "not-evaluated",
  risk: "P0"|"P1"|"P2"|"INFO",
  reason: string,
  targetMethods: { sha256, normHash, paragraphHashes },   // 目标文件三方法状态
  methods: { <method>: { state, injected, fingerprint } },
  comparisons: [ { baseline, methods:{sha256,normHash,paragraphHashes}, type, ratio, range } ],  // 逐基线逐方法
  matchType/matchSource/matchRange/similarity,            // 匹配结果（兼容别名）
  evaluatedMethods, comparableBaselines, failedMethods, degradedBaselines
}
```
四态取值即现有四态，语义不变。

**finding 级 `copyDegradedMethods`**（建议 `string[]`，本目标级）：

来源：`targetMethods` 中 `state='failed'` 的方法键。例：`["normHash","paragraphHashes"]`。注入失败依 Q5 裁定决定是否列入。

**stats 级 `copyDegradedTargets` / `copyDegradedBaselines`**（建议全局清单，依 Q3/Q4 裁定）：

```
copyDegradedTargets   = [ { path, methods:[...], scope:"target" } ]     // 目标级降级
copyDegradedBaselines = [ { path, methods:[...], scope:"baseline", affects:[<候选目标路径>] } ]  // 基线级降级
```
`affects` 字段记录"该基线降级影响到的候选目标"，满足裁定"能够保留目标文件、方法、基线之间的关联关系"与"区分目标级与基线级降级"。

### 3.3 字段映射与信息完整性判断

| 原定字段 | 实际对应字段 | 是否完整等价 | 是否存在信息损失 |
|---|---|---|---|
| `copyAssessment`（finding） | `copyEvaluation`（finding）—— 结构相同，仅名称不同 | 是（改名即等价） | 无 |
| `copyDegradedMethods` | 无现成字段；可从 `copyEvaluation.methods{}` 中 `state='failed'` 推导 | 否（信息可推导，但无显式字段、无注入区分） | 无信息损失，但无直接审计字段 |
| `copyDegradedTargets` | 无现成字段；需从全部 findings 聚合或新增 stats 清单 | 否（全局对象关系不可从 stats 计数还原） | **存在"对象关联关系"层面的缺失**：`copyMethodFailures`（计数）无法还原哪个目标、哪个方法、哪条基线 |

**偏差归类**：当前属 **B 类（命名与层级调整，语义基本完整）**，但 `copyDegradedMethods`/`copyDegradedTargets` 原定字段**尚未实现为显式字段**，若用户要求字段级严格一致，则升级为 **C 类（结构变化且存在对象关联信息缺失）**。

**兼容保留建议**：`copyEvaluation` 保留为 `copyAssessment` 的同一对象别名（双写，Q1-A），stats 两字段保留（Q6-A），确保既有 43 项回归与任何下游消费零破坏；待下游迁移后再评估移除。

---

## 4. C3 not-applicable 分类规则

### 4.1 适用性矩阵（判定前提，当前代码缺失，建议显式化）

| 方法 | 技术上适用的文件/输入 | 技术不适用的情形 |
|---|---|---|
| `sha256` | 所有可读文件（基于路径读字节） | 文件不可读/被删除 |
| `normHash` | 有非空规范化文本的文件 | 正文为空（规范化后空串） |
| `paragraphHashes` | 有 ≥40 字符段落单元的文本 | 无满足长度阈值的段落 |

### 4.2 八种情形分类表（裁定逐项要求）

| # | 情形 | 归类 | 处理规则 | 当前实现对照 |
|---|---|---|---|---|
| 1 | 方法技术上不支持该文件类型 | **合理 `not-applicable`** | 由适用性矩阵静态判定；须记录原因；不阻断 complete（从适用集合移除） | 无显式矩阵，仅靠"value 空"间接产生（L555/583） |
| 2 | 方法支持但输入为空 | **合理 `not-applicable`** | 须记录 `reason='empty-input'`；是否阻断 complete 依 §5 口径裁定 | L555 norm 空、L583 para 空 → not-applicable |
| 3 | 方法支持但输入读取失败 | **`failed` → indeterminate** | 记 failed + scanError + 实际降级；不得记为 not-applicable | L638–644（基线）、Get-ContentInfo unparseable（目标） |
| 4 | 方法前置条件不满足 | 视前置条件：正文不存在（受限/超限/不可解析）→ **`not-evaluated`**（整个 copyEval）；方法内前置失败 → **`failed`** | 不得归 not-applicable | L868–870 走 NotEvaluated（符合） |
| 5 | 方法因程序分支未执行 | **`not-evaluated`** | 不得计 not-applicable、不得计成功；阻断 complete | 当前未显式区分（隐患） |
| 6 | 某方法仅对部分基线执行 | **不完整 → indeterminate** | 比较数必须 = 适用方法数 × 基线数；不足即阻断 | 当前对所有基线统一循环，无部分执行，但设计须封堵 |
| 7 | 某基线无法解析或解码 | **`failed` + `degradedBaselines++` → indeterminate** | 传播至所有受影响目标；记 scanError | 已实现（L638–644、L721、L1105） |
| 8 | 目标某方法失败但其他方法成功 | 失败方法 `failed`、其余独立完成 | 有强匹配→`confirmed-copy`；否则→`indeterminate`（P2） | 已实现（L774–787） |

### 4.3 核心设计约束

- `not-applicable` **只能由适用性矩阵/输入的确定性事实产生**（情形 1、2），且必须携带 `reason`。
- 当前比较循环 `else` 分支（L733/746/763）在"一侧 ok、另一侧 not-applicable"时把组合标为 `not-applicable`——这类"组合无法比较"应改标为 `not-evaluated` 或显式 `incomparable`，并计入完整性缺口，而**不是**笼统 not-applicable。此项是 C3-B 收紧的关键落点。
- `not-evaluated` 不得自动等同安全（裁定第 6 点）：其 finding 风险不得因该状态被归 INFO（L974 已对 indeterminate 提 P2；not-evaluated 分支本身在目标不可读时由 unparseable/over-size 等 P2 兜底）。

---

## 5. no-match-complete 完整性判定设计

### 5.1 当前实际判定表达式（从代码原形追踪）

```
verdict == no-match-complete
⟺  ¬strong                                   // L774，无强匹配
   ∧ baseline.Count > 0                       // L782，有可比基线
   ∧ failedMethods == 0                       // L775（含注入失败）
   ∧ degradedBaselines == 0                   // L775
   ∧ complete                                // L776: ($evaluatedMethods -ge 1)
```
其中 `evaluatedMethods` 仅统计 `state='ok'` 的方法数（L715–716）。**缺陷**：不要求"每个适用方法对所有基线都产出 no-match"，`not-applicable`/`not-evaluated` 组合被忽略，符合补充核验"不通过"结论。

### 5.2 修正后判定表达式（建议）

定义：
- `M_ok = { m | targetMethods[m].state == 'ok' }`（成功算出指纹的适用方法）
- `M_fail`、`M_na`、`M_ne` 分别为 failed / not-applicable / not-evaluated 方法集合
- 对每个基线 `b`、每个方法 `m`，组合结果 `C(m,b) ∈ {match, no-match, not-applicable, failed, not-evaluated}`（已记入 `comparisons[]` 的 `methods`）

```
no-match-complete ⟺
     baseline.Count > 0
  ∧  M_fail == ∅
  ∧  M_ne   == ∅
  ∧  M_ok   ≠ ∅
  ∧  ∀ m ∈ M_ok : ∀ b ∈ baseline : C(m,b) == 'no-match'
  ∧  ∀ b ∈ baseline : b 的三方法均非 failed（degradedBaselines == 0）
  ∧  ∀ m ∈ M_na : reason ∈ 合理不适用原因白名单 且 ∀ b: C(m,b)=='not-applicable'
  ∧  comparisons 总数 == |M_ok ∪ M_na| × baseline.Count   // 覆盖率硬校验（防部分执行）
```

任何其他情况（且无 strong）→ `indeterminate`（P2）。`strong` 始终最优先 → `confirmed-copy`（P1），不被任何失败清除。

### 5.3 与确认单要求逐项比较

| 确认单要求 | 当前实现 | 修正后 |
|---|---|---|
| 任一可靠方法确认匹配 → confirmed-copy | 满足（strong 首分支） | 保持 |
| 所有适用方法对所有基线完成有效比较才 no-match-complete | **不满足**（仅 evaluatedMethods≥1） | 满足（∀m∈M_ok,∀b 硬校验 + 覆盖率等式） |
| 存在失败/降级/遗漏 → indeterminate | 部分满足（失败/基线降级已覆盖；not-applicable 遗漏未覆盖） | 满足（M_fail/M_ne/M_na 全约束） |
| 合理 not-applicable 与未执行严格区分 | 未显式区分 | 满足（reason 白名单 + M_ne 阻断） |
| not-applicable 不作跳过出口 | **不满足**（循环 else 兜底） | 满足（仅适用性矩阵/空输入可产生，且计入覆盖校验） |
| not-evaluated 不等同安全 | 基本满足 | 保持并显式化 |
| 目标/基线失败传播 | 满足 | 保持 |
| 单方法失败不影响其他方法匹配 | 满足（独立评估） | 保持 |

### 5.4 not-applicable 是否阻断 complete —— 需裁定

- **严格口径（推荐）**：任何适用方法的 `not-applicable`（含空输入）都阻断 `no-match-complete` → `indeterminate`。理由：空输入无法完成有效比较，不能证明无副本。
- **宽松口径**：仅"技术不适用"（情形 1，如某文件类型根本不支持段落哈希）从适用集合移除；"支持但空输入"（情形 2）仍阻断。
- 两者都**禁止**用 `evaluatedMethods>=1` 作为完整性证明。用户须在 §13 裁定采用哪种。

---

## 6. 具体函数和代码位置

| 争议项 | 函数 | 行号 | 变更类型 |
|---|---|---|---|
| C1 | `Judge-File` | L898、L926–932（可选 L886） | 统一阈值上移、删除下游重算 |
| C3-A | `Test-PublicCopy`（返回对象）、`New-NotEvaluatedCopyEval`、`New-Finding`、`Judge-File` JSON 段（L991–998）、stats 初始化（L82–84） | L676–686、L799–806、L593–608、L988–998、L76–90 | 字段改名/新增/兼容别名 |
| C3-B | `Test-PublicCopy`（评估核心） | L688–807（重点 L724、L733/746/763、L774–791） | not-applicable 分类、完整性表达式、覆盖率校验 |
| C3-B（联动） | `Get-NormHash`/`Get-ParaHashes`（not-applicable 产生点） | L555、L583 | 附 reason（如需白名单） |
| 收尾（保持） | scanStatus 传播 | L1104–1106 | 不变 |

---

## 7. 变更文件清单

| 文件 | 变更 | 说明 |
|---|---|---|
| `tools/guard-public-memory-readonly.ps1` | **唯一生产代码改动** | C1 + C3-A + C3-B 全部集中在此单文件 |
| 仓库外测试夹具（`C:\...\guard-c1c3-test-20261119\`） | 测试矩阵更新 | 不在仓库内，符合"单文件最小修改" |
| `deliverables/`、CHANGELOG、BACKLOG、AGENTS.md、memory | **不改** | 无修改授权 |

---

## 8. 变更前后逻辑对照

### C1
- 前：`hasKnowledge = hits≥2`（固定），`$kb=4` 仅在 P2 分支 → P0/P1 用阈值 2。
- 后：`knowledgeThreshold = business?4:2` 统一阶段选出，`hasKnowledge = state=full ∧ hits≥knowledgeThreshold`，全分支复用 → P0/P1/P2/INFO 阈值一致。

### C3-A
- 前：finding 仅 `copyEvaluation`；stats 仅 `copyMethodFailures`（计数）/`copyVerdicts`（计数）。
- 后：finding 增 `copyAssessment`（或别名）/`copyDegradedMethods`；stats 增 `copyDegradedTargets`/`copyDegradedBaselines`（逐对象清单，带目标↔方法↔基线关联）。

### C3-B
- 前：`complete = evaluatedMethods≥1`；组合 else 兜底 not-applicable。
- 后：完整性 = "无失败/无未评估 + 所有适用方法对所有基线 no-match + 覆盖率等式"；not-applicable 仅限确定性理由且计入覆盖校验。

---

## 9. 新增和调整的测试矩阵

### C1 系列（新增/调整）

| 用例 | 夹具 | 断言 |
|---|---|---|
| C1-8 | 业务文档 hits=3 + hrHit（如 `docs/memory.md`） | risk=P1（非 P0），reason 为 high-risk-path；阈值4生效 |
| C1-9 | 业务文档 hits=2 + hrHit | risk=P1（非 P0） |
| C1-10 | 业务文档 hits=4（无 hrHit） | risk=P2（long-term-context-markers） |
| C1-11 | 普通文件 hits=2 + hrHit | risk=P0（阈值2仍生效，未削弱） |
| C1-12 | 普通文件 hits=1 | 不入知识分支 |
| C1-13 | 含规则元描述词组 + hits 达阈值 | 元描述不抵消：仍按阈值判 P2；basis 含元描述说明 |
| C1-14 | 阈值常量静态检查 | `minKnowledgeHits=2`、`knowledgeThreshold` 业务=4 各唯一 |

### C3-A 系列（新增）

| 用例 | 断言 |
|---|---|
| CJ-1 | finding 含 `copyAssessment`，四态取值合法 |
| CJ-2 | `copyAssessment` 与 `copyEvaluation` 内容一致（若采用 Q1-A 双写） |
| CJ-3 | `copyDegradedMethods` 与 targetMethods 中 failed 集合一致 |
| CJ-4 | `copyDegradedTargets`/`copyDegradedBaselines` 能区分目标级/基线级降级 |
| CJ-5 | 基线降级对象的 `affects` 正确指向受影响候选目标 |
| CJ-6 | 正常/降级/未执行/无 finding 四类输出路径字段语义一致 |
| CJ-7 | stats 既有字段零丢失（JSON 兼容性回归） |

### C3-B 系列（新增/调整）

| 用例 | 断言 |
|---|---|
| NC-1 | 强匹配 + 其他方法失败 → confirmed-copy（P1） |
| NC-2 | 三方法全 ok + 全基线 no-match → no-match-complete |
| NC-3 | 单方法失败（注入）→ indeterminate（P2） |
| NC-4 | 基线解码失败 → indeterminate + degradedBaselines≥1 |
| NC-5 | 空文本 normHash not-applicable（严格口径）→ indeterminate；依裁定 |
| NC-6 | 比较数 < 适用方法×基线数（构造部分执行）→ indeterminate |
| NC-7 | not-applicable 不因"至少一方法成功"被判 complete |
| NC-8 | not-evaluated 目标不因四态被豁免风险 |
| NC-9（调整） | 原 C3-6（no-match-complete）在收紧口径下仍 PASS |

---

## 10. 回归测试范围

1. 既有 43 项（T 系列 21 + F/G/H/I 系列 22）全量回归——**不得降低断言、不得跳过**。
2. C1-1..C1-7、C3-1..C3-20、COMBO-1/2 全量回归。
3. 新增 C1-8..14、CJ-1..7、NC-1..9。
4. PowerShell 5.1 语法、BOM、CRLF（裸 LF=0）、JSON 字段兼容性。
5. 真实仓库只读扫描（确认 P2 变化可解释、scanStatus 传播正确）。

> 注：本设计轮**不执行**以上测试；仅列出实施轮应执行的范围。

---

## 11. 兼容性影响分析

| 影响面 | 说明 | 风险 |
|---|---|---|
| JSON 字段 | `copyEvaluation` 若改名，可能破坏下游消费 → 建议双写别名（Q1-A） | 中，可用别名消除 |
| info reason 口径 | C1 删除内层分支后 `business-doc-below-knowledge-threshold` 不再从知识分支产生 → 需裁定 | 低，风险等级不变 |
| 测试断言 | 若有断言业务文档+hrHit→P0，需按修正更新 | 低，属预期修正 |
| 阈值数值 | 2/4 不变 | 无 |
| 扫描性能 | 逐基线逐方法比较结构不变；新增字段为轻量清单 | 低 |
| 备份/工作区 | 不触碰 | 无 |

---

## 12. 回滚方案

- **回滚基线**：本轮开始前脚本 SHA256 `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc`（已备份语义等价物：实施前须先复制当前脚本到仓库外新目录并记录哈希）。
- **回滚步骤**：将实施后的脚本以备份副本覆盖还原 → 校验 SHA256 回到 `b571c592...` → 重跑 43 项回归确认 → 报告回滚完成。
- **触发条件**：任一回归失败且无法在最小范围内修正、或用户裁定撤回、或出现范围外改动。
- **保证**：回滚只影响 `tools/guard-public-memory-readonly.ps1`，不触碰其他文件；原始备份 `7702392d...` 始终保留不覆盖。

---

## 13. 尚需用户裁定的问题

| 编号 | 问题 | 影响 |
|---|---|---|
| D1 | C1：`business-doc-below-knowledge-threshold` INFO reason 是否保留（§2.3 变更 2） | 决定是否新增显式 INFO 分支 |
| D2 | C3-A Q1–Q6 全部结构性问题（字段层级、类型、别名保留、注入区分、stats 字段去留） | 决定 JSON 接口定稿 |
| D3 | C3-B §5.4：not-applicable 是否一律阻断 no-match-complete（严格 vs 宽松口径） | 决定完整性表达式 |
| D4 | 是否要求 `copyDegradedMethods`/`copyDegradedTargets` 实现为**显式字段**（字段级严格一致），还是接受"可从现有结构推导" | 决定是否升级为 C 类偏差处理 |
| D5 | 是否允许删除内层 `$kb` 后业务文档 reason 归并到 `verified-business-document` | 同 D1 |

---

## 14. 是否能够保持单文件最小修改

**结论：可以。**

- C1、C3-A、C3-B 三项修正的落点全部在 `tools/guard-public-memory-readonly.ps1`：
  - C1：`Judge-File` 一处阈值上移 + 一处分支简化（净约 -4/+3 行）。
  - C3-A：返回对象/JSON 段字段改名与新增清单（净约 +20–40 行，取决于 Q1–Q6 裁定）。
  - C3-B：`Test-PublicCopy` 完整性表达式与 not-applicable 分类（净约 +15–30 行）。
- 不涉及其他生产文件；测试改动全部在仓库外夹具；无需修改设计文档/CHANGELOG/BACKLOG（除非用户另行授权）。
- 规避手段：字段接口先按 §13 裁定定稿，避免实施中反复；D1/D3 口径先定，避免二轮返工。

**总体建议**：D1–D5 裁定完成后，本方案可在**单次独立修正实施轮**内以"单文件、可回滚、有完整回归"的方式落地。本设计轮到此停止，等待用户评审与明确授权。
