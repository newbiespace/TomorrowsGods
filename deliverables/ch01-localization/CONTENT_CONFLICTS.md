# TG-CH01-L10N-04｜第一章本地化内容冲突登记

> 本文件仅登记冲突、来源裁决与待确认事项。
> 对应候选源表：`deliverables/ch01-localization/LocalizationSource.csv`
> 本轮修改前 SHA256：`10b2af6a31ce48f956531e9cf377f468c9345af016507dd1f2c8682159887722`
> 本轮修改后 SHA256：`85037878bb2b9f578d35c7592ec6918e1e4d2b2439064507d0fcfde4b1a71835`
>
> 本轮**未修改**第一章定稿剧本、`docs/80-体验设计/02-音频与本地化规范.md`、任何 Unity 对话资源 / NPC 数据 / C# / Prefab / ScriptableObject。
> 所有 Unity 侧差异均以「待同步」登记，不得视为已完成同步。

## 0. 裁决原则（TG-CH01-L10N-04 授权）

1. 第一章 v1.0 定稿剧本是剧情正典。
2. Unity 运行时资源中的玩家可见文本纳入本地化覆盖，但不因此自动成为定稿剧情。
3. 同一剧情节点与定稿剧本存在明确冲突时，以剧本为候选 ZH 的权威依据。
4. 本轮不修改 Unity 运行时资源。
5. 未确定的剧情、Speaker ID 与资产映射保留待确认状态。

---

## 1. 已规范化的对白 Key（9 条）

全部 ZH 由定稿剧本逐字抽取（仅剔除 `**` 加粗标记与句末舞台括号），并在 Context 追加 `CanonSource=Chapter1ScriptV1;CanonLine=NNN;RuntimeTextSuperseded`。原运行时文本仅在此登记，仍存在于 Unity 资源中。

| Key | 剧本行 | 现 CSV / 剧本逐字 ZH | 修改前 Unity 运行时 ZH | 差异类型 |
|---|---:|---|---|---|
| `DLG_CH1_LIXIAO_002` | L075 | 睡不着的夜里最贵。 | 睡不着？夜里这班最难熬。 | 语义不同 |
| `DLG_CH1_XIAOMAN_007` | L106 | 大人们说它是猪，猪是 pigs，是用来吃的。 | 大人们说它是猪，猪是拿来吃的。 | 措辞不同（语义一致） |
| `DLG_CH1_XIAOMAN_008` | L108 | ……等我有钱了，我给它买真的房子。 | ……等我有钱了，给它买真的房子。 | 措辞不同（语义一致） |
| `DLG_CH1_XIAODENG_005` | L140 | 你看东西的时候会眨眼。你对那栋房子眨眼了。 | 你看东西会眨眼。你对那房子眨眼了。 | 措辞不同（语义一致） |
| `DLG_CH1_XIAODENG_012` | L174 | 我怕这里太亮，我把自己照得太清楚。 | 我怕这里太亮，把自己照得太清楚。 | 措辞不同（语义一致） |
| `DLG_CH1_LAOZHOU_002` | L121 | 说过一句。三个月前，说"爷爷你为什么不画画"。 | 三个月前，她说：爷爷你为什么不画画。 | 措辞不同（语义一致） |
| `DLG_CH1_LAOZHOU_004` | L125 | 小子，你听好——有些问题问出来，人就跑了。你得等他先跑回来。 | 有些问题问出来，人就跑了。等他先跑回来。 | 措辞不同（语义一致） |
| `DLG_CH1_XIAOMAN_023` | L332 | 对了！那个猪——我给它起新名字了！ | 对了！那头猪——我给它起新名字了！ | 措辞不同（语义一致） |
| `DLG_CH1_AYING_002` | L309 | 它闻不出味道。它能靠鼻子找到食物，也靠鼻子认出同类。 | 它闻不出味道，但鼻子灵得很——嗅觉神经元是人类的好几倍，靠鼻子找食物、认同类。它也怕生，福利养殖建议给猪留个能躲的地方，再铺点垫料。 | 语义不同 + 归属冲突（手册正文混入对白） |

**阿萤特别处理**：L311 的手账正文保留在独立 Key `UI_CODEX_NOTE_SWINE_SENSE_TITLE` / `UI_CODEX_NOTE_SWINE_SENSE_BODY`，未拼回 `DLG_CH1_AYING_002`。

---

## 2. 小满 NPC 四项设定冲突（4 条）

四项 ZH 保持候选表中已依据定稿剧本建立的值，Context 已追加 `CanonSource=Chapter1ScriptV1;RuntimeNpcMismatch=PendingSync`。**本轮未修改 `npc.csv` 或任何 Unity 资源，Unity NPC 数据尚未同步。**

### 2.1 `NPC_XIAOMAN_SURFACEDREAM`
- 剧本定稿原文（L042）：`让"小猪"住进自己钉的小屋`
- `npc.csv` 当前原文：`想养一只兔子`
- 运行时数据来源：`unity-project/Assets/_Project/Data/CSV/npc.csv`，记录 `npc_xiaoman`，列 `梦想表层`；由 `MRS.EditorTools/Editor/CsvImporter.cs` 的 `ImportNpc()` 灌入 `NpcRecord`
- 建议未来同步方向：以剧本 L042 为准更新运行时表层愿望；同步前需在运行时验证图鉴/UI 是否读取该字段
- 当前事实：未修改运行时资源

### 2.2 `NPC_XIAOMAN_TRUEDREAM`
- 剧本定稿原文（L043）：`想让妈妈回来住一次`
- `npc.csv` 当前原文：`想让妈妈留下来`
- 运行时数据来源：同上，`梦想真实` 列
- 建议未来同步方向：以剧本 L043 为准更新；注意「回来住一次」含时间性，与「留下来」语义不同
- 当前事实：未修改运行时资源

### 2.3 `NPC_XIAOMAN_REGRET`
- 剧本定稿原文（L044）：`妈妈生病后，她没敢问"你什么时候回来"`
- `npc.csv` 当前原文：`妈妈去了很远的地方再没回来`
- 运行时数据来源：同上，`遗憾` 列
- 建议未来同步方向：以剧本 L044 为准更新；运行时旧文案改变了「生病/出院」这一关键设定
- 当前事实：未修改运行时资源

### 2.4 `NPC_XIAOMAN_SECRET`
- 剧本定稿原文（L045）：`储蓄罐里的钱不是零花钱，是她攒的"妈妈回来的次数"`
- `npc.csv` 当前原文：`她其实记得妈妈离开那天的每一个细节但假装忘了`
- 运行时数据来源：同上，`秘密` 列
- 建议未来同步方向：以剧本 L045 为准更新；运行时旧文案与 L190–L205、L289–L295 的储蓄罐情节不符
- 当前事实：未修改运行时资源

### 2.5 附带：老周四项字段（非本轮裁决）
`NPC_LAOZHOU_SURFACEDREAM` / `TRUEDREAM` / `REGRET` / `SECRET` 取自 `npc.csv`，定稿剧本无对应三层字段表，继续保留 `PendingScriptConfirmation`，未纳入本轮正典改写。

---

## 3. 运行时独有剧情文本（33 条支线 / 共 86 条标记）

定稿剧本完全没有便利店货架支线。`dialogue_ch1_branch.csv` 的 33 条玩家可见文本已全部保留，并追加 `RuntimeOnly;PendingCanonConfirmation`；未删除、未改名。

### 3.1 33 条便利店支线 Key（正典待确认）

`DLG_CH1_NARR_038`、`DLG_CH1_PROTAGONIST_050`、`DLG_CH1_PROTAGONIST_051`、`DLG_CH1_LAOBAN_001`、`DLG_CH1_LAOBAN_002`、`DLG_CH1_PROTAGONIST_052`、`DLG_CH1_PROTAGONIST_053`、`DLG_CH1_LAOBAN_003`、`DLG_CH1_NARR_039`、`DLG_CH1_NARR_040`、`DLG_CH1_PROTAGONIST_054`、`DLG_CH1_NARR_041`、`DLG_CH1_PROTAGONIST_055`、`DLG_CH1_PROTAGONIST_056`、`DLG_CH1_NARR_042`、`DLG_CH1_PROTAGONIST_057`、`DLG_CH1_PROTAGONIST_058`、`DLG_CH1_PROTAGONIST_059`、`DLG_CH1_NARR_043`、`DLG_CH1_NARR_044`、`DLG_CH1_NARR_045`、`DLG_CH1_PROTAGONIST_060`、`DLG_CH1_NARR_046`、`DLG_CH1_PROTAGONIST_061`、`DLG_CH1_LAOZHOU_005`、`DLG_CH1_PROTAGONIST_062`、`DLG_CH1_LAOZHOU_006`、`DLG_CH1_PROTAGONIST_063`、`DLG_CH1_PROTAGONIST_064`、`DLG_CH1_LAOZHOU_007`、`DLG_CH1_NARR_047`、`DLG_CH1_NARR_048`、`DLG_CH1_PROTAGONIST_065`

来源：`unity-project/Assets/_Project/Data/CSV/dialogue_ch1_branch.csv`。其中含「老板」这一在定稿剧本中未出场的说话者，以及老周画画往事的新增内容。

### 3.2 全量 86 条 `RuntimeOnly;PendingCanonConfirmation` Key

除上述 33 条支线外，另含 53 条运行时场景叙述/改写文本（主对话 CSV、s2、结局等来源）。完整清单：

`DLG_CH1_PROTAGONIST_001`、`DLG_CH1_LIXIAO_003`、`DLG_CH1_LIXIAO_004`、`DLG_CH1_PROTAGONIST_005`、`DLG_CH1_LIXIAO_006`、`DLG_CH1_NARR_001`、`DLG_CH1_XIAOMAN_003`、`DLG_CH1_PROTAGONIST_011`、`DLG_CH1_XIAOMAN_004`、`DLG_CH1_NARR_002`、`DLG_CH1_XIAODENG_002`、`DLG_CH1_NARR_003`、`DLG_CH1_NARR_004`、`DLG_CH1_NARR_005`、`DLG_CH1_NARR_006`、`DLG_CH1_NARR_007`、`DLG_CH1_NARR_008`、`DLG_CH1_NARR_009`、`DLG_CH1_XIAODENG_007`、`DLG_CH1_NARR_010`、`DLG_CH1_NARR_011`、`DLG_CH1_NARR_012`、`DLG_CH1_NARR_013`、`DLG_CH1_NARR_014`、`DLG_CH1_NARR_015`、`DLG_CH1_NARR_016`、`DLG_CH1_XIAOMAN_010`、`DLG_CH1_NARR_017`、`DLG_CH1_NARR_018`、`DLG_CH1_PROTAGONIST_024`、`DLG_CH1_NARR_019`、`DLG_CH1_PROTAGONIST_027`、`DLG_CH1_PROTAGONIST_030`、`DLG_CH1_NARR_020`、`DLG_CH1_NARR_021`、`DLG_CH1_PROTAGONIST_033`、`DLG_CH1_NARR_022`、`DLG_CH1_XIAODENG_019`、`DLG_CH1_NARR_023`、`DLG_CH1_NARR_024`、`DLG_CH1_NARR_025`、`DLG_CH1_PROTAGONIST_036`、`DLG_CH1_PROTAGONIST_040`、`DLG_CH1_NARR_026`、`DLG_CH1_PROTAGONIST_043`、`DLG_CH1_NARR_028`、`DLG_CH1_NARR_029`、`DLG_CH1_NARR_031`、`DLG_CH1_NARR_032`、`DLG_CH1_PROTAGONIST_049`、`DLG_CH1_NARR_034`、`DLG_CH1_NARR_036`、`DLG_CH1_NARR_037`、`DLG_CH1_NARR_038`、`DLG_CH1_PROTAGONIST_050`、`DLG_CH1_PROTAGONIST_051`、`DLG_CH1_LAOBAN_001`、`DLG_CH1_LAOBAN_002`、`DLG_CH1_PROTAGONIST_052`、`DLG_CH1_PROTAGONIST_053`、`DLG_CH1_LAOBAN_003`、`DLG_CH1_NARR_039`、`DLG_CH1_NARR_040`、`DLG_CH1_PROTAGONIST_054`、`DLG_CH1_NARR_041`、`DLG_CH1_PROTAGONIST_055`、`DLG_CH1_PROTAGONIST_056`、`DLG_CH1_NARR_042`、`DLG_CH1_PROTAGONIST_057`、`DLG_CH1_PROTAGONIST_058`、`DLG_CH1_PROTAGONIST_059`、`DLG_CH1_NARR_043`、`DLG_CH1_NARR_044`、`DLG_CH1_NARR_045`、`DLG_CH1_PROTAGONIST_060`、`DLG_CH1_NARR_046`、`DLG_CH1_PROTAGONIST_061`、`DLG_CH1_LAOZHOU_005`、`DLG_CH1_PROTAGONIST_062`、`DLG_CH1_LAOZHOU_006`、`DLG_CH1_PROTAGONIST_063`、`DLG_CH1_PROTAGONIST_064`、`DLG_CH1_LAOZHOU_007`、`DLG_CH1_NARR_047`、`DLG_CH1_NARR_048`、`DLG_CH1_PROTAGONIST_065`

判定口径：对白文本经标点/格式归一化后仍无法在定稿剧本中定位，且本轮 9 条正典改写之外的 Unity 独有剧情内容。已有明确批准来源的运行时 UI 文本（`ch1.asset`、`DemoEndScreen.cs`、`GameInput.cs`）未统一加此标记。

---

## 4. 12 条 UI 标签式旁白分类问题（仅登记，不改名）

48 条 `DLG_CH1_NARR_*` 全部保留现有 Key，避免破坏引用稳定性。其中 12 条以 UI 标签式前缀开头，属于「分类候选」，留待后续版本评估是否迁移至 `UI_CH1_*`：

| Key | ZH 片段 | 标签类型 |
|---|---|---|
| `DLG_CH1_NARR_002` | 线索：木板来自成年男人…… | 线索 |
| `DLG_CH1_NARR_003` | 第一次'心象异常'提示：白天发现…… | 异常提示 |
| `DLG_CH1_NARR_011` | 碎片入口：储蓄罐的圆形轮廓…… | 入口提示 |
| `DLG_CH1_NARR_019` | 教学：可用【倾听】…… | 教学 |
| `DLG_CH1_NARR_021` | 假象：纸房子塌了…… | 假象 |
| `DLG_CH1_NARR_027` | 字幕：三个月后。 | 字幕 |
| `DLG_CH1_NARR_034` | 线索：木板来自一个成年男人…… | 线索 |
| `DLG_CH1_NARR_036` | 第一次"心象异常"提示：白天发现…… | 异常提示 |
| `DLG_CH1_NARR_040` | 线索：老板守着的…… | 线索 |
| `DLG_CH1_NARR_042` | 记忆：你给妈妈做了一只小木凳…… | 记忆 |
| `DLG_CH1_NARR_045` | 共鸣：你忽然懂了小满为什么…… | 共鸣 |
| `DLG_CH1_NARR_048` | 线索：老周年轻时是画画的…… | 线索 |

本轮未迁移、未删除，且均已按第 3 节规则标记 `RuntimeOnly;PendingCanonConfirmation`（如适用）。

---

## 5. Speaker ID 待映射范围

`DialogueRunner.ResolveNodeMood()` 按中文字符串分支，未发现正式 Speaker ID 枚举或映射表。CSV 中 **186 条**保留 `SpeakerIdPending`（185 条对白 + `NPC_XINFANG_DISPLAYNAME`），未虚构正式 ID。

| Key 前缀 | 角色 | Unity 可确认标识 | 正式 Speaker ID | 需运行时映射 |
|---|---|---|---|---|
| `NARR` | 旁白 | 无 | 无 | 否 |
| `PROTAGONIST` | 主角 | `chr_protagonist_*` 立绘 | 无 | 是 |
| `XIAOMAN` | 小满 | `npc_xiaoman`、`chr_xiaoman_*` | 无（仅 NPC 记录 id） | 是 |
| `XIAODENG` | 小灯 | `chr_xiaodeng_*` | 无 | 是 |
| `LIXIAO` | 小李 | 无 | 无 | 是 |
| `LAOZHOU` | 老周 | `npc_laoyi`、`chr_laozhou_*`（ID 与显示名不一致） | 无 | 是 |
| `AYING` | 阿萤 | `chr_aying_neutral` | 无 | 是 |
| `OBSESSIONVINE` | 执念藤 | `chr_boss_neutral`（绑定未确认） | 无 | 是 |
| `LAOBAN` | 老板 | 无 | 无 | 是 |
| `XINFANG` | 小猪「新房」 | 仅台词字符串中的称呼 | 无；仅显示名候选，非说话者 | 否 |

本轮未修改 Unity C# / Prefab / ScriptableObject / NPC 资源。

---

## 6. 剧本与 Unity 尚未同步的差异（CSV 已裁决，运行时未改）

| 项目 | CSV 现状 | Unity 运行时现状 | 同步状态 |
|---|---|---|---|
| 9 条对白 ZH | 已用剧本逐字文本覆写 | 仍为旧文案（见第 1 节） | **待同步，未修改** |
| 小满 4 项 NPC 设定 | 保留剧本定稿 ZH，标记 `RuntimeNpcMismatch=PendingSync` | `npc.csv` 仍为旧设定 | **待同步，未修改** |
| 阿萤手账 Title/Body | 独立 `UI_CODEX_*` Key | 现有 5 个 Codex 资产均不包含该手账 | **待建资产，未修改** |
| 老周 4 项字段 | 保留 `PendingScriptConfirmation` | `npc.csv` 为唯一来源，剧本无对应表 | 待剧本确认 |
| 33 条货架支线 | 保留并标记 `RuntimeOnly` | 仍为运行时独有剧情 | 待正典确认 |
| 图鉴解锁 Toast | 新增 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` | 仍为字符串拼接，未走本地化 Key | **待接入，未修改** |

---

## 7. 其他动态 UI 字符串的待纳入问题

### 7.1 本轮已新增（1 条）
- Key `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` = `解锁新图鉴：`
- 来源：`unity-project/Assets/_Project/Scripts/MRS.Core/UI/CodexUI.cs:227`
- 既有拼接规则：`ToastUI.Show("解锁新图鉴：" + name, 1.8f)`，仅前缀为固定字符串，`name` 来自动态图鉴标题
- 未创建占位符协议；未修改运行时拼接逻辑

### 7.2 仅登记、未新增 Key（待确认属于第一章专用或全局 UI）

| 运行时字符串 | 来源位置 | 待确认问题 |
|---|---|---|
| `对话 / 演出进行中，暂不可查看手账` | `MRS.Core/UI/CodexUI.cs:370` | 全局 Codex UI，非第一章专用 |
| `导出失败，请查看日志` | `MRS.Core/UI/DemoEndScreen.cs:375` | Demo 全局功能 |
| `已导出：你的一生.txt` | `MRS.Core/UI/DemoEndScreen.cs:381` | Demo 全局功能 |
| `专注不足，无法行动` | `MRS.Core/UI/ResonanceUI.cs:528`（另见 `ResonanceManager.cs:147` 带句号版本） | 全局共鸣系统，两处文案不一致 |

### 7.3 既有按键替换规则（无需新占位符）
`MRS.Core/Controls/InputPromptManager.cs:35` 的 `Localize()` 将 `按 E` 按设备替换为 `按 A`（手柄）或 `轻触`（触屏），属于既有运行时规则，本轮未改。

---

## 8. 本轮变更统计

- 修改前：230 条；修改后：**231 条**（+1）
- 修改 ZH + Context：9 条（第 1 节）
- 仅修改 Context（NPC 冲突标记）：4 条（第 2 节）
- 仅追加 Context（运行时独有标记）：86 条（第 3 节）
- 新增 Key：1 条（`UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`）
- 删除 / 改名 / 重排：0 条
- 其余 131 条未涉及条目原样保留
