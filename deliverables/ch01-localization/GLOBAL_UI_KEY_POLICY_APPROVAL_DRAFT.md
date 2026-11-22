# TG-CH01-L10N-28｜全局 UI Key 规范草案与七项内容审批清单

> **本文件为待审批草案，不构成正式规范、正典裁决或工程实施授权。**

> 本轮仅将 L10N-27 已确认的七条候选证据转化为供内容负责人、系统设计负责人与本地化负责人审阅的决策草案。所有规则条文、命名示例、职责划分与决策建议均为【PROPOSED / 待批准】，未写入任何规范、源表、String Table 或运行时代码。全部决策状态初始为 `PENDING`，未预填批准结果，未生成审批日期或签名。
>
> 标记口径：【事实】= 现有权威资料可直接核对；【PROPOSED·待批准】= 供审批的建议，未生效；【待确认】= 需由相应职责角色裁决，本轮不自行决定。

---

## 1. Purpose and Non-Authority Notice

【事实】本文唯一新增文件为 `deliverables/ch01-localization/GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md`；未修改任何既有文件，未新增本地化 Key，未执行 Unity 编译 / EditMode / PlayMode / GUI / 扫描器，未执行任何 Git 写操作或远程访问。

【事实】仓库：`D:\GitHub\Tomorrow-s-Gods`；分支 `main`；HEAD `c54836ef3e37d136678c9ef5de0f9e8bb0553718`；暂存区空；本地 `origin/main...main = 0 2`（ahead 2 / behind 0）。该值仅为本地跟踪引用快照，不代表已独立验证 GitHub 服务器状态（`REMOTE_SERVER_STATE_NOT_VERIFIED`）。

【事实】工作区仅有两份既有受保护文件修改，哈希未变：
- `tools/guard-public-memory-readonly.ps1` = `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`
- `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` = `3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1`

本文件的用途：**供三类职责角色审阅并作出决策**。任何条目在对应审批字段被正式填写之前，均保持 `PENDING`，不得据此实施。

---

## 2. Current Rule and Gaps

【事实】现行规范 `docs/80-体验设计/02-音频与本地化规范.md`：
- §5.3 规定 UI 字符串 Key 格式为 `UI_{模块}_{名称}`，示例 `UI_DIALOGUE_CONFIRM`、`UI_CODEX_TITLE`。
- §5.4 规定源表列为 `Key, ZH, EN, JA, SourceAsset, Context`，Extractor 按 §5.3 生成确定性 Key（同内容同 Key），`Context` 自动填节点 id / NPC id / 字段名。
- §5.4 冻结规则：Key 列随版本发布即冻结，增改走「追加新 Key」，禁止修改已发布 Key。
- §5.6 规定 CSV 为 UTF-8 BOM，`Key` 列唯一且稳定。
- §5.7 规定本地化 Key 存于 ScriptableObject、不进 `SaveData`。

【事实】现有规范尚未定义以下边界（即本草案要补齐的 Gap）：
1. 全局 / 系统级 UI 与章节专属 UI 的命名空间判定原则。
2. Toast 的子语义分类（Codex 解锁 / 关系解锁 / 物品或线索获得 / 任务状态 / 普通通知）。
3. 动态值（NPC 名、图鉴标题、分类、数量、关系状态）的参数化协议与多语言语序适配。
4. 「文案含 NPC 名即章节 Key」与「共享同一 UI 组件即复用同一文案 Key」两种误判的排除规则。
5. 已有稳定 Key 的迁移批准路径。

【事实】以下为已提交 L10N-27 报告的既有结论（非本轮新证据）：七条候选均不在 String Table；两条 Codex Toast 候选有通用机制但文本不等价；关系解锁 Toast 无消费者；四条 UI/NARR 候选无逐字唯一映射。本轮沿用，不重复调用点搜索。

---

## 3. Proposed Global UI Key Policy

> 以下全部为【PROPOSED·待批准】条文，供审批后以最小补充写入 §5.3；**本轮不写入规范、不写入 String Table**。

### 3.1 系统级与章节级 Key 归属判定（PROPOSED）

1. **系统优先**：跨章节复用的 UI 行为优先采用系统级命名空间，如 `UI_CODEX_*`、`UI_RELATION_*`、`UI_ITEM_*`、`UI_QUEST_*`、`UI_SYSTEM_*`。
2. **章节例外**：只有内容与使用范围均明确且仅属于第一章的文本，才采用 `UI_CH1_*`。判定依据是**内容归属与使用范围**，不是当前出现在第一章的某一帧画面。
3. **NPC 名不构成章节理由**：候选文案中包含 NPC 名称（如「周有山·点头」）不自动视为章节专属；应归入对应系统语义 Key，动态名称由参数提供。
4. **组件共享不强制文案复用**：不同内容共用同一 UI 组件（如同一个 ToastUI）时，不因此强制复用同一个文案 Key；反之，同义文案不因出现在不同组件而重复建 Key。
5. **稳定性优先于布局**：Key 命名须保证长期稳定，不得依赖当前 UI 布局位置、显示顺序或临时文案措辞；命名以语义为准。
6. **既有 Key 不擅自变更**：已冻结的 Key 不修改，除非经过单独迁移批准（见 §5）。

### 3.2 系统 Toast 语义分类（PROPOSED）

| 分类 | 语义范围 | 示例 Key（**PROPOSED，未写入**） |
|---|---|---|
| Codex 解锁 | 图鉴 / 手账条目解锁反馈 | `UI_CODEX_UNLOCK_TOAST` |
| 关系解锁 | 好感 / 关系状态提升反馈 | `UI_RELATION_UNLOCK_TOAST` |
| 物品或线索获得 | 道具、线索、碎片入口获得反馈 | `UI_ITEM_GAIN_TOAST` |
| 任务状态提示 | 目标变更、阶段完成反馈 | `UI_QUEST_STATUS_TOAST` |
| 普通系统通知 | 不属于上述四类的通用提示 | `UI_SYSTEM_NOTICE_TOAST` |

> 上表仅为命名示例，**不代表这些系统或 Key 已经实现或存在**；不得据此创建功能或写入 String Table。任何 Key 的落地必须具备真实调用点，且在规则获批后按 §5.4 追加流程执行。

---

## 4. Dynamic Parameters and Translation Compatibility

【PROPOSED·待批准】动态值（NPC 显示名、Codex 标题、分类名称、数量、关系状态）应由调用方作为**独立参数**提供，不得为每个不同 NPC / 分类 / 数量复制整句 Key。例如关系解锁应为一个带「NPC 名 + 关系状态」参数的 Key，而不是每个 NPC 一条 Key。

【PROPOSED·待批准】多语言兼容性约束：
1. 参数格式与语序需为未来 EN / JA 预留适配空间；同一语义在不同语言中的参数顺序可能不同，模板应允许语序调整，不得把中文语序写死。
2. 动态字符串拼接**只在现有接口明确支持的范围内保留**（当前为 `L.Get(key, fallback)` + 字符串拼接的调用形态）；不得以草案名义改变 `L.Get` 签名。
3. 未来迁移到格式化模板（如带 `{0}` / `{1}` 占位符）须进行**独立兼容性验证**，覆盖 zh-CN 现有行为与旧存档可读性，不在本草案范围内实施。
4. 不得把逻辑 NPC ID 直接作为显示名称输出；显示名必须取自本地化字段 / 参数。
5. 数量与分类等参数不得通过拼接固定词生成多条 Key。

【事实】本轮未修改 `L.Get` 签名，未新增 Key，未新增任何调用点。

---

## 5. Existing Key Compatibility

【事实 / 强制冻结】以下既有资产在草案阶段与批准后均保持不变，除非有单独迁移批准：
- `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`：保持原 Key、原值、原调用方式，不重命名、不改值、不并入全局 Key。
- Game String Table（`Game Shared Data.asset` / `Game_zh-CN.asset`）现有 Key 与 `m_Id` 保持不变。
- 现有 Codex 解锁 Toast 行为不因本草案发生任何变化。

【PROPOSED·待批准】若将来决定迁移到全局格式化模板，必须先单独批准：迁移方案、Key 对应关系、回归测试范围（含 zh-CN 行为一致性与旧存档兼容），方可执行；本草案不授权该迁移。

---

## 6. Seven-Item Approval Matrix

> 「建议决策」为【PROPOSED·待批准】建议，非批准结果；每条的正式 Decision 字段见 §8，初始全部 `PENDING`。

### 6.1 两条 Codex Toast 候选

**条目 1：`UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`**
- 当前中文（【事实】源表）：`图鉴·小满：表面愿望 已解锁`
- 证据来源：`LocalizationSource.csv`（`SourceAsset=docs/50-剧本/01-第1章完整剧本-小猪的新房.md`，`Context=CH1;line=104;type=图鉴解锁 Toast`）；L10N-27 §3.2 / §6。
- 现有系统覆盖情况：【事实】通用 Codex 解锁 Toast 机制存在（`CodexUI.OnCodexUnlocked` → `BuildCodexUnlockToast`），但**没有小满表面愿望对应的 CodexEntry 资产**，该固定整句无调用点；候选整句与「通用前缀 + 动态标题」**不逐字等价**。
- 当前状态：`COVERED_BY_GENERIC_UI + GLOBAL_KEY_POLICY_PENDING + READY_FOR_APPROVAL`。
- 建议决策（PROPOSED）：批准归档为未实现的章节设计候选，不新增重复 Key。归档**不等于删除历史候选**，也**不等于认定原文案已被完整实现**。
- 审批职责角色：内容负责人（确认该文案不再是第一章 Demo 必须逐字呈现的验收要求）、系统设计负责人（确认通用解锁反馈满足功能需求）、本地化负责人（确认不形成重复翻译义务）。
- 审批所需证据：无真实消费者证据；通用机制覆盖证据；文本不等价说明；小满图鉴资产缺失说明。
- 批准后最小实施：原则上仅更新获批准的候选状态 / 治理记录；不改源表行、不改 String Table、不改图鉴 UI。
- 拒绝或延期保留方式：保留 `KEEP_AS_DESIGN_CANDIDATE`，维持 `PENDING` / `DEFERRED`，不新增 Key。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：仅当归档确认后免除该整句的翻译义务；归档前不得据此删改翻译。

**条目 2：`UI_CH1_TOAST_CODEX_GAIN`**
- 当前中文（【事实】源表）：`科普手账 +1 · 动物`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=313;type=手账获取 Toast`）；L10N-27 §3.2 / §6。
- 现有系统覆盖情况：【事实】动物类科普获取实际走通用 Codex 解锁 Toast（f13 显示「解锁新图鉴：手账·动物｜家猪的感官」）；该「+1 · 类别」固定文案无调用点，机制层覆盖但文本层不等价。
- 当前状态：`COVERED_BY_GENERIC_UI + GLOBAL_KEY_POLICY_PENDING + READY_FOR_APPROVAL`。
- 建议决策（PROPOSED）：批准归档为未实现的章节设计候选，不新增重复 Key。归档不等于删除历史候选，也不等于认定原文案已被完整实现。
- 审批职责角色：内容负责人、系统设计负责人、本地化负责人（职责同条目 1）。
- 审批所需证据：f13 实际显示文案；无该固定文案调用点；计数式文案与解锁式文案的语义差异。
- 批准后最小实施：同条目 1。
- 拒绝或延期保留方式：同条目 1。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：同条目 1。

### 6.2 关系解锁 Toast

**条目 3：`UI_CH1_TOAST_RELATION_UNLOCK`**
- 当前中文（【事实】源表）：`解锁：周有山·"点头" 好感`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=127;type=好感解锁 Toast`）；L10N-27 §3.2 / §6。
- 现有系统覆盖情况：【事实】无运行时 Toast、无关系解锁显示消费者；8 处现有 Toast 调用点中无好感解锁。
- 当前状态：`NO_CALLSITE + FEATURE_NOT_IMPLEMENTED + GLOBAL_KEY_POLICY_PENDING + KEEP_AS_DESIGN_CANDIDATE`。
- 建议决策（PROPOSED）：保留为未来功能候选。在真实关系系统 UI 消费者出现之前：**不新增 Key、不修改 ToastUI、不创建新的关系提示组件**。
- 审批职责角色：系统设计负责人（确认是否实施关系解锁反馈）、内容负责人（批准实际显示文本）、本地化负责人（确认全局 Key 命名与参数格式）。
- 审批所需证据：是否实装的产品裁决；若实装，目标调用点与显示文本；NPC 名与关系状态的参数化方案。
- 批准后最小实施：仅在功能裁决为「实装」且具备真实调用点时，按获批全局规则追加 Key 并接入；本草案不实施。
- 拒绝或延期保留方式：维持 `FEATURE_NOT_IMPLEMENTED` + `KEEP_AS_DESIGN_CANDIDATE`，状态 `DEFERRED` / `PENDING`。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：若未来实装，需为全局 Key + 参数模板建立翻译，不得按 NPC 复制整句。

### 6.3 四条 UI/NARR 争议候选

> 四条共同要求（PROPOSED）：分别确认——是否确实需要独立 UI 表现层；候选是否为正式中文；应在哪个剧情节点或数据字段展示；是否与既有 NARR 文本为不同表达；是否存在多版本来源；批准后是否需要实现新的 UI 调用点。**不得因语义接近而强行映射到现有 NARR Key。** 四条均保留 `CANON_PENDING`；初始 Decision 全部 `PENDING`。

**条目 4：`UI_CH1_HINT_CLUE`**
- 当前中文（【事实】源表）：`获得线索：木板来自一个成年男人；钉得很密，是不想散开`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=103;type=线索提示`）；L10N-27 §4.1 / §6。
- 现有系统覆盖情况：【事实】a16 / s2_09 为 `speaker=旁白`、`locKey` 空，经 NARR 文本承载；无独立 UI 调用点。候选与运行时文本**不逐字一致**（候选「获得线索：…；是不想散开」vs 节点「线索：…——他不想它散。」）。
- 当前状态：`CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE`。
- 建议决策（PROPOSED）：保持 `CANON_PENDING`，需内容负责人裁决唯一来源与逐字文本，并决定是否真的需要独立 UI 表现层。
- 审批职责角色：内容负责人（正典文本与表现层）、系统设计负责人（是否需要新 UI 调用点）、本地化负责人（若批准后的 Key 命名）。
- 审批所需证据：剧本第 103 行原文；a16 / s2_09 两版本文本差异；是否需要独立 UI 的设计结论。
- 批准后最小实施：仅在确认需要独立 UI 且存在真实消费者时，追加 Key 与调用点；否则仅记录裁决。
- 拒绝或延期保留方式：维持 `CANON_PENDING` + `KEEP_AS_DESIGN_CANDIDATE`。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：裁决前不进入翻译；若批准为新 UI Key，则按全局规则命名与翻译。

**条目 5：`UI_CH1_HINT_ANOMALY`**
- 当前中文（【事实】源表）：`异常提示：纸板屋上有一层极淡的、不属于这个世界的东西——像水汽在冷玻璃上凝结`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=110;type=心象异常提示`）；L10N-27 §4.1 / §6。
- 现有系统覆盖情况：【事实】既有审计线索 a22 / s2_15 是教学句，与本候选**非同一句**；更接近 s2_13（无「异常提示：」前缀）与 a20 缩写句，但均非逐字一致；无独立 UI 调用点。
- 当前状态：`CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE`。
- 建议决策（PROPOSED）：保持 `CANON_PENDING`；先纠正 / 确认映射（s2_13 vs a20 vs a22 / s2_15），再裁决正典与表现层。
- 审批职责角色：内容负责人、系统设计负责人、本地化负责人（同条目 4）。
- 审批所需证据：剧本第 110 行原文；a22 / s2_15 / s2_13 / a20 的文本对照；映射澄清结论。
- 批准后最小实施：同条目 4。
- 拒绝或延期保留方式：同条目 4。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：裁决前不进入翻译。

**条目 6：`UI_CH1_HINT_FRAGMENT_ENTRY`**
- 当前中文（【事实】源表）：`碎片入口发现：储蓄罐（投影边缘的圆形轮廓）`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=160;type=碎片入口提示`）；L10N-27 §4.1 / §6。
- 现有系统覆盖情况：【事实】b15 为 `speaker=旁白`、`text=碎片入口：储蓄罐的圆形轮廓，浮在投影边缘。`、`locKey` 空；`LockedFragmentHint.cs` 的锁定态为另一文案「这里有什么东西在发光……」，与本候选不同；候选与两处文本均非逐字一致，无独立 UI 调用点。
- 当前状态：`CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE`。
- 建议决策（PROPOSED）：保持 `CANON_PENDING`；裁决发现态文案与锁定态边界。
- 审批职责角色：内容负责人、系统设计负责人、本地化负责人（同条目 4）。
- 审批所需证据：剧本第 160 行原文；b15 NARR 文本；锁定态提示文案；发现态 / 锁定态边界设计结论。
- 批准后最小实施：同条目 4。
- 拒绝或延期保留方式：同条目 4。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：裁决前不进入翻译。

**条目 7：`UI_CH1_DIARY_LAOZHOU`**
- 当前中文（【事实】源表）：`日记：老周说，有些人要先学会等。`
- 证据来源：`LocalizationSource.csv`（`Context=CH1;line=127;type=日记新增`）；L10N-27 §4.1 / §6。
- 现有系统覆盖情况：【事实】老周日记以 `diaryNote` 数据字段承载，经 `AppendDiary` 写入 `SaveData.diary`，`CodexUI` 直接显示；**无独立 UI Key / 调用点**。存在多版本：`dialogue_ch1.csv` a06 选项（``（老周说，有些人要先学会等。）``）、a35 节点（`老周说，有些人，要先学会等。`）、a36 节点（`今天，你记下：有些人，要先学…`），另有 s1 备用图 `s1_07` / `s1_35` / `s1_36` 近似版本；标点与前缀不一致，无唯一映射。
- 当前状态：`CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE`。
- 建议决策（PROPOSED）：保持 `CANON_PENDING`；要求**内容负责人明确批准具体 diaryNote 版本**，本轮不自行选择。
- 审批职责角色：内容负责人（日记多版本裁决）、系统设计负责人（是否需要新 UI 调用点——日记 UI 已存在）、本地化负责人（若改文案的 Key 影响评估）。
- 审批所需证据：上述 a06 / a35 / a36 / s1 各版本原文与标点差异；哪个版本为日记正典的裁决。
- 批准后最小实施：如需收敛，仅改数据字段与对应测试；建议不新增 UI Key；确认 `SaveData.diary` schema 不变、旧存档可读。
- 拒绝或延期保留方式：维持 `CANON_PENDING` + `KEEP_AS_DESIGN_CANDIDATE`，不改 CSV / 剧情图 / 存档数据。
- 影响当前中文运行时：否。
- 影响未来 EN/JA 翻译：裁决前不进入翻译；若改文案，按冻结规则处理。

---

## 7. Decision Owner Roles

> 以下为【PROPOSED·待批准】职责划分建议，**不代表已批准的组织权限**。若项目现有正式治理文件已定义审批权限，以现有正式规则为准；有冲突时报告冲突并保留待确认。本轮未发现可覆盖本文的正式审批权限治理文件，故全部保持待确认。未填写任何具体人员姓名。

| 角色 | 建议职责范围 | 对应条目 |
|---|---|---|
| 内容负责人 | 正典文案；剧情事件归属；UI / NARR 表现层内容；日记多版本裁决 | 1–7（文案与正典相关部分），尤其 4–7 |
| 系统设计负责人 | 功能是否实施；UI 调用点是否存在或计划实现；全局系统提示语义；运行时接入范围 | 1–3，及 4–7 的调用点判定 |
| 本地化负责人 | Key 命名与稳定性；动态参数规范；多语言模板可翻译性；复用与去重规则 | 全部条目，尤其规则补充与参数化 |

【待确认】三类角色与现有治理文件的关系、实际授权人、批准生效流程，均需由项目负责人确认；本文不代为指定。

---

## 8. Decision Record Template

> 以下七条记录为可填写模板。**初始状态全部为 `PENDING`**，未预填 `APPROVED`，未生成决策日期或审批人签名。字段留空表示待相应职责角色填写。

**条目 1 — `UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §3.2 / §6；源表 line=104
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 2 — `UI_CH1_TOAST_CODEX_GAIN`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §3.2 / §6；源表 line=313
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 3 — `UI_CH1_TOAST_RELATION_UNLOCK`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §3.2 / §6；源表 line=127
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 4 — `UI_CH1_HINT_CLUE`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §4.1 / §6；源表 line=103
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 5 — `UI_CH1_HINT_ANOMALY`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §4.1 / §6；源表 line=110
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 6 — `UI_CH1_HINT_FRAGMENT_ENTRY`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §4.1 / §6；源表 line=160
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

**条目 7 — `UI_CH1_DIARY_LAOZHOU`**
- Decision: `PENDING`
- DecisionOwnerRole: （待填写）
- DecisionDate: （待填写）
- EvidenceReference: L10N-27 §4.1 / §6；源表 line=127
- ApprovedText: （待填写）
- ApprovedDisplayLayer: （待填写）
- ApprovedRuntimeCallsite: （待填写）
- ImplementationScope: （待填写）
- VerificationRequired: （待填写）

---

## 9. Post-Approval Implementation Batches

> 以下最多三个批次均为【PROPOSED·待批准】，**全部以对应审批完成为前置条件，本轮不自动执行任何批次**。

### Batch A：规范补充
- 前置条件：全局 UI Key 规则（§3 / §4）得到正式批准。
- 实施范围：仅对 `docs/80-体验设计/02-音频与本地化规范.md` 做最小条文补充（系统 / 章节判定、Toast 分类、动态参数、既有 Key 兼容）。
- 禁止：不得借此重命名已有 Key；不得修改 String Table 或运行时代码。
- 验收：文档审阅通过；String Table 仍为 32 Key、七候选仍缺席；运行时行为无变化。

### Batch B：Codex Toast 候选归档
- 前置条件：条目 1、2 的内容 / 系统设计 / 本地化职责批准完成。
- 实施范围：原则上只更新获批准的候选状态或治理记录。
- 禁止：不能直接删除源表行；不得修改当前图鉴解锁 UI；不得新增 Key；不得把归档写成「原文案已实现」。
- 验收：确认通用 Toast 行为不变；确认未形成重复 Key / 重复翻译义务。

### Batch C：争议 UI/NARR 后续实施
- 前置条件：条目 4–7（及条目 3 若实装）逐项确认中文、表现层与运行时调用点，且审批字段填写完整。
- 实施范围：仅对已批准且存在真实消费者的条目，执行必要的源表 / String Table / UI 接入修改。
- 禁止：无运行时调用点时不提前新增 Key；不把近似 NARR 文本强行映射为 UI Key；不得修改第一章定稿剧本。
- 验收：编译 + EditMode + PlayMode 回归；确认原 NARR 文本与剧情推进未变；确认 9 个对白 locKey 与 11 个 UI Key 无回归；确认 `SaveData.diary` schema 不变、旧存档可读。

---

## 10. Explicit Non-Changes and Open Questions

【事实】本轮明确未执行：
- 未修改任何既有文件，含正式本地化规范、第一章定稿剧本、`LocalizationSource.csv`、`CONTENT_CONFLICTS.md`、任何已有报告。
- 未修改 Unity 资源 / 代码 / 测试、Game String Table、任何 Codex 或 NPC 资产。
- 未修改 `AGENTS.md` / `BACKLOG` / `CHANGELOG` / 公共记忆；未读取、创建或更新 AI 私有记忆，未调用宿主私有记忆写入能力。
- 未新增任何本地化 Key，未新增调用点，未启动新的 UI 功能。
- 未执行 Unity 编译 / EditMode / PlayMode / GUI / 扫描器或被安全策略禁止的测试。
- 未执行任何 Git 写操作或远程操作；未创建分支 / Worktree；未启动额外实例。
- 未开始第二章或 EN / JA 翻译。

【待确认】开放问题汇总：
1. 三类审批职责与现有正式治理权限的关系，是否存在冲突。
2. 条目 1、2 的归档是否构成对第一章 Demo「逐字呈现」验收要求的正式豁免。
3. 条目 3 关系解锁是否实装的产品裁决。
4. 条目 4–6 的正典唯一来源、逐字文本，以及是否需要独立 UI 表现层。
5. 条目 5 的映射澄清（s2_13 / a20 / a22 / s2_15）。
6. 条目 7 的 diaryNote 正典版本（a06 / a35 / a36 / s1 变体）。
7. 若未来迁移到格式化模板，独立兼容性验证的范围与批准路径。

**最终状态：GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT_READY**
