# 阶段 B 第一阶段 C1+C3 验收争议项补充核验报告

- 核验时间：2026-11-19
- 性质：定向只读补充核验，**非**代码修复轮；不重跑测试、不真实扫描、不修改任何仓库文件
- 依据：《C1/C3 修正实施方案确认单（最终定向修订版）》（仓库内无独立文档，以用户指令为权威口径，与实施报告 §1 一致）、《实施报告》、《定向只读验收报告》
- 复核范围：仅争议项 A / B / C；注入与实际降级分流已通过，本轮不重新打开
- 结论用词：通过 / 有条件通过 / 不通过 / 证据不足

---

## 1. 执行前保护检查

| 检查项 | 实测值 | 结论 |
|---|---|---|
| 目标脚本 SHA256 | `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc` | **与上一轮核验记录一致，停止条件未触发** |
| 仓库外原始备份 | `7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3` | 完好，未删未覆盖 |
| 确认单文档 | 仓库内 Glob `**/*确认单*` 仅命中美术目录无关文件 | 无独立确认单文档，以用户指令为准（证据局限，已声明） |
| 只读性 | 仅读取脚本、测试代码、既有 JSON 样本；未执行扫描/测试；未改仓库文件 | 满足 |

---

## 2. C1 阈值与 P0 判定链

### 2.1 全部定义与使用位置（Grep 实证）

| 变量 | 位置 | 表达式 / 用途 |
|---|---|---|
| `$minKnowledgeHits` | L254 | `= 2`（普通文件阈值定义） |
| `$minKnowledgeHits` 使用 | L886 | basis 记录 `knowledgeHits >= 2`（仅证据，不影响风险） |
| `$minKnowledgeHits` 使用 | L898 | `$hasKnowledge` 表达式 |
| `$minKnowledgeHits` 使用 | L927 | `$kb` 的 else 分支（普通文件） |
| `$hasKnowledge` 定义 | **L898** | `($info.state -eq 'full') -and ($info.knowledgeHits -ge $minKnowledgeHits)` |
| `$hasKnowledge` 使用① | **L901** | `if ($hrHit -and $hasKnowledge)` → **P0** |
| `$hasKnowledge` 使用② | L907 | `elseif ($info.toolContext -and $hasKnowledge -and -not $isBusinessDoc)` → P1 |
| `$hasKnowledge` 使用③ | L926 | `elseif ($hasKnowledge)` → 进入知识判据分支 |
| `$kb` 定义 | **L927** | `if ($isBusinessDoc) { 4 } else { $minKnowledgeHits }` —— **仅在 L926 分支内部计算** |
| `$kb` 使用 | L928 | `if ($info.knowledgeHits -ge $kb)` → P2 或 INFO |

### 2.2 P0 完整触发条件（L901）

```
if ($hrHit -and $hasKnowledge) {
    $risk='P0'; $need=$true; $reason='high-risk-path+knowledge-content'; ...
}
```

- 直接依赖：`$hrHit`（L828 `Test-HighRiskPath $Rel`）与 `$hasKnowledge`（L898，阈值2）。
- 间接依赖：经 `$hasKnowledge` 依赖 `$minKnowledgeHits=2`；**不经 `$kb`，不依赖业务文档阈值4**，且 L901 位于 L927（`$kb` 计算）之前。
- 独立触发条件（问题5）：`$hrHit` 是纯路径判据，与知识特征无关——`Test-HighRiskPath`（L324–348）在路径段命中已知/变体 AI 工具目录、其 memory 类子目录，或末段文件名属于 `$toolContextNames`（L242，含 `claude.md`/`memory.md`/`agents.md` 等）时返回 true（L346）。`$hrHit` 单独命中时走 L904 → P1。

### 2.3 核心事实

1. 业务文档阈值4（`$kb=4`）**只**在 L926–933 这一个分支生效，且 `$kb` 的计算被 L926 的 `elseif ($hasKnowledge)` 门控——只有 `$hasKnowledge=true`（阈值2满足）才会计算 `$kb`。
2. P0（L901）、P1-toolContext（L907）两处知识判据均使用 `$hasKnowledge`（阈值2），**不使用 `$kb`**。
3. 元描述（L875–887）仅进 basis，L898 `$hasKnowledge` 与 L927 `$kb` 均不含 `$isRuleDefText`/`$metaRuleHits`，符合确认单"元描述不参与知识判定、不抵消"。

**证据不足声明**：场景推演中 `state='full'` 为显式假设（若非 full，`$hasKnowledge` 恒 false）；场景仅给定"文件类型 + 知识特征数"，`$hrHit`、`$toolContext`、`$copy` 等变量未给定，故对 P0 采用"条件可达性"表述（`$hrHit=true` 时可达），不臆断实际取值。

---

## 3. C1 五个场景静态推演

公共前提：假设 `$info.state='full'`，无强副本、未超限、未不可解析（使判定能推进到知识分支）；`$isBusinessDoc = ($Rel -match '^docs/.+\.md$')`（L205/L831）；`$kb` 仅在进入 L926 分支时计算。

### A1 普通文件 / 知识特征数=2
- `$hasKnowledge`（L898）= `true && (2>=2)` = **true**
- `$kb`（L927，仅进 L926 才算）= `else` 分支 = **2**
- 知识判定：若到达 L926，`2>=kb=2` → **满足** → P2 `long-term-context-markers`（L929）
- 是否进 P0：L901 `hrHit && hasKnowledge`。若 `$hrHit=true` → **P0 可达**；若 `$hrHit=false` → 不进 P0
- 其他分支：`$hrHit=true` 且已判 P0（优先）；`$toolContext && hasKnowledge && -not isBusinessDoc` 满足 → P1（L907，位于 L926 之前，会先命中）；否则到 L926 判 P2

### A2 普通文件 / 知识特征数=1
- `$hasKnowledge` = `true && (1>=2)` = **false**
- `$kb`：**不计算**（L926 分支不进入）
- 知识判定：不满足；L901/L907/L926 均不因知识命中
- 是否进 P0：**否**（L901 需 `$hasKnowledge=true`；即便 `$hrHit=true` 也只走 L904 → P1 `high-risk-path`）
- 其他分支：按序可能为 strongCopy→P1(L910)、unparseable→P2、over-size(L917)、high-similarity→P2(L934)、paragraph-overlap→P2(L942)、无扩展名→P2(L946)、second-class→INFO(L949)、runtime→INFO(L957)、正常资产→INFO(L960)、兜底→P2(L968)

### A3 业务文档 / 知识特征数=4
- `$hasKnowledge` = `true && (4>=2)` = **true**
- `$kb`（L927）= `if ($isBusinessDoc){4}` = **4**
- 知识判定：到达 L926 时 `4>=kb=4` → **满足** → P2 `long-term-context-markers`
- 是否进 P0：若 `$hrHit=true`（业务文档路径如 `docs/<AI工具目录>/…` 或 `docs/memory.md` 等命中 L346）→ **P0 可达**；否则不进
- 其他：`$toolContext && hasKnowledge && -not isBusinessDoc` 因 `-not isBusinessDoc=false` 被排除（L907），不会走该 P1；高相似副本对业务文档判 INFO（L935–936）

### A4 业务文档 / 知识特征数=3
- `$hasKnowledge` = `true && (3>=2)` = **true**
- `$kb` = **4**
- 知识判定：到达 L926 时 `3>=kb=4` = false → **不满足** → L931 **INFO** `business-doc-below-knowledge-threshold`
- 是否进 P0：L901 `hrHit && hasKnowledge`，此处 `$hasKnowledge=true`（用的是阈值2，非 `$kb=4`）→ **若 `$hrHit=true` 则 P0 可达**，从而绕过业务文档阈值4
- 其他：`$hrHit=false` 时，因 L926 已判 INFO，不再进入后续副本/扩展名分支

### A5 业务文档 / 知识特征数=2
- `$hasKnowledge` = `true && (2>=2)` = **true**
- `$kb` = **4**
- 知识判定：到达 L926 时 `2>=4` = false → **不满足** → L931 **INFO**
- 是否进 P0：同 A4，`$hrHit=true` 时 **P0 可达**（用阈值2），绕过阈值4
- 其他：`$hrHit=false` 时判 INFO

### 3.x 争议判断

- 问题7（普通2 / 业务4 是否严格执行）：**在 L926 知识判据分支内严格执行**（A1→P2、A2→不满足、A3→P2、A4/A5→INFO）。
- 问题6/8（业务文档 2/3 特征是否可能因 hasKnowledge 进 P0、是否有后续分支用固定2绕过阈值4）：**存在**。L901 P0 使用 `$hasKnowledge`（阈值2）且位于 `$kb` 计算之前；业务文档 hits=2/3 且 `$hrHit=true` 时进入 P0 而非阈值4的 INFO 分支。可达性取决于 `$hrHit`；`docs/memory.md`、`docs/claude.md` 等文件名（L242/L346）使"业务文档∧hrHit"在静态上可达。

**结论（争议项 A）：不通过（就"业务文档阈值4全局一致"而言）。**
- 代码证据：L898 `$hasKnowledge` 用阈值2；L901 P0 依赖 `$hasKnowledge` 而非 `$kb`；L927 `$kb=4` 仅存于 L926 分支。
- 逻辑推导：A4/A5 在 `$hrHit=true` 时 bypass 阈值4。
- 缓释事实：`$hrHit` 是独立路径强证据，P0 判据为"高风险路径+知识内容"双重条件；若确认单把 P0 视为独立于"知识阈值判据"的路径判据，则该行为可接受——但确认单明文"业务文档知识特征阈值为4"未限定仅 L926 分支，故按字面判定不通过。
- 证据不足：无独立确认单原文可核对 P0 是否属阈值4约束范围；`$hrHit` 实际取值未经动态扫描确认（本轮禁止扫描）。

---

## 4. JSON 字段结构映射（争议项 B）

### 4.1 实际 finding 结构（既有扫描输出样本 realrepo-scan.json，只读解析）

finding 键（9）：`path`, `classification`, `riskLevel`, `scanStatus`, `gitState`, `basis`, `reason`, `needsManualReview`, `suggestion`, **`copyEvaluation`**（无 finding 级 `copyAssessment`）。

`copyEvaluation` 键（14）：`verdict`, `risk`, `reason`, `targetMethods`, `methods`, `comparisons`, `matchType`, `matchSource`, `matchRange`, `similarity`, `evaluatedMethods`, `comparableBaselines`, `failedMethods`, `degradedBaselines`。
- `targetMethods` / `methods` / `comparisons[].methods` 均以 `sha256`/`normHash`/`paragraphHashes` 三键组织（C3-1/C3-2/C3-16 断言佐证）。
- `comparisons[]` 每项键：`baseline`, `methods`, `type`, `ratio`, `range`——**保留逐基线信息**（多基线同一方法失败时逐条保留，见 L766）。

`stats` 键含 `copyMethodFailures`（int）、`copyVerdicts`（`confirmedCopy`/`noMatchComplete`/`indeterminate`/`notEvaluated` 四计数），无 `copyAssessment`/`copyDegradedMethods`/`copyDegradedTargets`。

### 4.2 原定三字段的可重建性

| 原定字段 | 实际对应字段 | 是否完整等价 | 是否存在信息损失 |
|---|---|---|---|
| `copyAssessment`（finding级） | `finding.copyEvaluation`（L991–998） | **语义等价、结构增强** | 无损失：四态 verdict/risk/reason + 三方法状态 + 逐基线比较 + 匹配别名俱全；仅名称不同 |
| `copyDegradedMethods`（降级方法名） | `copyEvaluation.targetMethods`（三方法状态）、`methods[].state`（含 `injected`）、`comparisons[].methods`（逐基线）、stats.`copyMethodFailures`（仅计数） | **部分等价** | 有损失：目标级可由 `state='failed'` 还原方法名；**基线级降级方法名**散落在 `comparisons[].methods`，无顶层聚合字段；`copyMethodFailures` 为跨文件累加计数，**不含方法名、不含基线级失败**（L708–713 仅统计目标方法且排除注入） |
| `copyDegradedTargets`（降级目标路径） | finding.`path` + 该 finding 的 `copyEvaluation.failedMethods`/`degradedBaselines`；基线路径在 `comparisons[].baseline`；stats.`copyDetectionDegraded`（计数） | **部分等价** | 有损失：目标路径与降级标志同处一个 finding，映射明确；但**无全局"降级目标清单"字段**，须遍历全部 findings 聚合；基线路径有保留，但"哪些目标受该基线降级影响"需由 finding 关联推导 |

### 4.3 逐问核验

- 问题3（无损无歧义重建）：`copyAssessment` 可无损重建（纯改名）；`copyDegradedMethods`/`copyDegradedTargets` 需跨层级聚合，非无损"字段级"重建。
- 问题4（目标级 vs 基线级降级可区分）：**可区分**——目标级看 `targetMethods`/`failedMethods`，基线级看 `comparisons[].methods` 中 `failed` 与 `degradedBaselines`（L721 仅统计基线含 failed 的条目）。
- 问题5（方法失败↔目标路径映射）：**存在明确映射**——`copyEvaluation` 内嵌于 finding，`finding.path` 即目标路径；无需外部连接键。
- 问题6（多基线同一方法失败保留逐基线信息）：**保留**——`comparisons[]` 每项带 `baseline` 路径与三方法状态（L719–766，C3-16 断言 `len>=2`）。
- 问题7（统计可算但对象关系不可还原）：**存在**——stats.`copyMethodFailures` 是跨文件目标方法失败总次数，无法还原"哪个方法在哪个目标失败"；`copyVerdicts` 四态计数无法还原到具体 finding（须遍历 findings 的 `copyEvaluation.verdict`）。
- 问题8（正常扫描与降级扫描输出结构一致）：**一致**——降级与正常均走同一 `New-Finding` + `$finalExtra['copyEvaluation']`（L988–998）结构；差异只在字段取值（`verdict`/`failedMethods`/`degradedBaselines`）。`New-NotEvaluatedCopyEval`（L676–686）返回同名字段骨架，保证未评估路径结构一致。

### 4.4 偏差类别判定

**判定为 B：命名与层级调整，但语义基本完整（附带局部信息损失）。**

- 非 A（纯命名）：`copyDegradedMethods`/`copyDegradedTargets` 由"显式清单字段"改为"嵌套状态 + 全局计数 + finding 关联"，层级与数据粒度均变化。
- 非 C（结构变化且信息损失）：逐基线、逐方法、目标路径与降级标志均保留，原始对象关系可经 finding 关联推导，未发生关键字段丢失。
- 非 D（无法证明兼容）：既有样本与断言可证明字段结构稳定、语义可重建。
- 保留意见：若确认单要求"独立扁平的降级清单字段"，则 B 类判定附带的信息损失（无全局降级目标清单、stats 计数不可还原对象）可能升级为 C 类——需用户裁定确认单字段的强制形态。

**结论（争议项 B）：有条件通过。** 语义完整、层级调整、无关键丢失；但原定字段未按其名/形态落地，局部信息需跨层级聚合，是否接受以用户裁定为准。

---

## 5. no-match-complete 判定表达式（争议项 C）

### 5.1 上游统计（追踪至源头）

| 统计量 | 计算位置 | 口径 |
|---|---|---|
| `$failedMethods` | L707–714 | 遍历目标三方法 `mSha/mNorm/mPara`，`state='failed'` 计数（含注入失败；注入仅影响 `copyMethodFailures` 统计，仍计入此项） |
| `$evaluatedMethods` | L715–716 | 遍历目标三方法，`state='ok'` 计数 |
| `$degradedBaselines` | L717、L721 | 遍历每个基线，若该基线三方法中任一 `state='failed'` → +1 |
| `$baseline` | L625–668 | `Add-Baseline` 构建：firstClass 去掉 .gitignore/.gitattributes/.editorconfig（L656）+ memory/*.md（L661–668）；每个基线记录三方法状态（L646–649） |
| `not-applicable` 产生 | L555（normHash 规范化后为空）、L583–584（paragraphHashes 集合为空）、L733/746/759/763（比较时目标或基线方法非 ok 非 failed） | 视为"合法非适用状态"，**不计入 failedMethods / degradedBaselines** |

### 5.2 实际判定逻辑表达式（L774–791 完整还原）

```
strong            = (best ≠ null) ∧ (best.type ∈ {sha256-identical, normalized-identical})
anyFailed         = (failedMethods > 0) ∨ (degradedBaselines > 0)
complete          = (evaluatedMethods >= 1)

verdict = confirmed-copy      if strong
        = not-evaluated       else if baseline.Count == 0
        = indeterminate       else if anyFailed ∨ (¬complete)
        = no-match-complete   else
```

故实际 `no-match-complete` 的**充要条件**为：

```
no-match-complete ⟺ (¬strong) ∧ (baseline.Count > 0)
                    ∧ (failedMethods == 0) ∧ (degradedBaselines == 0)
                    ∧ (evaluatedMethods >= 1)
                    ∧ (copyEval.verdict 未被前序分支占据)
```

关键点：`evaluatedMethods >= 1` 表示"目标三方法中至少 1 个 state=ok"，**不等于"所有适用方法均完成"**。

### 5.3 确认单要求表达式

```
no-match-complete ⟺ ∀ m ∈ 适用方法集, ∀ b ∈ 相关基线集:
                        comparison(m,b) ∈ {match, no-match}   // 完成有效比较
                    ∧ 无任何方法失败 / 基线降级 / 比较遗漏
                    ∧ ¬strong
```

### 5.4 逐项对照

| 维度 | 确认单要求 | 实际代码 | 一致 |
|---|---|---|---|
| 存在相关基线 | 必须 | `baseline.Count>0`（L782） | ✓ |
| 所有相关基线参与比较 | 必须 | `foreach ($b in $baseline)`（L719）遍历全部基线，无 break/continue（问题7） | ✓ |
| 覆盖所有适用方法 | 必须 | 每基线内三方法均产生 perMethod 状态（L727–764）；但判完整只要求 `evaluatedMethods>=1` | ✗ |
| 方法失败阻断 | 必须 | `failedMethods>0 → anyFailed → indeterminate`（L775/785） | ✓ |
| 基线失败/解码失败传播 | 必须 | `Add-Baseline` 解码失败→Register + 方法置 failed（L638–643）→`degradedBaselines++`→indeterminate | ✓ |
| `not-applicable` 视为遗漏 | 要求"无遗漏" | not-applicable 不计失败、不阻断，仍可判 no-match-complete | ✗（取决于适用性定义） |
| 强匹配优先 | — | `strong → confirmed-copy` 首分支（L781） | ✓ |

### 5.5 覆盖率关键发现

- 问题6/10 comparisons 覆盖：`comparisons[]` 对每个基线都写入一条、每条含三方法状态（L766），结构上覆盖"目标 × 全部基线 × 3 方法"。**不存在比较循环提前退出**。
- 问题11"未执行被统计为不适用"：`not-applicable` 的产生是数据驱动（文本规范化为空 L555、无≥40字段落 L583、比较时对方非 ok 非 failed L733/746/759/763），属"方法合法执行但无比较单元"。**未发现把 failed 伪装成 not-applicable 的路径**——方法异常一律走 catch → failed（L560–566/L585–590），基线解码失败走 failed（L642–643）。但目标某方法整体 not-applicable 时，其"×全部基线"的比较单元为 not-applicable，不构成有效比较，却不阻止 no-match-complete。
- 问题12"所有适用组合均有明确完成状态"：**部分满足**——每个组合都有状态值，但 `not-applicable` 不是"完成的有效比较"；实际判定只要求"至少一个目标方法 ok + 零失败 + 零基线降级"。

**结论（争议项 C）：不通过（就"所有适用方法对所有相关基线完成有效比较"的严格口径）。**
- 代码证据：L776 `complete = evaluatedMethods>=1`；L715–716 该统计仅数 `state='ok'`；L775/785 仅 `failedMethods`/`degradedBaselines` 阻断；L555/L583/L733/746/759/763 的 not-applicable 不阻断。
- 逻辑推导：当目标存在任一 `not-applicable` 方法（如无长段落→paragraphHashes not-applicable），或某基线方法为 not-applicable 时，该"方法×基线"组合未实际比较，但只要另有 1 个方法 ok 且无 failed/降级，仍输出 no-match-complete——与确认单"所有适用组合完成有效比较"不等价。
- 缓释事实：失败与基线降级均完整传播，循环无提前退出，强匹配优先；风险集中在 `not-applicable` 的语义归类。
- 证据不足：确认单未附"适用方法集"的精确定义；若 not-applicable 按设计即"不适用、不计遗漏"，则实际行为可接受——需用户裁定。

---

## 6. 三项争议最终结论

| 争议项 | 结论 | 一句话依据 |
|---|---|---|
| A：C1 业务文档阈值与 P0 链 | **不通过** | L901 P0 用 `$hasKnowledge`（阈值2）且先于 `$kb=4`；A4/A5 在 `$hrHit=true` 时绕过阈值4 |
| B：JSON 字段结构差异 | **有条件通过** | 属 B 类（命名与层级调整、语义基本完整），原定三字段未落地、局部信息需跨层聚合 |
| C：no-match-complete 覆盖率 | **不通过** | 实际条件为 `零失败∧零基线降级∧≥1方法ok`，not-applicable 组合未有效比较却不阻断，弱于确认单"所有适用组合完成比较" |

---

## 7. 是否需要独立最小修正轮

**需要（在维持确认单字面要求的前提下）。** 触发点为两处"不通过"：
1. 争议项 A：使 P0 分支在业务文档场景下使用阈值4（或将 P0 明确界定为独立路径判据并写入确认单口径）；
2. 争议项 C：收紧 no-match-complete，使所有适用方法×基线组合均完成有效比较后才可判定（或正式定义 not-applicable 不计遗漏并纳入确认单）。

争议项 B 为有条件通过，是否需调整字段形态取决于用户对"原定字段强制形态"的裁定。

本轮**不具有**代码修复授权，未实施任何修改；上述仅为裁定建议。**完成报告后立即停止，等待用户裁定。**
