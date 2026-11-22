# TG-CH01-L10N-18｜NPC 与 Codex 本地化定向接入及回归报告

基线：`main` / `459f09d1bbf543cc9e4deaab809910ba2921ccef`，暂存区空，`origin/main...main` = `0 5`（behind 0 / ahead 5）。本轮未执行 Git 提交、暂存或任何远程操作。

---

## 1. NPC / Codex 实际显示链路

### NPC

- `npc.csv` 是内容源；`MRS.EditorTools.CsvImporter.ImportNpc()` 只在 Editor 菜单调用时把它导入为 `NpcRecord` 资产（输出目录 `Assets/_Project/Data/SO`）。
- 全工程扫描结果：**没有任何 `NpcRecord` 资产**，`Data/SO` 目录不存在，`*.asset` 中也没有 `MRS.Data.NpcRecord` 序列化记录；运行时代码中除 Editor 导入器与 QA 扫描外无 `NpcRecord` 消费者。
- 玩家实际看到的说话人名来自 `DialogueNode.speaker`：`DialogueUI.cs:597` 直接把 `node.speaker` 写入 `_nameLabel.text`，同一字符串又参与 `PortraitBook.Get(speaker)` 立绘解析。显示值与逻辑判断耦合，**本轮不修改** `ResolveNodeMood`、Speaker ID、对白资产或 `CsvImporter.cs`。

### Codex

- `Resources/Codex/*.asset` → `CodexLibrary.Reload()`（经 `AssetProvider.LoadAllAssets<CodexEntry>`）→ `CodexUI`。
- `CodexUI.BuildSections()`：`e.npcName` 作为人物图鉴分组目录标题；`CodexEntry.NoteLabel/KindLabel` 作为条目标签。
- `CodexUI.BuildEntryCard()`：解锁分支显示 `e.title`（标题）与 `e.body`（正文）；未解锁分支显示 `e.unlockHint` 与固定占位文本。
- `CodexUI.OnCodexUnlocked()`：取 `CodexLibrary.Get(id).title` 作为 Toast 的 `name`，前缀仍由 `L.Get("UI_CH1_TOAST_CODEX_UNLOCK_PREFIX", "解锁新图鉴：")` 本地化，显示时长仍为 `1.8f`。
- 当前工程内所有 `collectCodexId` / `unlockCodexId` 均为空；因此标题/正文的显示依赖存档 `unlockedCodex` 已包含对应 id。本轮验证的是**真实 UI 调用链上的取值正确**，不虚构已有解锁入口。

---

## 2. 小满四项正典字段同步状态

`npc.csv` 的 `npc_xiaoman` 四项已与第一章 v1.0 定稿 §0.2 完全一致（静态 CSV 解析比对 PASS）：

| 字段 | 当前 CSV / 剧本正典 |
|---|---|
| 梦想表层 | 让"小猪"住进自己钉的小屋 |
| 梦想真实 | 想让妈妈回来住一次 |
| 遗憾 | 妈妈生病后，她没敢问"你什么时候回来" |
| 秘密 | 储蓄罐里的钱不是零花钱，是她攒的"妈妈回来的次数" |

但 Unity 侧 **没有对应 `NpcRecord` 资产**，因此不存在可同步的资产字段，也没有旧设定残留在资产中；更没有玩家可见的 Codex/Ledger 路径读取这四项。按授权边界：未新建 NpcRecord、未全量重导入、未改其他 NPC、未改五维/条件/奖励/存档结构。该项登记为 `NO_RUNTIME_ASSET`（非资产旧值冲突），本轮不接入 Key。

---

## 3. 新增 Key 数量与完整清单

新增 **10 个 Key**（上限 12），全部位于既有 `Game` String Table Collection / `zh-CN`，无第二套 Collection、无 EN/JA、无批量导入 231 条。

| Key | 来源资产 | 显示位置 | ZH |
|---|---|---|---|
| `UI_CODEX_LIN_SURFACE_TITLE` | Codex_Ledger_LinSurface.asset | 条目卡标题 / 解锁 Toast name | 林阿婆的表层愿望 |
| `UI_CODEX_LIN_SURFACE_BODY` | Codex_Ledger_LinSurface.asset | 条目卡正文 | 她说，最大的心愿是能再给孙女做一顿桂花糕。 |
| `UI_CODEX_LIN_TRUE_TITLE` | Codex_Ledger_LinTrue.asset | 条目卡标题 / 解锁 Toast name | 林阿婆的真实梦想 |
| `UI_CODEX_LIN_TRUE_BODY` | Codex_Ledger_LinTrue.asset | 条目卡正文 | 其实她真正想要的，是在自己还认得所有人的时候，好好说一次再见。 |
| `UI_CODEX_LIN_REGRET_TITLE` | Codex_Ledger_LinRegret.asset | 条目卡标题 / 解锁 Toast name | 林阿婆的遗憾 |
| `UI_CODEX_LIN_REGRET_BODY` | Codex_Ledger_LinRegret.asset | 条目卡正文 | 那年冬天，她把孙女最爱的红围巾弄丢了，至今没敢告诉她。 |
| `UI_CODEX_NOTE_LIFE_1_TITLE` | Codex_Note_Life_1.asset | 科普手账条目卡标题 / 解锁 Toast name | 衰老与记忆 |
| `UI_CODEX_NOTE_LIFE_1_BODY` | Codex_Note_Life_1.asset | 科普手账条目卡正文 | 海马体随年龄萎缩，记忆会先褪去最近的、再褪去最远的——所以老人常记得年少，却忘了早饭。 |
| `UI_CODEX_NOTE_ANIMAL_1_TITLE` | Codex_Note_Animal_1.asset | 科普手账条目卡标题 / 解锁 Toast name | 渡鸦的礼物 |
| `UI_CODEX_NOTE_ANIMAL_1_BODY` | Codex_Note_Animal_1.asset | 科普手账条目卡正文 | 渡鸦会把闪亮的东西藏起来当‘礼物’。它们能记住上百个藏食点长达数月。 |

命名依据：`docs/80-体验设计/02-音频与本地化规范.md` §5.3 的 `UI_{模块}_{名称}` 规则；ZH 逐字取自已存在的正式 CodexEntry 资产，与 `CodexSeed.cs` 原始内容一致。

---

## 4. 阿萤手册资产边界

- `UI_CODEX_NOTE_SWINE_SENSE_TITLE` / `UI_CODEX_NOTE_SWINE_SENSE_BODY` 在 `LocalizationSource.csv` 中存在，来源为定稿剧本 L311。
- 工程内 `Resources/Codex` 仅有 5 条种子资产，未找到任何 `codex_note_swine` / 家猪的感官 CodexEntry，也没有对应解锁调用点。
- 结论：**ASSET_NOT_IMPLEMENTED**。本轮未创建 CodexEntry、未改解锁流程、未把手册正文写回阿萤对白。该项留待单独授权创建内容资产。

---

## 5. 实际修改文件与新增资源

修改（10 个，均为授权范围）：

- `unity-project/Assets/_Project/Scripts/MRS.Core/Codex/CodexEntry.cs`：新增 `titleLocKey` / `bodyLocKey` 两个可选序列化字段。
- `unity-project/Assets/_Project/Scripts/MRS.Core/UI/CodexUI.cs`：新增 `LocalizedTitle` / `LocalizedBody`，并在条目卡标题、正文、解锁 Toast name 三处调用。
- `unity-project/Assets/_Project/Audio/Localization/Tables/Game Shared Data.asset`、`Game_zh-CN.asset`：新增 10 个配对条目（m_Id `3000000301`–`3000000310`）。
- 5 个 CodexEntry 资产：`Codex_Ledger_LinSurface` / `LinTrue` / `LinRegret` / `Codex_Note_Life_1` / `Codex_Note_Animal_1`，仅写入 locKey，原 id/category/title/body/npcId/npcName/ledgerKind/noteCategory/unlockHint/eternallyAbsent 不变。
- `unity-project/Assets/_Project/Tests/Core/UiLocalizationBatch2EditModeTests.cs`：新增 4 个 L10N-18 针对性测试。

新增：仅本报告 `deliverables/ch01-localization/NPC_CODEX_INTEGRATION_REPORT.md`。未新增 Unity 资产、GUID 或 `.meta` 文件；`.meta` 全部保持原样。验证日志写入 `unity-project/Logs/l10n18_*`（运行产物，非源码交付）。

---

## 6. String Table 最终条数

**30 条**：原有 20 条 + 新增 10 条。

- Shared Data：30 个 `m_Key`，30 个唯一 `m_Id`，无重复。
- Game_zh-CN：30 个 `m_Id`，与 Shared Data 严格一一配对。
- 原 20 条 Key 与 m_Id 未改动；未创建 EN/JA 表。

---

## 7. 验证结果

| 项目 | 结果 | 说明 |
|---|---|---|
| Unity 编译 | PASS | batchmode exit 0；`error CS` 0。日志中的 NamedPipe 警告发生在退出阶段，属 Unity 基础设施噪声。 |
| EditMode | PASS | `40/40`，`result="Passed"`，failed 0（原 36 + 本轮 4）。 |
| PlayMode | PASS | `34/34`，`result="Passed"`，failed 0。 |
| 新增 10 Key 中文命中 | PASS | 用 `__MISS__` 哨兵 fallback 验证，全部返回表中中文。 |
| 缺失 / 空 Key 回退 | PASS | EditMode 断言：不存在 Key、null、空串、CodexEntry 空 locKey 均回退中文。 |
| 初始化未完成时回退 | 静态检查 PASS | `L.cs` 第 74–76 行 `IsValid()/IsDone` 回退路径未改；本轮未重跑隔离探针（NOT_VERIFIED，沿用 L10N-16 的 45/45 隔离证据）。 |
| Codex 显示调用链 | PASS | `CodexUI.LocalizedTitle/LocalizedBody` 用于条目卡标题/正文；Toast name 也走本地化标题。 |
| 图鉴解锁与 Toast 行为 | PASS | 前缀 Key、拼接顺序、1.8f 时长、幂等解锁逻辑均未改；测试断言前缀 + 本地化标题。 |
| 小满四项正典字段 | PASS | CSV 静态解析与剧本 §0.2 逐字一致；无 NpcRecord 资产可比对。 |
| 原有 20 Key 不回归 | PASS | EditMode 全量断言 20 个原 Key 均命中。 |
| 存档 / Speaker / 剧情逻辑 | PASS（静态） | `git diff --name-only` 不含 SaveData、DialogueRunner、ResolveNodeMood、DialogueDiaryAutoFiller、任何 DialogueGraph 或六份已提交 CSV。 |
| Console Error | PASS | `l10n18_*.log` 无 `error CS` / `Compilation failed` / `[Error]`；测试 failed 0。 |
| GUI 人工 Play 观感 | NOT_VERIFIED | mcp 不可用（无 8080、无 Editor 进程、会话无 mcp 工具）；未把人工观感写成 PASS。 |

测试分类：实际 Unity Editor 运行 = 编译 / EditMode / PlayMode；隔离探针 = 本轮未重跑；静态检查 = 小满字段、回退路径、逻辑边界；人工 GUI Play = NOT_VERIFIED。

---

## 8. 尚未接入的 NPC / Codex 文本及原因

| 候选 | 原因 |
|---|---|
| `NPC_XIAOMAN_DISPLAYNAME` 及四项三层字段 | 无 NpcRecord 资产、无运行时消费者；`DialogueNode.speaker` 与逻辑耦合，按边界不改。 |
| `NPC_LAOZHOU_*` 5 条 | `PendingScriptConfirmation`，且同样无 NpcRecord 资产与消费者。 |
| 小灯 / 小李 / 阿萤 / 执念藤 / 新房 5 条 displayName | 无正式 SpeakerId；实际显示走 `node.speaker` 中文逻辑字符串，不单独本地化。 |
| `UI_CODEX_NOTE_SWINE_SENSE_TITLE/BODY` | ASSET_NOT_IMPLEMENTED，无等效 CodexEntry 与使用点。 |
| `UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`、`UI_CH1_TOAST_CODEX_GAIN`、好感解锁 Toast 等 | 上一轮已归 C/E 类：无实际调用点或需全局命名裁决，本轮不硬编码 `UI_CH1_*`。 |
| 图鉴标签（`KindLabel`/`NoteLabel`）、`unlockHint`、NPC 分组名 `npcName` | 来源稳定但属于整组（10+ 条）；本轮优先接入 5 个已有资产的标题/正文，剩余额度不足以保持标签组完整，故不 Half-integrate。 |

---

## 9. 受保护文件完整性

| 文件 | SHA256 | 状态 |
|---|---|---|
| `tools/guard-public-memory-readonly.ps1` | `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0` | 未改、未暂存、与预期一致 |
| `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` | `3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1` | 未改、未暂存、与预期一致 |

---

## 10. Git 状态

- HEAD 仍为 `459f09d1bbf543cc9e4deaab809910ba2921ccef`，未提交。
- 暂存区为空；未执行 `git add` / `commit` / `push` / `pull` / `fetch` / `reset` / `clean` / `stash`。
- 工作区修改：本轮 10 个授权文件 + 2 个既有受保护文件；新增未跟踪文件仅本报告。
- `origin/main...main` 仍为 `0 5`（behind 0 / ahead 5），未执行远程操作。
- 未访问其他项目，未修改全局配置、公共记忆或 AI 私有记忆，未启动额外 WorkBuddy 实例。

---

**最终状态：L10N_NPC_CODEX_PASS**
