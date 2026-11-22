# TG-CH01-L10N-27｜全局 UI Key 规则与 NARR 正典归属裁决准备

> 本轮只做静态定向核对与裁决准备，**不执行裁决结果**。未修改任何现有文件，未新增本地化 Key，未运行 Unity 编译 / EditMode / PlayMode，未执行 Git 写操作或远程操作。
> 标记口径：【事实】= 当前资源/代码中可直接核对；【推断】= 有证据支持但未由正式裁决确认；【建议·待批准】= 供审批的方案，未生效；【未验证】= 本轮无法确认或明确不做。

---

## 1. Scope and Baseline

【事实】仓库：`D:\GitHub\Tomorrow-s-Gods`；分支 `main`；HEAD `bc0adee7c053cd281040f3c9da3030132c0170ab`；暂存区空。
【事实】本地 `main` 相对本地 `origin/main`：`ahead 1 / behind 0`（`origin/main...main = 0 1`）。该值只是本地快照；历史跟踪引用曾变化，**不用于推断 GitHub 服务器状态**。
【事实】工作区仅有两份既有受保护文件修改，以及本报告（新增未跟踪）。
【事实】受保护文件哈希未变：
- `tools/guard-public-memory-readonly.ps1` = `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`
- `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` = `3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1`

【事实】沿用既有测试记录（**非本轮执行**）：Unity 编译 PASS；EditMode 43/43 PASS；PlayMode 37/37 PASS；阿萤手册真实剧情 E2E 自动化 PASS；GUI 实际视觉观感 `GUI_VISUAL_NOT_VERIFIED`。
【未验证】远程 GitHub 服务器 HEAD：`REMOTE_SERVER_STATE_NOT_VERIFIED`。本轮未访问远程。

---

## 2. Authoritative Sources

定向读取的来源：

1. `docs/50-剧本/01-第1章完整剧本-小猪的新房.md`：七条候选的剧本行（103、104、110、127、160、313）与相邻上下文。
2. `deliverables/ch01-localization/LocalizationSource.csv`：七条候选的 `ZH` / `SourceAsset` / `Context`。
3. `deliverables/ch01-localization/CONTENT_CONFLICTS.md`：§4 的 12 条 UI 标签式旁白登记，§7 动态 UI 字符串登记。
4. `deliverables/ch01-localization/UI_REMAINING_AUDIT.md`：13 条剩余 UI 候选逐项结论与分类口径。
5. `deliverables/ch01-localization/CH01_L10N_COVERAGE_BASELINE.md`：现有 32 Key、11/24 UI 接入与阻塞分类基线。
6. `docs/80-体验设计/02-音频与本地化规范.md` §5.1–5.4：本地化范围、`UI_{模块}_{名称}` 命名、冻结规则、提取流程。
7. Game String Table：`Game Shared Data.asset` / `Game_zh-CN.asset`，当前 32 Key。
8. 运行时资源：`DialogueGraph_ch1.asset`、`DialogueGraph_ch1_s2.asset`、`dialogue_ch1.csv`、`dialogue_ch1_s2.csv`、`dialogue_ch1_s1_shop_night.csv`。
9. 显示/写入调用点：`CodexUI.cs`、`ToastUI.cs`、`DialogueRunner.cs`、`LockedFragmentHint.cs`、`GameInput.cs`、`L.cs`、`SaveSystem.cs` / `SaveData`、`CodexEntry` 六个资产、`Chapter1Director.cs`。

【事实】String Table 32 Key 中不存在本报告七条候选 Key；存在 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` 与 12 个 `UI_CODEX_*_TITLE/BODY` Key；不存在关系解锁、线索/异常/碎片入口 Hint 或 `UI_CH1_DIARY_LAOZHOU` Key。

---

## 3. Global UI Candidate Findings

### 3.1 共通事实

【事实】`ToastUI.Show` 的全部调用点枚举为 8 处：
- `Chapter1Director.cs:263`（章节编排 Toast，走 `toastLocKey` / `toastText`）
- `DustSystem.cs:191`（心尘唤醒提示）
- `CodexUI.cs:239`（图鉴解锁）
- `CodexUI.cs:382`（对话中不可查看手账）
- `DemoEndScreen.cs:375` / `:381` / `:435`（导出/结算）
- `ResonanceUI.cs:528`（专注不足）

【事实】图鉴解锁的真实路径是 `DialogueRunner.OnCodexUnlocked` → `CodexUI.OnCodexUnlocked` → `ToastUI.Show(BuildCodexUnlockToast(name), 1.8f)`；`BuildCodexUnlockToast(name)` 使用 `L.Get("UI_CH1_TOAST_CODEX_UNLOCK_PREFIX", "解锁新图鉴：") + name`，`name` 来自 `CodexLibrary.Get(id).title` 的本地化显示值（`LocalizedTitle`）。
【事实】现有六个 `CodexEntry` 为林阿婆三条、生命手账一条、动物手账两条；**没有小满表面愿望对应的 CodexEntry 资产**。
【事实】8 处 Toast 调用点中没有好感解锁 Toast，也没有「科普手账 +1 · 动物」这条固定文案。

### 3.2 逐项结论

- **UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE**：【事实】无该具体文本调用点；无对应小满图鉴资产。【推断】通用 Codex Toast 机制可承载同类事件，但当前没有内容可显示；候选文本与通用前缀 + 动态标题不等价。【建议·待批准】归档为设计候选，不新增 `UI_CH1_*` Key，不为它建资产；若未来真做小满图鉴，走全局 Codex 命名与通用 Toast，不复活本章 Key。
- **UI_CH1_TOAST_RELATION_UNLOCK**：【事实】无运行时 Toast、无关系解锁显示消费者。【推断】属于全局关系系统通知，不是章节专属 UI；文本含 NPC 名不自动构成章节 Key 理由。【建议·待批准】保留设计候选；`FEATURE_NOT_IMPLEMENTED`，先裁决全局规则与功能，不新增 Key。
- **UI_CH1_TOAST_CODEX_GAIN**：【事实】无该固定文案调用点；动物类科普获取实际走通用 Codex 解锁 Toast，f13 实际文本为「解锁新图鉴：手账·动物｜家猪的感官」。【推断】机制层覆盖，文本层不等价（候选是「+1 · 类别」计数式提示）。【建议·待批准】归档为设计候选，不新增 Key；若未来要计数式文案，需先批准全局规则与功能改动。

---

## 4. UI/NARR Mapping Findings

【事实】四条候选均无独立 UI 调用点。对应运行时内容以 `DialogueNode.text`（NARR）或 `DialogueNode.diaryNote` / `DialogueChoice.diaryNote` 数据字段存在，不是独立 UI Key。

### 4.1 重点节点核对

| 线索 | 核对结果（解码后） |
|---|---|
| a16 | `speaker=旁白`；`text=线索：木板来自成年男人，钉得很密——他不想它散。`；`locKey` 空；`diaryNote=今天，线索：木板来自成年男人…` |
| s2_09 | `speaker=旁白`；`text=线索：木板来自一个成年男人，钉得很密——他不想它散。`；`locKey` 空；`diaryNote=今天，线索：木板来自成年男人…` |
| a22 | `speaker=旁白`；`text=第一次'心象异常'提示：白天发现，夜晚进入映界。`；`locKey` 空；`nodeKind=0` |
| s2_15 | `speaker=旁白`；`text=第一次心象异常提示：白天发现，夜晚进入映界寻找。`；`locKey` 空；`nodeKind=1` |
| b15 | `speaker=旁白`；`text=碎片入口：储蓄罐的圆形轮廓，浮在投影边缘。`；`locKey` 空；`diaryNote=今天，碎片入口：储蓄罐的圆形…` |
| diaryNote 字段 | `DialogueNode.diaryNote`（`DialogueRunner.cs:115`）与 `DialogueChoice.diaryNote`（`:148`）经 `AppendDiary`（`:296`）写入 `SaveData.diary`；`CodexUI.BuildDiaryEntryCard` 直接显示 `SaveData.DiaryEntry.text`（`CodexUI.cs:758`），不走 UI Key。 |

【事实】`UI_CH1_HINT_ANOMALY` 的既有审计线索 a22/s2_15 与候选文本并非同一句：a22/s2_15 对应剧本第 113 行的教学括注「第一次心象异常提示……」；候选第 110 行的「异常提示：纸板屋上有一层……」更接近 s2_13 的 `text`（「纸板屋上有一层极淡的、不属于这个世界的东西——像水汽在冷玻璃上凝结。」）与主图 a20 的缩写文案（「这纸板屋上，有层不属于这世界的东西。」），但均非逐字一致。审计线索不能未经核对直接当作确定映射。
【事实】老周日记存在多版本：`dialogue_ch1.csv` 的 a06 选项 `diaryNote`（`（老周说，有些人要先学会等。）`）、a35 节点 `diaryNote`（`老周说，有些人，要先学会等。`）、a36 节点 `diaryNote`（`今天，你记下：有些人，要先学…`），s1 备用图另有 `s1_07` / `s1_35` / `s1_36` 近似版本。标点与前缀不一致，无唯一映射。
【事实】`LockedFragmentHint.cs:42` 的锁定态提示为「这里有什么东西在发光……」，与 `UI_CH1_HINT_FRAGMENT_ENTRY` 不同文本，属不同表现层。

【推断】四条候选与 NARR/diaryNote 存在剧情事实层面的重叠，但「剧情旁白 / 日记数据字段」与「UI Hint」是不同表现层；在缺少逐字一致映射与独立调用点的情况下，不能把 NARR 文本直接覆盖为 UI 提示，也不能自动迁移 Key。

---

## 5. Proposed Global Key Policy

【事实】现有规范支持情况：`docs/80-体验设计/02-音频与本地化规范.md` §5.3 已规定 UI 字符串使用 `UI_{模块}_{名称}`（示例 `UI_DIALOGUE_CONFIRM`、`UI_CODEX_TITLE`），§5.4 规定 Key 冻结、增改走追加新 Key。规范**没有**明确的全局/章节前缀裁决细则、Toast 子命名空间、动态参数占位符协议，也没有「每个 NPC 不重复建同义 Key」的成文规则。

【建议·待批准】最小补充（不生效、不实施）：
1. 继续以 `UI_{模块}_{语义}` 为骨架，全大写下划线；模块按**系统**而非章节划分，例如 `UI_CODEX_*`、`UI_RELATION_*`、`UI_ITEM_*`。
2. 区分同类通知：Codex 解锁 Toast、关系解锁 Toast、物品/手账获得 Toast 分别用各自的语义 Key；不因文案含 Chapter1 人物名就归入 `UI_CH1_*`。
3. 动态值（NPC 显示名、图鉴标题、数量、类别）作为独立变量/占位符参数（如 `{0}`、`{1}`），不得通过拼接固定人名生成多个 Key；不为每个 NPC 或每个分类复制同义 Toast Key。
4. 既有 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` 按冻结规则保留，不重命名、不改值；未来新增全局 Key 不得重复创建同功能 Key。
5. 只有具备真实调用点且规则获批后，才追加 Key 并导入 String Table；本轮不新增任何 Key。

---

## 6. Seven-Item Decision Matrix

> 状态允许组合。下表「建议处理方式」使用授权状态集；组合不表示互斥分类相加。

| # | Key / ZH | SourceAsset / Context | 当前归属 | 定稿剧本依据 | 运行时节点或调用点 | 文本逐字一致 | 语义等价 | 功能覆盖 | 建议处理方式 | 新增 UI 功能 | 正典批准 | 最小实施依赖 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | `UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`｜图鉴·小满：表面愿望 已解锁 | `docs/50-剧本/01-第1章完整剧本-小猪的新房.md`｜`CH1;line=104;type=图鉴解锁 Toast;玩家可见;非内部设计备注` | 全局 Codex 系统 Toast 语义；非章节专属 | 第 104 行 `[图鉴·小满：表面愿望 已解锁]`，紧随第 103 行线索提示 | `CodexUI.OnCodexUnlocked` → `BuildCodexUnlockToast`；无小满 CodexEntry；8 处 Toast 中无该固定文案 | 否；通用前缀 + 动态标题不等于该整句 | 机制层同类，文本层不等价 | 通用 Codex Toast 机制存在，但目标资产缺失 | `COVERED_BY_GENERIC_UI + GLOBAL_KEY_POLICY_PENDING + READY_FOR_APPROVAL` | 否（归档）；若未来要专属文案则需全局规则 + 功能批准 | 否（归档） | 批准归档后：不改文件、不加 Key；未来需先有 CodexEntry 与全局规则裁决 |
| 2 | `UI_CH1_TOAST_RELATION_UNLOCK`｜解锁：周有山·"点头" 好感 | 同上｜`CH1;line=127;type=好感解锁 Toast;玩家可见;非内部设计备注` | 全局关系系统 Toast；尚未实现 | 第 127 行 `[解锁：周有山·"点头" 好感]`，与温柔奖励、日记并列 | 无；8 处 Toast 无好感解锁，`Resonance` 仅有数值描述 | 否 | 语义明确但无承载功能 | 无 | `NO_CALLSITE + FEATURE_NOT_IMPLEMENTED + GLOBAL_KEY_POLICY_PENDING + KEEP_AS_DESIGN_CANDIDATE` | 是（关系解锁事件 + Toast 消费者） | 否（归档）；未来需功能与命名批准 | 全局 Toast 规则 + 关系系统事件 + 新 Key + 调用点 + 测试；本轮不实施 |
| 3 | `UI_CH1_TOAST_CODEX_GAIN`｜科普手账 +1 · 动物 | 同上｜`CH1;line=313;type=手账获取 Toast;玩家可见;非内部设计备注` | 全局 Codex / 手账系统 Toast 语义 | 第 313 行 `[科普手账 +1 · 动物]`，紧随家猪感官科普正文 | 实际走 `CodexUI.OnCodexUnlocked`；f13 显示「解锁新图鉴：手账·动物｜家猪的感官」；无该固定文案调用点 | 否 | 机制层同类，文本层不等价 | 通用 Codex Toast 机制已覆盖获取事件 | `COVERED_BY_GENERIC_UI + GLOBAL_KEY_POLICY_PENDING + READY_FOR_APPROVAL` | 否（归档）；若要计数式文案则需全局规则 + 功能批准 | 否（归档） | 批准归档后：不改文件、不加 Key；未来要先批准全局 Key 与展示文案 |
| 4 | `UI_CH1_HINT_CLUE`｜获得线索：木板来自一个成年男人；钉得很密，是不想散开 | 同上｜`CH1;line=103;type=线索提示;玩家可见;非内部设计备注` | 源表设计候选；运行时以 NARR 承载 | 第 103 行 `[获得线索：木板来自一个成年男人；钉得很密，是不想散开]` | a16 / s2_09，均为 `speaker=旁白`、`locKey` 空；无独立 UI 调用点 | 否：候选用「获得线索：…；是不想散开」，a16/s2_09 用「线索：…——他不想它散。」 | 部分重叠，非等价 | 仅 NARR 文本承载，非 UI Hint | `CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE` | 是（若要独立线索 UI） | 是 | 正典裁决唯一来源与逐字文本；再决定 UI 功能、Key 与数据修改；本轮不实施 |
| 5 | `UI_CH1_HINT_ANOMALY`｜异常提示：纸板屋上有一层极淡的、不属于这个世界的东西——像水汽在冷玻璃上凝结 | 同上｜`CH1;line=110;type=心象异常提示;玩家可见;非内部设计备注` | 源表设计候选；运行时以 NARR 承载 | 第 110 行 `[异常提示：纸板屋上有一层极淡的、不属于这个世界的东西——像水汽在冷玻璃上凝结]` | a22/s2_15 为不同的教学句；更接近 s2_13（无「异常提示：」前缀）与 a20 缩写句；无独立 UI 调用点 | 否；审计线索 a22/s2_15 与本候选非同一句 | 部分重叠，非等价 | 仅 NARR 文本承载 | `CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE` | 是（若要独立异常 UI） | 是 | 先纠正/确认候选映射（s2_13 vs a20 vs a22/s2_15），再裁决正典与表现层；本轮不实施 |
| 6 | `UI_CH1_HINT_FRAGMENT_ENTRY`｜碎片入口发现：储蓄罐（投影边缘的圆形轮廓） | 同上｜`CH1;line=160;type=碎片入口提示;玩家可见;非内部设计备注` | 源表设计候选；运行时以 NARR + 独立锁定提示承载 | 第 160 行 `【碎片入口发现：储蓄罐（投影边缘的圆形轮廓）】` | b15 `speaker=旁白`、`text=碎片入口：储蓄罐的圆形轮廓，浮在投影边缘。`、`locKey` 空；`LockedFragmentHint` 为另一文案 | 否 | 部分重叠，非等价 | NARR 与锁定提示分别承载不同状态，非该候选文本 | `CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE` | 是（若要独立发现提示） | 是 | 正典裁决发现态文案与锁定态边界；再决定 UI/Key；本轮不实施 |
| 7 | `UI_CH1_DIARY_LAOZHOU`｜日记：老周说，有些人要先学会等。 | 同上｜`CH1;line=127;type=日记新增;玩家可见;非内部设计备注` | 源表设计候选；运行时以 diaryNote 数据字段承载 | 第 127 行 `[日记：老周说，有些人要先学会等。]` | a06 选项 diaryNote、a35 diaryNote、a36 diaryNote、s1_07/s1_35/s1_36；经 `AppendDiary` 写入 `SaveData.diary`，`CodexUI` 直接显示 | 否（无唯一逐字 UI 字符串；a06 内容近似但带括号） | 剧情事实相关，表现层不同 | 日记写入/显示机制存在，但不是该 UI Key | `CANON_PENDING + NO_CALLSITE + KEEP_AS_DESIGN_CANDIDATE` | 否（日记 UI 已存在）；若另建「新增日记」提示则是 | 是 | 正典裁决唯一 diaryNote 来源与标点；如需改文案只改数据字段，不新增 UI Key；本轮不实施 |

---

## 7. Approval Requests

【建议·待批准】可直接批准的最小事项（证据充分，批准后本轮仍不实施）：

1. **归档两条 Codex Toast 候选**：`UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`、`UI_CH1_TOAST_CODEX_GAIN` 保留为剧本设计候选，不新增 Key、不新增运行时调用点、不改现有图鉴资产。理由：通用 Codex Toast 机制已存在；候选整句无调用点；文本与通用前缀 + 动态标题不等价；其中小满图鉴资产尚不存在。
2. **批准全局 UI Key 规则的最小补充草案**：以 §5.3 `UI_{模块}_{语义}` 为基础，增加「系统模块优先于章节」「动态值用参数」「同义 Toast 不按 NPC/分类复制」三条；既有 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` 冻结保留。该补充在正式批准前不生效。

【未验证 / 待裁决】不能给出直接批准的事项：

3. `UI_CH1_TOAST_RELATION_UNLOCK`：需先决定关系解锁功能是否实装，以及全局关系 Toast 的语义 Key；未实装前仅保留设计候选。
4. 四条 UI/NARR 候选：需正典裁决唯一来源与逐字文本（`CANON_PENDING`），不得自动迁移或覆盖 NARR 文本。
5. `UI_CH1_DIARY_LAOZHOU`：需裁决 a06 / a35 / a36 / s1 变体中哪一个是日记正典；在裁决前不改 CSV/剧情图/存档数据。

---

## 8. Implementation Dependencies

【建议·待批准】若未来批准实施，依赖如下；**本轮均不执行**：

| 事项 | 批准后可能涉及的文件/资产 | 是否新增 Key | 是否新增运行时接入 | 是否需改正典源表 | 回归验证方式 |
|---|---|---|---|---|---|
| 全局 UI Key 规则补充 | `docs/80-体验设计/02-音频与本地化规范.md` §5.3 | 否 | 否 | 否 | 文档审阅；不改运行时 |
| 归档两条 Codex Toast 候选 | 无（仅批准记录） | 否 | 否 | 否 | 确认 String Table 仍为 32 Key、七候选仍缺席 |
| 关系解锁 Toast 实装 | 规范、源表、String Table、关系系统代码与测试 | 是（全局 Key） | 是 | 否（除非正典文本变更） | 编译 + EditMode + PlayMode；核对 9 对白 locKey 与 11 UI Key 无回归 |
| 线索/异常/碎片入口 UI Hint 实装 | 正典裁决记录、源表、String Table、新 UI 组件、对话图/CSV、测试 | 视裁决而定 | 是 | 是 | 编译 + EditMode + PlayMode；确认原 NARR 文本与剧情推进未变 |
| 老周日记正典收敛 | `dialogue_ch1.csv` / `dialogue_ch1_s1_shop_night.csv` / 对应 DialogueGraph 资产、测试 | 否（建议不改 UI Key） | 否 | 是 | 编译 + EditMode + PlayMode；确认 `SaveData.diary` schema 不变、旧存档可读 |

【事实】本轮未对上述任何依赖文件做修改。

---

## 9. Explicit Non-Changes

【事实】本轮明确未执行：
- 未修改 `LocalizationSource.csv`、`CONTENT_CONFLICTS.md`、已有报告或第一章定稿剧本。
- 未修改 Game String Table、`DialogueGraph_ch1.asset` / `DialogueGraph_ch1_s2.asset`、任何 CSV、CodexEntry、UI/Save 代码或测试。
- 未新增本地化 Key，未添加调用点，未改逻辑 ID，未改全局配置。
- 未运行 Unity 编译 / EditMode / PlayMode / 隔离探针 / 扫描器 / GUI 检查。
- 未执行 `git add` / `commit` / `push` / `pull` / `fetch` / `reset` / `clean` / `stash` / `update-ref`，未访问远程。
- 未读取、创建或更新 AI 私有记忆，未调用宿主私有记忆写入能力，未修改公共记忆。
- 未创建分支、Worktree、辅助脚本或其他报告。

---

## 10. Recommended Next Gate

【建议·待批准】下一门禁只做审批，不做开发：

1. 批准或驳回第 7 节的 A-1（归档两条 Codex Toast 候选）与 A-2（全局 UI Key 规则补充草案）。
2. 对四条 UI/NARR 候选给出正典裁决：唯一节点/字段、逐字文本、是否真的需要独立 UI 表现层。
3. 对关系解锁功能给出是否实装的产品裁决；未裁决前保持 `FEATURE_NOT_IMPLEMENTED`。
4. 所有裁决落盘后，再进入最小实施与回归；本轮停止于本报告。

---

**最终状态：GLOBAL_UI_NARR_DECISION_PREP_READY**
