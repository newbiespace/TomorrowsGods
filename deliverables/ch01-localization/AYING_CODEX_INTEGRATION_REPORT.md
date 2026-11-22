# TG-CH01-L10N-20｜阿萤手册 Codex 资产创建与解锁接线报告

基线：`main` / `759ddf2ac34f38062be3c7b9cd8ffdb21a5f2588`，暂存区空，`origin/main...main` = `0 6`（behind 0 / ahead 6）。本轮未执行 Git 提交、暂存或任何远程操作。

**最终状态：AYING_CODEX_ASSET_READY_UNLOCK_WIRED**（内容资产已创建并接线至唯一已批准节点；「真实对话推进到 f13」的端到端观感仍属人工 Play 验证范围，标注 NOT_VERIFIED）

---

## 1. 剧本来源

第一章 v1.0 定稿剧本 §7.2「旁白 · 科普手账（自然嵌入）」，L311：

- 标题：`手账·动物｜家猪的感官`
- 正文：`家猪嗅觉发达，嗅觉神经元数量约为人类的数倍；它们对陌生气味与突然的声音反应强烈。福利养殖建议提供可躲藏空间与垫料。`
- 解锁标记：L313 `**\`[科普手账 +1 · 动物]\`**`（紧跟阿萤说完话之后、时间跳跃之前）。
- 与 `LocalizationSource.csv` 第 206/207 行（`UI_CODEX_NOTE_SWINE_SENSE_TITLE/BODY`，CH1;line=311）逐字一致。
- 未补写科学说明，未改写叙事，未把正文放回 `DLG_CH1_AYING_002`，标题/正文保持两个独立 Key。

## 2. 新 CodexEntry 资产

| 项 | 值 |
|---|---|
| 文件 | `unity-project/Assets/_Project/Data/Resources/Codex/Codex_Note_Animal_2.asset`（+ `.meta`） |
| GUID | `42fa2730bd7d4116842ff937db4fe0fb`（编译日志确认 NativeFormatImporter 导入成功，与既有 .meta 无冲突） |
| id | `codex_note_animal_2`（遵循 CodexSeed 既有 `codex_note_{NoteCategory}_{序号}` 约定；动物类第二条） |
| category | `Note`（科普手账） |
| noteCategory | `Animal`（动物） |
| npcId / npcName | 空（与其他科普手账条目一致，不引用 NPC） |
| title / body | 定稿原文逐字一致（中文 fallback） |
| titleLocKey / bodyLocKey | `UI_CODEX_NOTE_SWINE_SENSE_TITLE` / `UI_CODEX_NOTE_SWINE_SENSE_BODY` |

未改动既有五个 CodexEntry，未创建第二套 CodexLibrary / CodexUI；`CodexLibrary` 经 `AssetProvider.LoadAllAssets<CodexEntry>`（Resources 全目录扫描）自动发现新资产，无需额外注册。

## 3. String Table

沿用 `Game` Collection / zh-CN：**30 → 32 Key**。

- 新增：`UI_CODEX_NOTE_SWINE_SENSE_TITLE`（m_Id `3000000311`）、`UI_CODEX_NOTE_SWINE_SENSE_BODY`（m_Id `3000000312`）。
- 原 30 Key 与 m_Id 完整保留；两表 32/32 严格一一配对，Key 与 m_Id 唯一。
- 中文值与定稿原文逐字一致；未创建 EN/JA；未安装/升级 Package。

## 4. 解锁接线（条件授权判定：满足）

| 条件 | 结论 |
|---|---|
| 剧情节点唯一 | f10–f13 是 §7.2 在图内的唯一对应序列；f13 为该场景最后一个阿萤对白节点（locKey `DLG_CH1_AYING_002`） |
| 解锁时机有已批准剧本依据 | 剧本 L313 `[科普手账 +1 · 动物]` 明确在 §7.2 阿萤台词结束后获得；f13 之后即时间跳跃 f14，图中无独立手账节点，f13 即图内该时刻 |
| Codex ID 对应 | `f13.collectCodexId = codex_note_animal_2`，与新资产 id 一致 |
| 不改文本/条件/跳转 | 仅写入 collectCodexId；text/speaker/locKey/nextNodeId/choices 不变（f13 无选项，唯一入口 f12） |
| 不改存档结构 | 复用既有 `SaveData.unlockedCodex` 列表 |
| 不重复解锁 | `UnlockCodex` 自带 `list.Contains` 幂等守卫（PlayMode 实测二次调用返回 false） |
| 不依赖 NPC 数据 | Note 类条目，npcId/npcName 为空 |
| 既有解锁 API | `DialogueRunner.GoTo → UnlockCodex(node.collectCodexId)`（T-02 机制），未建立第二套 |

**实际修改**：`DialogueGraph_ch1.asset` 仅 f13 节点 1 行字段值。L10N-20 时同节点曾另有 2 行 `jumpToGraphAddress/jumpToNodeId` 行尾空格的语义等价序列化差异，已按 L10N-21 授权在提交前精确恢复，最终提交差异仅含 `collectCodexId` 目标行。

## 5. 验证结果

| 项目 | 结果 | 说明 |
|---|---|---|
| Unity 编译 | PASS | batchmode exit 0；`error CS` 0；新资产按 GUID 导入成功。 |
| EditMode | PASS | **43/43**（原 40 + 新 3：资产发现/内容逐字、Key 命中与显示链、f13 接线与相邻节点不变）。 |
| PlayMode | PASS | **35/35**（原 34 + 新 1：解锁写入存档、事件触发、幂等）。 |
| CodexLibrary 资源发现 | PASS | 经 `AssetProvider.LoadAllAssets<CodexEntry>`（与 Reload 同路径）发现 6 条、id 唯一。 |
| 标题/正文 Key 命中 | PASS | 两 Key 命中表中中文；`CodexUI.LocalizedTitle/LocalizedBody` 显示值正确。 |
| 缺失 / 空 Key 回退 | PASS | 既有 EditMode 回退断言 + 空 locKey 回退资产中文（本轮未改 `L.cs`/`CodexUI.cs`，回归覆盖）。 |
| 初始化未就绪回退 | 静态检查 PASS | `L.cs` 回退路径未改动；隔离探针未重跑（沿用 L10N-16 45/45 证据）。 |
| 原有 20/30 Key 不回归 | PASS | `OriginalTwentyKeys_StillHitZhTable` 等既有断言全过；静态确认 30 条完整。 |
| 解锁事件与存档状态 | PASS（API 层） | `UnlockCodex` 写入 `SaveData.unlockedCodex`、`OnCodexUnlocked` 触发一次、二次调用幂等。 |
| 真实对话推进到 f13 的端到端 | **NOT_VERIFIED** | 需 GUI 人工 Play；未把隔离/API 层通过写成端到端通过。 |
| Console Error | PASS | 三份日志（compile/edit/play2）`[Error]`/`error CS`/`Compilation failed` 均为 0。 |

### 过程中的回归与修复（如实记录）

首轮 PlayMode **33/35**：`AyingCodexUnlockPlayModeTests` 通过，但既有 `Click_OnDialoguePanel_AdvancesTheLine`、`Click_OnLockedChoice_ShakesExplainsAndDoesNotAdvance` 失败——两者均为指针事件未到达面板（键盘用例全过）。根因：新夹具按字母序最先运行，先加载了 DialogueTest 场景，其 DontDestroyOnLoad 单例（WorldStateDirector 等）的持久化状态干扰了后续夹具的指针拾取链路。修复：新夹具改为**最小组件装配**（不加载场景，自建 SaveSystem + DialogueRunner），TearDown 销毁并恢复静态 `WorldStateDirector.SaveRequest`。复跑 PlayMode **35/35 PASS**，两个点击用例恢复通过。未修改任何既有测试与生产代码。

## 6. 新增与修改文件清单

新增（4）：
- `unity-project/Assets/_Project/Data/Resources/Codex/Codex_Note_Animal_2.asset`
- `unity-project/Assets/_Project/Data/Resources/Codex/Codex_Note_Animal_2.asset.meta`
- `unity-project/Assets/_Project/Tests/PlayMode/AyingCodexUnlockPlayModeTests.cs`
- `unity-project/Assets/_Project/Tests/PlayMode/AyingCodexUnlockPlayModeTests.cs.meta`

修改（3 + 本报告）：
- `Game Shared Data.asset` / `Game_zh-CN.asset`：各 +4 行（2 条配对条目）。
- `DialogueGraph_ch1.asset`：f13 节点 collectCodexId 接线（1 行实质变更）。
- `UiLocalizationBatch2EditModeTests.cs`：新增 3 个 L10N-20 用例，既有用例未动。

未修改：定稿剧本、LocalizationSource.csv、CONTENT_CONFLICTS.md、UI_REMAINING_AUDIT.md、六份 CSV、既有 5 个 CodexEntry、`L.cs`、`CodexEntry.cs`、`CodexUI.cs`、`CsvImporter.cs`、SaveData、ResolveNodeMood、DialogueDiaryAutoFiller、扫描器及设计文档。

## 7. 剩余依赖与限制

- 图鉴解锁 Toast 的实际组合显示、f13 端到端解锁流程需 GUI 人工 Play（NOT_VERIFIED）。
- 种子生成器 `CodexSeed.WireChapterOne` 中的 a04a/a07/a10 演示接线仍为空（本轮未触碰；若执行该菜单会一并写入，需单独授权）。
- `NPC_XIAOMAN` 等其余候选仍按 L10N-18 的归属结论（无 NpcRecord 资产 / PendingScriptConfirmation 等），未在本轮接入。

## 8. 受保护文件与 Git 状态

- `tools/guard-public-memory-readonly.ps1`：`286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`（未变、未提交、未暂存）
- `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md`：`3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1`（未变、未提交、未暂存）
- HEAD 仍为 `759ddf2`；未执行 add / commit / push / pull / fetch / reset / clean / stash；`origin/main...main` = `0 6`。
- 未读取/创建/更新任何 AI 私有记忆，未访问其他项目，未修改全局配置或 Windows ACL，未启动额外 WorkBuddy 实例。
