# 11 · 切换日布线交付 —— 批次 3b-2-lite（支线独立成图 + 门禁补盲）

- 日期：2026-11-07
- 分支：`feat/P0-switch-b3-2-lite`（从 `2f65560` 切出，备份 tag `backup/2026-11-07-b3-2-lite`）
- 状态：**两笔提交均已完成、均未推送**，等 review。手动 Play 验收由人类执行。
- 规范依据：`docs/90-技术规范/04`（统一寻址）、`docs/60-执行/03-测试与QA规范.md` §4.2（冒烟，本批已同步）、§4.3（本地门禁）
- 前序：`docs/60-执行/10-切换日布线交付-批次3b-1.md`（本文引用其 §5 覆盖边界与 §8 前置清单）

## 1. 总原则与六项裁决

**总原则（2026-11-07 用户裁定）：巨图 `game/dialogue/ch1_intro` 长期保留作历史稿与测试夹具，不追求退役。**

| # | 前置项（见 10 号文档 §8） | 裁决 | 本批落地 |
|---|---|---|---|
| ① | 支线单独成图 | **做** | 笔一：地址 `game/dialogue/ch1_branch`、入口 `br_shelf_01`、`br_*_08` **不加 jump 回汇**（回主线由玩家再次交互触发）；巨图里的 `br_*` 副本**暂不删** |
| ② | 巨图退役 | **不做** | `ch1.asset` 的 ending 地址继续指巨图、`DialogueRunner.cs:201` 默认地址不动、`CodexSeed` 图鉴三节点不动、`DebugConsoleUI` 帮助文案不动 |
| ③ | FragmentSandbox 铺图 | **不做** | 继续吃巨图，场景 diff 为空 |
| ④ | DialogueTest 切换 | **不做** | 永久保留巨图作输入层回归夹具，PlayMode 10 例断言一字未动 |
| ⑤ | 冒烟补场景接线校验 | **做** | 笔二：`QaSmokeTest` 新增四件套接线校验，失败算 **Error（跑红）**；三个保留场景豁免，**规则写进代码注释** |
| ⑥ | 日数推进覆盖 | **做，只测 DayClock** | 笔二：`AdvanceDay` / `CurrentDay` 边界 / `Reset` 共 7 例；`Chapter1Director.s_advancedDays` 去重测试**暂缓** |

裁决 ⑤ 被用户明确为「本批唯一真正提高门禁质量的一项」——① 是内容组织，⑥ 是补存量盲区，只有 ⑤ 改变了门禁能拦住什么。

## 2. 三处偏离原指令（均已在开工时声明或停下请裁）

1. **tag 日期**：指令写 `backup/2026-11-08-b3-2-lite`，同句注明「日期按实际开工日」。实际开工日是 2026-11-07，故命名为 `backup/2026-11-07-b3-2-lite`（→ `2f65560`）。backup tag 总数 12 → **13**。
2. **`CsvImporter.cs:87` 的 extra 实参未摘**：指令 item 8 要求摘掉 branch，item 14 要求不碰巨图资产，两者不可同时满足 —— `ImportDialogue` 是整表覆盖，摘掉 extra 后下次点 `ImportDialogueCh1` 就会静默删掉巨图里 27 个 `br_*` 节点。停下摆证据 + 三个选项后，用户裁**保留 extra 实参不摘**，理由钉进 `CsvImporter.cs` 与 `SetupLayerScene.cs` 两处注释。
3. **DayClock 测试改放 PlayMode**：指令 ⑥ 原写「放 `MRS.Tests.Core`」（EditMode）。一次性探针实测触发停止条件 13（详见 §6），停下汇报后用户裁**改放 PlayMode**。
4. **`GraphBuckets` / `ClassifyGraph` 未改**：指令 item 9 要求「分桶同步改（支线图归场景图桶，总数 5→6）」。实测**无需改** —— 既有兜底口径（非 `_intro`/`_test` 的带地址图 = 场景图）已把支线图正确归桶，笔一门禁直接给出 `对话图 6 / 场景图 4`。按 3a 钉死的边界注释，多余改动只会引入 `KeyNotFoundException` 风险，故两处一字未动。

## 3. 笔一：支线独立成图（提交 `8520e6a`）

**改动面 7 个路径**：`CsvImporter.cs`、新资产 `DialogueGraph_ch1_branch.asset` + `.meta`、`SetupLayerScene.cs`、`LayerSandbox.unity`、`CHANGELOG.md`、`memory/2026-11-07.md`。

- **新导入入口**：`CsvImporter.ImportDialogueCh1Branch`，菜单「MRS/工具/从 CSV 导入对话图（ch1 支线）」，薄封装惯例照 `ImportDialogueCh1S1ShopNight`。源 CSV 沿用既有 `dialogue_ch1_branch.csv`（**未新建 CSV**，它本来就是独立文件，只是此前被 extra 合并进巨图）。
- **新资产**：guid `d1e0af5c2b482284794608dae6907e53`、`graphAddress: game/dialogue/ch1_branch`、`defaultStartNodeId: br_shelf_01`、27 个节点（货架 / 木工 / 油漆各 9 句）。Unity 以 LF 回写，已规整为 CRLF 371 行 / bareLF 0。
- **接线同步**：`SetupLayerScene` 的 `IntroGraphAddress` 常量 → `BranchGraphAddress`（`BuildProp` 窗台吃它，`startNodeId: br_shelf_01` 不动）；`LayerSandbox.unity:1814` **定向改一行** `ch1_intro → ch1_branch`。**未重跑整场景生成器**（那会重写全部 fileID，diff 不可核对），CRLF 5694 行不变。全仓已无 `IntroGraphAddress` 引用。
- **并存关系**：同一批 `br_*` 节点因此存在于两张图 —— 地址不同、节点 id 按图隔离、运行期各走各的。**支线图是运行期真源**（改内容改这份 CSV 后重跑新菜单），巨图那份是历史稿。

### 3.1 自包含性双重取证（停止条件 11 未触发）

- 无头导入 `IMPORT_EXIT=0`；`Logs/b32_import_branch.log:447`「跨文件链接校验：`dialogue_ch1_branch` 26 节点，跨文件引用 **0** 处，无断链、无碰撞」；`:460`「对话图导入完成：27 个节点，无断链」。
- **不靠导入器自证**：另用 perl 独立审计源 CSV —— 12 列 33 行、27 个唯一 id 全为 `br_*`、跨命名空间引用 **0** 处。

### 3.2 窗台仍可播的静态证据链

`PropInteractable.OnInteract`（`:47-100`）见 `startNodeId` 非空即 `target.StartDialogueAt(graphAddress非空?graphAddress:null, startNodeId)` → 场景 `:1813 br_shelf_01` + `:1814 game/dialogue/ch1_branch` → `DialogueRunner.ResolveGraph`（`:624-650`）索引未命中则走 `AssetProvider.Instance.LoadAsset` 兜底（`:640-647`），新资产在 `Data/Resources/Dialogue/` 且 `AssetAddress` 有值 → 可解析 → 目标图 27 个 id 里确有 `br_shelf_01`。`graphLibrary: []` 保持空（依据同 10 号文档 §4）。

**笔二起这条链由门禁自动校验**，不再只是纸面推演（见 §5）。

## 4. 笔二：门禁补盲（提交见 §7）

### 4.1 `QaSmokeTest` 场景对话接线校验

四个脚本 GUID 常量由 `AssetDatabase.AssetPathToGUID` 现取（不硬编码：脚本搬家时 guid 不变而路径变，硬编码会在搬家那天静默失配；`Contains("")` 恒真更糟，故 `IsScript` 带 `guid.Length > 0` 守卫）：`DialogueRunner` / `NpcInteractable` / `DialogueUI` / `PropInteractable`。

`CheckSceneAnchors` 改收 `CheckDialogueGraphs` 返回的 `byAddress`，并补一份 guid 索引；每场景的 YAML 块**一次收全**再查（runner 可能排在消费者之后 —— LayerSandbox 就是 UI:250 → Prop:1813 → NPC:1929 → runner:3616，边扫边查会漏掉回落地址）。`YamlBlock` 因此新增 `FileId`，报错能直接给出 fileID。

判据（**全部 Error，不降级 Warning**）：

| 对象 | 校验 | 依据 |
|---|---|---|
| runner | `graphAddress` 非空则必须存在于图库 | `Awake:265-269` 解析失败**静默**沿用 `graph` 引用，一行错都不打 |
| runner | `graph` 直接引用的 guid 必须是图库里的图 | 同上 |
| runner | 两者都填时**必须指向同一张图** | 3b-1 手工双改地址 + guid 就是为了消灭这条静默回落，本批把它变成判据 |
| runner | 两者皆无 → Error | 任何 `StartDialogue` 都会立即结束 |
| 消费者 | 实际会吃的那张图必须可解析 | 自己的 `graphAddress` 非空则用它，否则回落 runner（`DialogueUI` 无地址字段，永远走回落） |
| 消费者 | `startNodeId` 必须存在于该图 | 运行期 `GoTo` 只打一行警告就静默 `End()`，玩家侧表现为「按了没反应」 |
| 消费者 | 留空但找不到可回落的 runner → Error | 显式引用为空/指向不存在 fileID，且 `autoFindRunner: 0` 或场景里有多个 runner |

**合法留空不算错**（照运行期语义逐条对齐）：调查物 `startNodeId` 空 = 纯调查文本（`PropInteractable.OnInteract` 的 else 分支）；`DialogueUI` 空 = `autoStart` 条件不成立（`:256`）；NPC 空 = 取 `CurrentGraph.GetDefaultStartNodeId()`（`NpcInteractable.cs:54-56`），此时要求该图确有默认入口。

### 4.2 三个保留场景的豁免实现方式

`private static readonly HashSet<string> WiringExemptScenes = { "Sandbox", "DialogueTest", "FragmentSandbox" }`，**按场景名精确匹配，不是前缀/通配**。规则连同理由写在该字段的 XML 注释里（裁决 ④ 回归夹具 / 不进 Demo 包 / 尚无自己的场景图），并钉死两条边界：**新场景默认不豁免**；**加名单必须有明确裁决，不能因为「它现在跑红了」就顺手加进来**。

豁免**只跳过接线校验**，SkinAnchor / SceneAnchor 那套照常跑，锚点计数与既有判据一字不变。报告里记 `接线·{名}：0` 并计入 `接线豁免场景`，所以「名单真的生效了」在报告上看得见，不是靠猜。

**豁免有效性已用反向对照证明**（§5.2）：往 `Sandbox` 的 runner 注入一个不存在的地址，冒烟**零报错**；同一轮往非豁免的 LayerSandbox 注入同类错误，立刻跑红。若名单失效，前者必然一起红。

### 4.3 DayClock 测试（PlayMode，7 例）

`Tests/PlayMode/DayClockPlayModeTests.cs`，程序集 `MRS.Tests.PlayMode`（已引用 `MRS.Core`、无 `includePlatforms` 限制，**asmdef 未改**）。

| 用例 | 覆盖点 |
|---|---|
| `CurrentDay_FreshSave_IsDayOne` | `gameDay=0` → 第 1 天 |
| `CurrentDay_NegativeValue_ClampsToOne` | 脏档负数 → 钳到 1（`DayClock.cs:27`） |
| `AdvanceDay_FromFreshSave_LandsOnDayTwo` | `gameDay=0` 基准按 1 算，推进一次落 **2** 而非 1（`:37`） |
| `AdvanceDay_ByN_AddsExactlyN` | `5 + 3 = 8`，`by` 参数真的生效 |
| `AdvanceDay_NonPositive_IsNoOp` | `by=0` / `by=-3` 原样返回，不许倒流（`:34`） |
| `AdvanceDay_TwiceFromNewSave_ReachesDayThree` | 1 → 2 → 3，即第一章 `reflectia` + `ending` 各推进一次的人工 Play 断言 |
| `Reset_ReturnsToDayOne` | `Reset()` → `gameDay=1`（`:45`） |

**存档安全（两条写盘路径都掐掉）**：① `autoSaveInterval` 反射置 0 —— `Update` 首行即 `if (autoSaveInterval <= 0f) return`（`SaveSystem.cs:242`），PlayMode 下 Update 真的跑，不掐就是 120 秒后覆盖开发机真实的 `save_auto.json`；反射找不到该字段就**失败**而不是跳过。② `WorldStateDirector.SaveRequest` 置 null —— `Awake:232` 把 `AutoSave` 挂在了它上面，场景里任何世界状态变动都能触发写盘。`SaveSystem` 只在 `Save`/`AutoSave` 里写盘，`OnDestroy` 不写。

**实测取证**：跑批前后对真实存档做 md5 对照 —— `save_0.json` `43b7540c…`、`save_auto.json` `fc591c93…` **两枚均 OK**，mtime 仍是 2026-11-01，未被触碰。

**覆盖边界**：这里只测 `DayClock` 纯逻辑；「进入某阶段才推进、同阶段只推进一次」由 `Chapter1Director.s_advancedDays` 决定，按裁决 ⑥ **暂缓**。

## 5. 门禁实测

### 5.1 两笔各自跑一次完整链

笔二跑了两轮：先在本轮改动上跑一次（stamp `190525`），做完 §5.2 反向对照、还原场景后**再在待提交的树上跑一次**（stamp `190757`，下表即此轮，为权威证据）。两轮计数与判定完全一致。

| 项 | 笔一（stamp `20261107-185208`） | 笔二（stamp `20261107-190757`，还原后终轮） |
|---|---|---|
| G1 `error CS`（smoke / edit / play 三份日志） | 0 / 0 / 0 | 0 / 0 / 0 |
| G3 报告时间 | 18:52:24 | 19:08:09 |
| G3 对话图总数 | **6**（5 → 6） | 6 |
| G3 分类四行 | 巨图 1 / 场景图 **4**（3 → 4）/ 测试图 1 / 未归类 0 | 同左 |
| G3 接线行 | 无（笔二才加） | `接线豁免场景：3`；`接线·LayerSandbox：4`；其余三场景各 0 |
| G3 错误 / 警告 / SUMMARY | 0 / 0 / **PASS** | 0 / 0 / **PASS** |
| EditMode | **31/31**，duration `1.6247239s` | **31/31**，duration `0.2338675s` |
| PlayMode | **8/8**，duration `7.5055541s` | **15/15**（8 → 15），duration `6.9406753s` |
| 退出码 | 三步各 0，`GATE_EXIT=0` | 三步各 0，`GATE_EXIT=0` |

报告与控制台另存为耐久证据（同日同名报告会被后续跑覆盖，这是 3b-1 踩过的坑）：`Logs/QA_Smoke_b32_c1.md`、`Logs/QA_Smoke_b32_c2.md`（首轮）、`Logs/QA_Smoke_b32_c2_final.md`（终轮）、`Logs/b32_gate_c1.log`、`Logs/b32_gate_c2.log`、`Logs/b32_gate_c2_final.log`。`unity-project/Logs/` 在 `.gitignore` 里，不入库。

### 5.2 反向对照：证明新判据真能跑红、豁免真能豁免

只跑 `-Only smoke`，同时注入两处故障（两文件注入前均已提交且 diff 为空）：

- `LayerSandbox.unity:1814`（**非豁免**）→ `game/dialogue/zz_bogus_negative_control`
- `Sandbox.unity:1495`（**豁免**）→ `game/dialogue/zz_bogus_exempt_control`

结果（`Logs/QA_Smoke_b32_negctl.md`，19:07:30）：**错误恰 1 条**，原文

> ❌ `Assets/_Project/Scenes/LayerSandbox.unity PropInteractable「便利店窗台」（fileID 889115077）: graphAddress「game/dialogue/zz_bogus_negative_control」不存在于图库`

`SUMMARY: FAIL`、`NEG_CONTROL_EXIT=1`；**Sandbox 那条注入零报错** → 豁免名单确实生效（停止条件 12 未触发：三个保留场景既没被误报，名单也不是装饰）。报错带中文名与 fileID，可直接定位。

对照跑完立即 `git checkout --` 还原两个场景，核验 `Scenes/` diff 为空、`zz_bogus` 计数 0、`:1814` 与 `:1495` 回到原值，再在还原后的树上重跑一次完整链。

### 5.3 覆盖边界（诚实标注）

1. 接线校验是**静态文本扫描**，证明「地址/节点/引用在数据上对得上」，不证明运行期手感与画面 —— 后者仍属人工 Play。
2. PlayMode 17 例中 10 例仍跑未触碰的 `DialogueTest`（走巨图），只说明没打破存量；新增 7 例只覆盖 `DayClock`，**不覆盖 LayerSandbox 的新接线**。
3. `Chapter1Director.s_advancedDays` 去重仍零覆盖（裁决 ⑥ 暂缓）→「一天内跳 2 天」这类缺陷仍需人工验。
4. 三个保留场景的接线**不受校验**（裁决豁免），它们的正确性继续靠人工回归对照。

## 6. 停止条件 13 的探针取证（DayClock 为什么不在 EditMode）

`DayClock` 三个成员全走 `SaveSystem.Instance`，而 `Instance` 只在 **private `Awake()`** 里赋值（`SaveSystem.cs:223-226`，`{ get; private set; }`）。一次性探针（临时 `Tests/Core/ZzProbeSaveInstance.cs`，取证后已删）实测：

```
[PROBE] before: Instance==null? True
[PROBE] after AddComponent: Instance==ss? False; Instance==null? True; ss.Current==null? False
[PROBE] DayClock.CurrentDay before = 1
[PROBE] after AdvanceDay(): DayClock.CurrentDay = 1; ss.Current.gameDay = 0
[PROBE] after AdvanceDay(0)/(-3): ss.Current.gameDay = 0
[PROBE] after Reset(): ss.Current.gameDay = 0; DayClock.CurrentDay = 1
[PROBE] VERDICT: EditMode 可测真逻辑 = False
```

即 EditMode 下 `AddComponent<SaveSystem>()` **不触发 Awake** → `Instance` 恒 null → `AdvanceDay`/`Reset` 全是 no-op、`CurrentDay` 恒 1。在 EditMode 写断言只会得到「绿但什么都没测到」。证据留在 `unity-project/Logs/probe_dayclock.log:542-854` 与同名 xml。据此停下汇报，用户裁**改放 PlayMode**（PlayMode 下 Awake 自然运行，`Ready()` 里还断言 `Instance == 本用例自建实例`，确保测的不是别人的存档）。

## 7. 两笔分工与回滚

- **笔一 `8520e6a`** `feat(3b-2-lite)：支线独立成图，窗台改指 ch1_branch（巨图 br_* 副本保留）` —— 7 文件，+449/−12。回滚：`git revert 8520e6a`，窗台回到指巨图（巨图副本一直在，故回滚后支线仍可播）。
- **笔二** `feat(3b-2-lite)：冒烟补场景接线校验 + DayClock PlayMode 覆盖` —— 回滚：`git revert <笔二>`，门禁回到「不校验场景接线」的旧盲区，**不影响笔一的运行期接线**。
- 两笔互不依赖：笔二只加校验与测试，不改任何运行期代码；笔一只改数据与编辑器工具。回滚任一笔都不需要动另一笔。
- 推送记录按裁决并入笔一的 memory 追加（「b01da8c → 2f65560 推送完成、分支已删、12 枚 tag 未动」），**未单独造登记提交**。

## 8. 未触碰清单（本批 diff 为空，已逐路径核验）

`DialogueGraph_ch1.asset`（巨图）、`Data/Resources/Chapter/ch1.asset`、`Sandbox.unity`、`DialogueTest.unity`、`FragmentSandbox.unity`、`DialogueRunner.cs`（含 `:201` 默认地址）、`DialogueUI.cs`（未加字段）、`CodexSeed.cs`、`DebugConsoleUI`、`tools/ci-local-gate.ps1`（BOM `EF BB BF` 完好）、`GraphBuckets` / `ClassifyGraph`（口径未改）、三份场景图 CSV 与其资产、`MRS.Tests.PlayMode.asmdef`、`DialogueInputPlayModeTests.cs` 等 3 文件（依赖开场白门槛的 10 例断言未动，见 12 号文档 §7.2）。

## 9. 只读发现（本批未处理，登记给后续）

1. `PropInteractable.cs:33-34` / `:38` 的 Tooltip 仍写「支线 `br_xxx` 与主图共用一张图」「留空可触发 `br_xxx`」—— 自笔一起过时。属声明范围外的文案，未改。
2. `NpcInteractable.cs:54-56`：`startNodeId` 留空时取的是 `target.CurrentGraph` 的默认入口，**而不是** `graphAddress` 指定那张图的默认入口。若将来出现「填了跨章地址 + 留空节点 id」的 NPC，入口 id 会取自 runner 当前图、却在新图里查找 —— 潜在错配。今天四场景无此组合（NPC 的 `startNodeId` 均非空），本批未改运行期代码，仅登记。
