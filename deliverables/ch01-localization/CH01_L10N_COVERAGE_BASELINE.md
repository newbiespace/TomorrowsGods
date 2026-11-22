# TG-CH01-L10N-24｜第一章中文本地化阶段性覆盖基线报告

> 审计基线：`main` / `e1e1dd56340318886ac5d3e5675c5b4277111eee`，暂存区空，`origin/main...main` = `0 8`（behind 0 / ahead 8）。
> 方法：静态只读核对（Git 只读命令 + 解析 CSV/YAML/测试源码 + 读取既有正式报告）。本轮**未**运行 Unity 编译 / EditMode / PlayMode / 隔离探针 / 扫描器；文中测试数字均为**既有测试记录**的引用，非本轮新执行结果。
> 口径：区分「源表候选」「String Table Key」「运行时接入」「验证证据」四个不同集合，不跨集合累加，不虚构完成率。事实 / 推断 / 待确认分别标注。

---

## 1. Executive Summary

第一章中文本地化已形成「源表 → String Table → 运行时接入 → 自动化验证」的最小闭环，但覆盖范围**有限且分层**：

- **内容层**：源表 231 条候选全部有中文（ZH），EN/JA 两列均为空（翻译未启动）。
- **表层**：String Table 32 Key，结构完整（唯一、配对、无 EN/JA 伪翻译）。
- **运行时层**：对白图仅 9/147 节点接入 locKey；UI_CH1 候选 11/24 接入；6 个 Codex 资产全部接入标题/正文 Key，但仅 1 个建立了剧情解锁接线并完成端到端验证。
- **验证层**：编译 / EditMode 43/43 / PlayMode 37/37 / Codex E2E 均 PASS（既有记录）；**GUI 实际屏幕像素观感 NOT_VERIFIED**。

**核心结论（事实）**：当前没有「已实现、玩家可见、但完全未本地化」的 A 类缺口（UI 审计 A=0）；剩余事项主要落在正典裁决、运行时消费者缺失、功能未实现、全局 Key 规则与人工观感五类依赖上。中文显示覆盖与 EN/JA 翻译覆盖是两件独立的事，本报告只度量前者。

---

## 2. Source Inventory（候选源表）

分母：`LocalizationSource.csv` **231 条数据行**（已复核，非照抄历史 231）。列：`Key, ZH, EN, JA, SourceAsset, Context`。

| 按 Key 前缀（互斥） | 条数 | 说明 |
|---|---:|---|
| `DLG_CH1_*` 对白/选项 | 185 | 含正典改写、RuntimeOnly、SpeakerIdPending 等标记（见下，标记与前缀重叠） |
| `UI_CH1_*` | 24 | 第一章专属 UI 候选 |
| `UI_CODEX_*` | 2 | 阿萤手册标题/正文（L311），属 Codex 命名空间 |
| `NPC_*` | 15 | NPC 显示名与三层字段候选 |
| `DIM_*` | 5 | 五维显示名 |
| **合计** | **231** | |

| 语言列填充 | 条数 |
|---|---:|
| ZH 已填 | 231 / 231 |
| EN 已填 | 0 / 231 |
| JA 已填 | 0 / 231 |

**状态标记口径（与前缀分类重叠，不重复累计）**：

- `SpeakerIdPending`：**186** 条（DLG 185 + `NPC_XINFANG_DISPLAYNAME` 1）——来源 `CONTENT_CONFLICTS.md` §5，`ResolveNodeMood()` 按中文字符串分支，无正式 Speaker ID 枚举。
- `RuntimeOnly` 与 `PendingCanonConfirmation`：**86** 条，两标记**完全重叠**（同一批，不是 86+86）——来源 §3，运行时独有剧情文本（含 33 条便利店支线 + 53 条场景叙述/改写），定稿剧本无对应内容。
- 已规范化正典对白：**9** 条（§1，ZH 由定稿剧本逐字抽取，`CanonSource=Chapter1ScriptV1`）;属 185 条 DLG 的子集。
- NPC 正典字段：**4** 条小满三层字段（§2，已按剧本裁决；`RuntimeNpcMismatch=PendingSync` 为 L10N-04 时点登记，CSV 已于 L10N-05 同步——属**历史登记 vs 当前事实**的差异，见 §7）；老周 4 条保留 `PendingScriptConfirmation`。
- 上述标记可叠加（如一条 DLG 可同时为 `SpeakerIdPending` + `RuntimeOnly` + `PendingCanonConfirmation`），因此**不得**把各类条数相加当作「已处理条目数」。

---

## 3. String Table Inventory

分母：Game String Table Collection / zh-CN，**32 Key**。

- Shared Data 32 条、zh-CN 32 条，`m_Id` 唯一（32/32）、`Key` 唯一（32/32）、两表严格一一配对、无孤立 ID、无重复 Key、无 EN/JA 数据、无第二套 Collection。（事实，本轮静态解析）

| 按实际用途（互斥） | Key 数 |
|---|---:|
| 对话文本 `DLG_*` | 9 |
| UI 文本 `UI_CH1_*` | 11 |
| Codex 标题 `*_TITLE` | 6 |
| Codex 正文 `*_BODY` | 6 |
| 其他 | 0 |
| **合计** | **32** |

**口径说明（避免重复计数）**：

- 32 个 Key 中，**22 条**在源表 231 条内（9 对白 + 11 UI_CH1 + 2 UI_CODEX_SWINE_SENSE）；**10 条**不在源表内——即 5 个原有 Codex 资产的标题/正文（`LIN_SURFACE/LIN_TRUE/LIN_REGRET/NOTE_LIFE_1/NOTE_ANIMAL_1`），系 L10N-18 按经批准的 Codex 命名规则新增。两个集合**不完全包含**，不可互相推导。
- 「UI 候选计数」与「String Table Key 计数」不一致是**预期现象**：源表 `UI_CH1_*` 有 24 条候选但表中仅 11 条 Key（= 已接入 11 条）；另有 10 个 Codex Key 虽以 `UI_CODEX_` 开头，按**用途**归入 Codex 标题/正文，不计入 UI 接入数。
- 既有 20 Key（9 对白 + 11 UI_CH1 中的历史部分 + 前缀）在 L10N-14/18/20/21 阶段均保留未回归。

---

## 4. Runtime Coverage（运行时接入分层）

「存在 Key」≠「已被运行时引用」≠「有自动化测试」≠「有剧情流程集成」≠「有人工观感」。按此五级分层：

| 层级 | 覆盖情况 | 证据 |
|---|---|---|
| 仅存在于 String Table | 32 Key 全部 | 本轮静态解析 |
| 已被运行时代码/资产引用 | 对白 9 Key（DialogueGraph locKey）；UI 11 Key（L.Get 调用点 + ch1.asset locKey）；Codex 12 Key（6 资产 titleLocKey/bodyLocKey） | §5/§6/§7 + 既有报告 |
| 已有正式自动化测试 | 对白 9、UI 11、Codex 12 均有 EditMode 断言覆盖 | UiLocalizationBatch2EditModeTests.cs 等 |
| 已有真实剧情流程集成测试 | 仅阿萤手册 1 项（f13 → codex_note_animal_2 端到端） | AYING_CODEX_E2E_REPORT.md |
| 已有 GUI 人工观感验证 | **无**（GUI_VISUAL_NOT_VERIFIED） | AYING_CODEX_E2E_REPORT.md §10 |

（事实 + 推断：引用关系为静态解析事实；「已引用」到「玩家可见」的推断受限于无 GUI 观感证据。）

---

## 5. Dialogue Coverage（对白）

分母：`DialogueGraph_ch1.asset` **147 个节点**（本轮静态解析）。

- 带非空 `locKey` 的节点：**9**（唯一 Key 也为 9）——a02/a17/a19/a32/a35/b04/c05/f13/f21。（事实）
- 9 个 locKey **全部命中** String Table，无指向不存在 Key 的失效引用（9/9）。（事实）
- 历史基线 9 条与当前实际一致。
- 其余 **138** 节点使用原始中文文本（无 locKey）。其中带 `RuntimeOnly;PendingCanonConfirmation` 的条目（源表 86 条的一部分）应**保持待裁决**，不得直接认定为缺陷；本轮未修改任何对白或映射。
- 实际运行时路径：9 个节点均位于第一章剧情图中，可经 `StartDialogueAt`/`Advance`/`Choose` 到达；f13 另有端到端集成测试（§4）。
- 测试覆盖：9 个 locKey 有既有 EditMode/PlayMode 断言；f13 有专门 E2E（Ay ingCodexE2EPlayModeTests.cs）。

---

## 6. UI Coverage（界面）

复用已提交的 `UI_REMAINING_AUDIT.md`，只复核关键证据是否仍一致（本轮**未**重做 13 条调用点搜索）。

- 第一章 `UI_CH1_*` 候选 **24** 条；已接入 **11** 条（L10N-14 新增 9 条 + 既有 `UI_CH1_HINT_INTERACT`、`UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`）；剩余 **13** 条全部明确归属。
- 分类计数（分母 13）：**A 0 · B 5 · C 3 · D 1 · E 4**。
- 与当前工程一致性复核（事实）：String Table 中 `UI_CH1_*` 恰为 11 条；图鉴解锁 Toast 前缀仍走 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`；`DialogueGraph` 9 locKey、`ch1.asset` 7 locKey 未变——与审计报告结论一致，未发现新增变化。
- 类别边界：B 类为「无玩家可见调用点/需新建 UI」；C 类属全局 UI（图鉴/好感/手账 Toast，需全局 Key 规则）；D 类为 Demo 未实装（章节评价）；E 类为内容/映射待裁决（线索、异常、碎片入口、日记映射）。不跨类别重复累计。

---

## 7. NPC / Codex Coverage

### NPC（事实）
- `npc.csv` 中小满四项正典字段（表层愿望/真实梦想/遗憾/秘密）已于 L10N-05 同步定稿剧本；本轮静态比对与剧本 §0.2 逐字一致。
- 工程内**无 NpcRecord 运行时资产、无真实消费者**；`DialogueNode.speaker` 为中文字符串逻辑耦合（`ResolveNodeMood`），未改 Speaker ID。
- 15 条 `NPC_*` 候选无玩家可见显示路径；`CONTENT_CONFLICTS.md` 中「RuntimeNpcMismatch=PendingSync」为 L10N-04 历史登记，当前 CSV 已同步但**不等于玩家界面已本地化**（无运行时资产）。不得创建 NPC 资产。

### Codex（事实）
分母：**6 个**正式 CodexEntry 资产。

| 资产 | id | title/body locKey | 剧情解锁接线 | E2E 验证 |
|---|---|---|---|---|
| Codex_Ledger_LinSurface | codex_lin_surface | 齐备、有效 | 无 | 无 |
| Codex_Ledger_LinTrue | codex_lin_true | 齐备、有效 | 无 | 无 |
| Codex_Ledger_LinRegret | codex_lin_regret | 齐备、有效 | 无 | 无 |
| Codex_Note_Life_1 | codex_note_life_1 | 齐备、有效 | 无 | 无 |
| Codex_Note_Animal_1 | codex_note_animal_1 | 齐备、有效 | 无 | 无 |
| Codex_Note_Animal_2（阿萤手册） | codex_note_animal_2 | 齐备、有效 | **有**（f13.collectCodexId，全图唯一） | **有**（真实剧情 E2E） |

- 5 个原有种子 + 1 个阿萤手册；6/6 已接入标题/正文 Key 且全部命中 String Table。
- 全图 `collectCodexId` 非空节点**仅 f13** 一处——不得将 6 个资产描述为均已完成剧情解锁接线。
- 阿萤手册：Toast 文本「解锁新图鉴：手账·动物｜家猪的感官」、CodexUI DOM 显示、SaveSystem 恢复、幂等性均有组件级自动化证据；**GUI 实际屏幕观感继续标记 GUI_VISUAL_NOT_VERIFIED**，不因自动化通过而取消。

---

## 8. Verification Evidence（既有记录，非本轮执行）

| 证据 | 结果 | 来源 |
|---|---|---|
| Unity 编译 | PASS，error CS 0 | L10N-22 CLI（既有） |
| EditMode | 43/43 PASS | `l10n22_edit.xml`（本轮只读解析确认 `result=Passed, total=43, failed=0`） |
| PlayMode | 37/37 PASS | `l10n22_play.xml`（本轮只读解析确认 `result=Passed, total=37, failed=0`） |
| Codex E2E 正式运行链 | PASS | AYING_CODEX_E2E_REPORT.md（既有） |
| Console Error | 0 | L10N-22 三日志（既有） |
| GUI 实际屏幕像素观感 | **NOT_VERIFIED** | batchmode 无渲染窗口 |

限制：DOM/Label 断言通过 ≠ 屏幕像素观感通过；上述测试均为既有记录，本轮未重跑。

---

## 9. Blockers and Dependencies（阻塞项统一分类）

> 同一条目可同时属于多类；**禁止**将各类相加得出「剩余条目数」。

| 类别 | 涉及内容 | 证据来源 | 影响范围 | 阻塞中文运行时？ | 前置依赖 |
|---|---|---|---|---|---|
| CANON_PENDING | 86 条 RuntimeOnly 文本；12 条 NARR→UI 标签式旁白迁移；老周 4 项字段；近似日记/碎片提示映射 | CONTENT_CONFLICTS §3/§4/§2.5；UI 审计 E 类 | 对白/UI 归类与正典确认 | 否（原中文照常显示） | 正典文本/映射裁决 |
| RUNTIME_ONLY | 86 条（与上完全重叠） | CONTENT_CONFLICTS §3 | 仅运行时存在、未入定稿剧本 | 否 | 同上裁决 |
| NO_RUNTIME_ASSET | 15 条 NPC 候选；displayName/timeJumpTitle 等无消费者字段 | UI 审计 B 类；§7 NPC | 无显示路径 | 否 | 真实运行时资产 + 消费者 |
| NO_CALLSITE | UI B 类 5 条（教学/线索/异常等） | UI_REMAINING_AUDIT | 当前无玩家可见调用点 | 否 | 新建 UI 功能 |
| FEATURE_NOT_IMPLEMENTED | 章节评价（D 类）；好感解锁 Toast；教学 UI | UI 审计 D/C 类；CONTENT_CONFLICTS §7 | 玩法/UI 未实现 | 否 | 功能实装 |
| GLOBAL_KEY_POLICY_PENDING | C 类 3 条（图鉴/好感/手账 Toast） | UI 审计 §2；规范 §5.3 | 全局 UI 命名归属 | 否 | 全局 Key 规则裁决 |
| SPEAKER_ID_PENDING | 186 条 | CONTENT_CONFLICTS §5 | 说话人逻辑标识 | 否（中文显示不依赖） | Speaker ID 映射方案 |
| GUI_VISUAL_NOT_VERIFIED | Toast 动画、手账排版像素观感 | E2E 报告 §10 | 人工观感验收 | 否（自动化已过） | 有显示器的 Editor 人工 Play |
| TRANSLATION_NOT_STARTED | EN/JA 全部 231 条 | 源表语言列 0 填充 | 非中文语种 | 否（本轮只做中文） | 文本稳定 + Speaker ID 处理 |

---

## 10. Recommended Next Gate（下一阶段优先级）

判断原则：优先修真实可见缺口 → 其次可裁决的正典映射 → 不为无消费者的内容预建 Key → 不把 NPC/新 UI 功能当作本地化附带工作 → EN/JA 以文本稳定与 Speaker ID 为前置 → GUI 观感独立验收、不重复已通过的自动化。

**候选任务（最多 3 个，按推荐顺序）**：

1. **【推荐】GUI 人工观感独立验收**（前置：有显示器的 Unity Editor；不做新功能、不重跑自动化测试）——从 f10 推进到 f13，观察解锁 Toast 与科普手账页的实际屏幕呈现，闭合当前唯一 `GUI_VISUAL_NOT_VERIFIED`。理由：唯一可执行且不依赖正典裁决/新资产、能立即闭合验证闭环的工作；不重复已通过的 43/43、37/37 自动化。
2. **全局 UI Key 命名规则裁决 + 12 条 NARR 标签式旁白归属裁决**（前置：规范 §5.3 全局规则确认 + 正典裁决）——解除 C 类 3 条与 E 类部分阻塞；裁决后再决定是否新增 Key，不为凑覆盖率预建。
3. **Speaker ID 映射方案**（前置：与 `ResolveNodeMood` 兼容方案评估）——处理 186 条 `SpeakerIdPending`，是 EN/JA 翻译启动的必要前置。

**明确推荐：任务 1**。本轮不执行任何候选任务，停止于本报告。

---

## 附：受保护文件与 Git 状态

- 扫描器 `tools/guard-public-memory-readonly.ps1` SHA256：`286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`（未变、未提交、未暂存）
- 设计文档 `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` SHA256：`3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1`（未变、未提交、未暂存）
- HEAD `e1e1dd56340318886ac5d3e5675c5b4277111eee`；暂存区空；工作区仅两份受保护修改 + 本报告（新增未跟踪）；`origin/main...main` = `0 8`；本轮未执行任何 git add/commit/push/pull/fetch/reset/clean/stash，未执行远程操作。

**最终状态：CH01_L10N_COVERAGE_BASELINE_READY**
