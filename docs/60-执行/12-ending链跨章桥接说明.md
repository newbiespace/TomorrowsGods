# 12 · ending 链跨章桥接说明（第 1 章结尾 → 第 2 章开场）

- 调研日期：2026-11-08（路 3 子项 A+B 的 mcp Play c 项暴露）
- 文档化：2026-11-09
- 状态：**结论「有意设计」，本批仅做文档说明**；不改代码、不改配置、不改资产
- 关联：`docs/60-执行/11-切换日布线交付-批次3b-2-lite.md`（巨图长期保留不退役的裁决）、`memory/2026-11-08.md`（调研取证记录）、`CHANGELOG.md` 的 Changed 段
- 触发问题：路 3 子项 A 落地后，`Chapter1Director` 的「自证来源」闭包在 ending 步结束时打印 `Warning`：「声明图 game/dialogue/ch1_intro 与结束图 game/dialogue/ch2_test 不一致，仍按既有降级推进」。该表象易被误判为配置错误。

## 1. 结论

`ch1_to_ch2` 是**有意设计**的章间桥接节点，不是配置错误。ending 步的对话链从 `ch1_intro:f01` 起播，经 `f29` 到 `ch1_to_ch2`，由引擎的跨图 `Jump` 跳入 `game/dialogue/ch2_test` 的第二章开场内容后结束。因此「声明地址 ≠ 结束图地址」是该设计的**必然结果**，不是地址漂移。

## 2. 起播点语义（为什么不能拿 ending 步的地址当结束图）

`ch1.asset` 的 `ending` 步声明 `dialogueGraphAddress: game/dialogue/ch1_intro`（`:245`）与 `dialogueNodeId: f01`（`:244`）。这两个字段只描述「本步从哪张图、哪个节点**起播**」，由 `Chapter1Director.StartDialogue` 传给 `DialogueRunner.StartDialogueAt`。起播之后，对话走向由图内的 `nextNodeId` / `choices` / `jumpToGraphAddress` 决定，章节配置不再介入。`End()` 只清 `_current`、不清 `_currentGraph`（`c595596` 白名单依赖此行为），故 `CurrentGraph.GetAddress()` 在 `onComplete` 时读到的是**最后落点的图**，而非起播图。

因此，对任何含跨图跳转的步骤，「声明地址 == 结束图地址」本来就不成立，二者不可等同。

## 3. 证据链

| # | 证据 | 内容 |
|---|---|---|
| 1 | `Data/CSV/dialogue_ch1.csv:141` | `f29`「—— 第 1 章《小猪的新房》· 完 ——」，`nextNodeId: ch1_to_ch2` |
| 2 | `Data/CSV/dialogue_ch1_jump.csv:2` | `ch1_to_ch2` 旁白「【三个月后，河堤。第 2 章《想飞的狐狸》即将开始……】」，`jumpToAddress: game/dialogue/ch2_test`，`nodeKind: Jump` |
| 3 | `Data/Resources/Dialogue/DialogueGraph_ch1.asset:1871-1882` | 资产内 `ch1_to_ch2` 节点：`jumpToGraphAddress: game/dialogue/ch2_test`、`nodeKind: 1`（Jump）—— CSV 与资产一致，非仅 CSV 意图 |
| 4 | `Data/CSV/dialogue_ch2_test.csv:2` / `:18` | `ch2_a01`「清晨，河堤。塑料网缠着一只狐狸……」（第二章开场）、`ch2_a14`「—— 第 2 章《想飞的狐狸》· A 段 日常 · 完 ——」；`DialogueGraph_ch2_test.asset` 真实存在 |
| 5 | `DialogueRunner.cs` | `NodeKind.Jump`（`:19`）、`IsJumpNode`（`:58`）、`PerformJump`（`:587`）、`MaxJumpChain = 32`（`:196`）、透明跳转 `IsTransparentJump`（`:720`）—— 引擎完整支持跨图跳转与续跳 |
| 6 | `CHANGELOG.md` | `DialogueGraph_ch2_test.asset` 有维护记录（2026-11-06 补回 15 个 `diaryNote`，定性为修复而非新功能） |
| 7 | 无矛盾文档 | 全库 `*.md` 检索「想飞的狐狸 / 第 2 章 / 章间 / 桥接 / ch1_to_ch2 / ch2_test」无相反记载；项目内仅 `MRS.EditorTools/Editor/DialogueGraph/README.md` 为工具文档 |

## 4. 自证来源「降级分支」为何是预期误报

`Chapter1Director.cs:392-420` 的 `onComplete` 闭包把「本步声明的 `dialogueGraphAddress`」与「`runner.CurrentGraph.GetAddress()`」核对，分三支：声明为空（回落默认图）／一致（正常完成）／不一致或解析失败（降级）。三支**一律 `Advance(0)`**，绝不因核对不通过而 `return` —— 这是路 3 子项 A 的裁决红线（ending 步为 `trigger=0` + `hasAsync=true` + 无其它订阅，推进只靠此回调；若因判据 return 会永久停在 ending 且无任何报错）。

对 ending 步，实际读到的是：声明图 `game/dialogue/ch1_intro`（起播点）、结束图 `game/dialogue/ch2_test`（经 `ch1_to_ch2` 跳转后的落点）→ 落入第三支，打印 `Debug.LogWarning`，随后正常推进到 `finale`。

**定性**：这是对合法跨章跳转的 **false-positive（预期误报）**。日志级别 `Warning` 属预期行为，**不是缺陷，也不表示流程异常**。实测（2026-11-08，mcp Play c 项）：ending 步 43 节点跨图走完，最终 `step=finale`、`day=3`、`IsLocked=False`，不卡死。

## 5. 处置边界

- **不改** `ch1.asset`：`ending` 步的 `dialogueGraphAddress` 是起播点，改成 `ch2_test` 会让 `f01`（在 `ch1_intro` 内）无法起播。
- **不改** 对话图 / CSV：删除或改写 `ch1_to_ch2` 会切断章一→章二的桥接。
- **不改** `Chapter1Director.cs`：本批只做文档说明；「让自证来源识别已知桥接目标图以免误报 Warning」属可选增强，需单独裁决。
- `c595596` 的 `s_mainlineGraphAddresses` 白名单**不扩展**：白名单只服务 `OnDialogueEnded`（全局外来事件），与 `onComplete`（自发起回调）判据独立；`ch2_test` 不属于第一章主线链图。

## 6. 子项 C 的取证结论与处置（跨场景陈旧锁的全清语义）

- 日期：2026-11-09（路 3 子项 C 的「前置①」mcp Play 取证，主编辑器 pid 3904）
- 裁决：子项 C **不立项为代码批次**，降级为「确认现状 + 补注释」；`WorldStackDirector` 两处无参 `InputLock.Unlock()` 是**必需行为**，本批零行为改动。

### 6.1 前置① 实测数据（T1 / T2 / T3）

| 项 | 构造 / 观测 |
|---|---|
| 起播 | `NPC_小满.TriggerFromCode()` 起 `s1_01`（`ch1_s1_shop_night`）；对话进行中 `sources=[Dialogue]` / `IsLocked=True` / `s_pendingArrival=False` |
| 切场景 | 运行时 API `SceneManager.LoadScene("FragmentSandbox")` **脚本化构造**（非真实按键层切换，`FragmentSandbox` 在 EditorBuildSettings `enabled:1`）；切前挂 `SceneManager.sceneLoaded` 探针 |
| static 订阅 | 切前 `invocationCount=2`：`WorldStackDirector.OnSceneLoaded static=True` + `AudioManager.OnSceneLoaded static=False`；挂探针后 3 个，退出前摘除复原为 2 个；本次探针触发 **1 次**（`#1 scene=FragmentSandbox mode=Single sourcesAtCallback=[]`） |
| 进场观测 | `FragmentSandbox` / `sources=[]` / `IsLocked=False` / `CurrentNode!=null=False` / `s_pendingArrival=False` / `IsTransitioning=False` |
| **T1** | 反射构造 `[Dialogue, Cutscene]` → 调 `OnSceneLoaded(pending=false)`（原 `:130`）→ `[]`（**全清**） |
| **T2** | 反射构造 `[Dialogue, Cutscene]` → 置 `s_pendingArrival=true` → `:128` 提前 return → 锁**原样保留** `[Dialogue, Cutscene]`（**反证：锁能带过场景边界**） |
| **T3** | 反射构造 `[Dialogue, Cutscene]` → 调 `Start()`（原 `:198`）→ `[]`（**全清**） |
| Console | 2 条 warning 均为预期看门狗行为（`WorldStateDirector:113` 单例去重、`WorldStack:191` 切场景陈旧锁复位）；无 error |
| 存档 | Play 前 `save_0.json 1431B dfb35c…2837d` / `save_auto.json 5759B 7c60aefd…14d4`；Play 中 `save_auto` 被改写为 510B `890267c8…cd04`；退出后从 `TG-play-snapshot-20261109-road3c-pre` **逐字节恢复**，两文件 `match=YES`；收尾 `isPlaying=False / isDirty=False / LayerSandbox / IsLocked=False / pid 3904` |

### 6.2 为什么两处必须「无参全清」而不是 `Unlock(Cutscene)`

1. **锁的来源已经变了**：路 2（`d54bd5b`）收口后，生产代码里 `Lock(...InputLockSource.Dialogue)` 只剩一处 —— `DialogueRunner.cs:340` 的 `StartDialogueAt` 入口。`DialogueRunner` 只有 `Awake`（`:259`），**没有 `OnDisable` / `OnDestroy` 解锁**，只在 `End()`（`:571`）与图解析失败分支（`:354`）`Unlock(Dialogue)`。因此「对话进行中切场景」时，Dialogue 锁会随静态 `InputLock._sources` 活过场景边界。
2. **陈旧锁不只来自 Cutscene**：前置① T2 直接反证 —— 看门狗被 `s_pendingArrival` 跳过时，`[Dialogue, Cutscene]` 两种来源都原样保留；T1 / T3 则证明 `:130` 与 `:198` 各自都能把两种来源全清为 `[]`。
3. **改成按来源清会制造死局**：若这两处换成 `Unlock(InputLockSource.Cutscene)`，残留的 Dialogue 陈旧锁会让**新场景开局即锁输入**（`IsLocked=True`、玩家走不动、无报错），跨场景看门狗形同虚设。
4. **不是误用公共 API**：`InputLock.cs:61-69` 的无参 `Unlock()` 已明确登记三类用途（测试夹具清场 / 跨场景陈旧锁兜底 / 编辑器诊断应急复位）；这两处属第二类，是设计内许可。
5. **`s_pendingArrival=true` 的例外不冲突**：缩小穿越时 `:130` 跳过清场是设计允许（旧实例 `OnDisable` 解锁 + 新实例 `ArriveFade` 重锁），与「非穿越路径必须全清」是同一不变式的两面。

### 6.3 为什么 C 降级为确认项

- 前置② 盘点：全库无参 `InputLock.Unlock()` 共 **11 处** = 3 生产（`WorldStackDirector:130` / `:198`、`MRS.EditorTools/Editor/Diagnostics/DiagnoseMovement.cs:109`）+ 8 测试夹具（`DialogueInputPlayModeTests` 2 / `NpcInteractablePlayModeTests` 3 / `PropInteractablePlayModeTests` 3）。路 X（保留无参 `Unlock()` + 注释）对路 Y（新增 `ClearAll()` 并迁移）：取证已证明现行为正确，路 Y 只改 API 形态、不改语义，收益为零却把改动面扩到诊断工具与 8 处夹具。
- 因此 C 的剩余价值只是把「为什么必须全清」固化下来：`WorldStackDirector.cs` 两处注释 + 本节文档。**不改** `InputLock.cs`、**不改** `:130` / `:198` 的调用本身、**不改** `DiagnoseMovement`、**不改** 8 处夹具、**不改** 任何资产 / 场景 / 生成器 / 测试；编译产物与运行行为完全不变。
- 落地形态：单独一笔 docs/注释类型提交，**不推送**，等 review。

## 7. DialogueTest 切换收口为「不切」（2026-11-09 用户裁决）

- **裁决**：`DialogueTest` 切换收口为**不切**，永久保持巨图 `game/dialogue/ch1_intro` 作输入层回归夹具。`DialogueTest.unity`、`SetupDialogueScene.cs` 与**全部 PlayMode 断言零改动**；本节只登记结论、理由与口径更正，属纯文档变更。
- 既有依据：`docs/60-执行/11-切换日布线交付-批次3b-2-lite.md:11` 总原则「巨图长期保留作历史稿与测试夹具，不追求退役」、`:18` 裁决 ④「DialogueTest 切换 = 不做」、`:98`（10 号文档）「切 `DialogueTest` 会直接影响 PlayMode 开场断言」；`QaSmokeTest.cs:91-92` 的 `WiringExemptScenes` 三项（Sandbox / DialogueTest / FragmentSandbox）保持原样。
  > 更正（2026-11-09）：本节登记时豁免名单为三项。其后 `FragmentSandbox` 自 `4ac57c0` 起改指自己的场景图 `game/dialogue/ch1_c_fragment`，已从 `WiringExemptScenes` 移除（本批，未推送），名单现为 **两项（Sandbox / DialogueTest）**，报告行 `接线豁免场景 3→2`、新增 `接线·FragmentSandbox` 计数。§7「DialogueTest 不切」的结论不受影响 —— 与 `FragmentSandbox` 是否豁免无关。

### 7.1 不切的理由

1. **断言改写面过大**：`DialogueTest.unity:421-422` 是全库唯一 `autoStart: 1`（`startNodeId: a01`），runner 双份接线在 `:322-323`。依赖这道开场白门槛 `WaitUntil(_runner.CurrentNode != null, "开场白没自动出现…")` 的用例共 **10 例 / 3 文件**（门槛分别位于 `DialogueInputPlayModeTests.cs:278` 的共享 helper、`NpcInteractablePlayModeTests.cs:84-85`、`PropInteractablePlayModeTests.cs:117-118`）。其中 8 例硬编码巨图节点 id（`a01`/`a02`/`a03`/`a04b`/`f04`）、2 例还硬编码台词「今天来得早啊。」与提示条「勇气还不足够」；`NpcInteractablePlayModeTests.cs:91-94` 是全 PlayMode 唯一把 `ch1_intro` 写进 `Assert.That` 的用例。换图等于把存量输入层回归整体重写。
2. **与「巨图保留作夹具」直接冲突**：夹具必须绑定某一张图，而 11 号文档 `:11` 已裁定巨图长期保留。切图后要么另建一张专用测试图（新增资产 + 生成器 + 10 例断言 + 门禁分桶），要么把断言迁到别的主线图（语义全变）；两条路都推翻裁决 ④。
3. **收益单薄**：切图的唯一收益是「巨图将来可能物理退役」。但本节 §7.3 已确认巨图必须继续作夹具，该收益实际归零；对面却是 10 例存量回归被重置、中等等级回滚成本。
4. **现状稳定**：现有 PlayMode `17/17`、EditMode `31/31`、门禁 `SUMMARY: PASS`（stamp `20261109-025013`）已覆盖输入层；切换属于无故障驱动的改动。

### 7.2 口径更正：8 例 → 10 例（本节为权威口径）

- 实测（逐文件 `[UnityTest]` grep）：PlayMode 总 **17 例 / 4 文件** = `DayClockPlayModeTests` 7 + `DialogueInputPlayModeTests` 8 + `NpcInteractablePlayModeTests` 1 + `PropInteractablePlayModeTests` 1。
- 依赖 `DialogueTest` 巨图开场白门槛者恰 **10 例 / 3 文件**（`DayClock` 7 例不 `LoadSceneAsync`、零依赖）：`PointerRouting_IsWiredUp_EventSystemAndUiInputModuleExist`、`Space_FirstCompletesTheLine_ThenAdvances`、`DialogueLock_LeavesDialogueKeysAlive_UnderTheSameLock`、`ArrowKeys_MoveTheHighlight_AndWrapAroundAtBothEnds`、`ConfirmKey_PicksTheHighlightedChoice`、`HoldingSpace_FastForwards_AndStopsAtTheFirstChoice`、`Click_OnDialoguePanel_AdvancesTheLine`、`Click_OnLockedChoice_ShakesExplainsAndDoesNotAdvance`（以上 8 例经共享 helper 间接依赖）、`Interact_WithGraphAddressAndBlankStartNode_StartsAtTargetGraphDefaultEntry`、`PropDialogue_LocksMovement_BlocksReInteract_AndReturnsLockOnEnd`。
- 演进：`memory/2026-11-08.md:28-29` 记 15 例 → 新增 Npc 例 16 例 → 新增 Prop 例 17 例；故「8 例」是 11-08 之前的历史基线，现应为 **10 例**，旧文档里的「PlayMode 15 例」应为 **17 例**。
- **本次一并更正为 10 例**：本节起，凡引用「依赖巨图开场白门槛的 PlayMode 断言数」一律以 **10 例 / 3 文件**、PlayMode 总数 **17 例 / 4 文件** 为准。
- 已同步口径的登记位置（**三处原文已在 `8e50cd0` 物理同步为 10 例口径**；下列为同步前原文快照，保留位置与行号备查）：
  - `unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/QA/QaSmokeTest.cs:78-79`：「PlayMode 8 例断言依赖巨图的 a*/f* 节点 id 与原文（裁决 ④「不切换，8 例断言不动」）」。
  - `docs/60-执行/11-切换日布线交付-批次3b-2-lite.md:18`（裁决 ④ 表行）、`:139`（同句含「PlayMode 15 例中 8 例」两个过时数）、`:168`（「8 例断言未动」）。
  - `unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/CsvImporter.cs:177-178`：「DialogueTest 的 8 例断言依赖 a*/f* 命名空间」——**第三处同口径代码注释，易漏**。
  - 旁支（`10 号文档 :62/:98`、`03 号文档 :151`「15/15」、`BACKLOG.md`、`CHANGELOG.md:75`、`memory/*`）属历史阶段记载，按仓库惯例保留原文不改写。
- 边界说明：上列原文分别是既有代码注释与既有交付文档；裁决 3 先在本节确立权威口径，随后三处原文已于提交 `8e50cd0` 物理同步为 10 例口径：`QaSmokeTest.cs:78-79`、`CsvImporter.cs:177-178`、11 号文档 `:18`/`:139`/`:168`（`:139` 的「15 例」一并更正为 17；`:168` 补「等 3 文件」，避免被读成单文件 10 例）。改写仅涉注释与文档文字，零断言、零判据、零运行期改动；本节保留上列同步前快照作变更溯源。

### 7.3 长期影响

- **巨图必须作为测试夹具长期保留**：既然 `DialogueTest` 不切，`DialogueTest.unity:322-323` 与 `SetupDialogueScene.cs:46-47` 继续指向 `DialogueGraph_ch1.asset`，巨图**物理退役不在短期路径上**；「巨图退役」的可行形态收缩为「运行期解引用 + 保留资产作夹具」。
- 与 G3 门禁的耦合：`QaSmokeTest.cs:138` 的「对话图 6 / 巨图 1 / 场景图 4 / 测试图 1」四行分类、`:91-92` 的 `WiringExemptScenes` 三项将长期保持现状；巨图退役评估里的「G3 分类里巨图 1 永远存在」属**已接受成本**，不再是待解决问题。
  > 更正（2026-11-09）：本行记录时的数字已随 C 段落地演进 —— 分类现为 **对话图 8 / 巨图 1 / 场景图 6 / 测试图 1 / 未归类 0**（`ch1_c_fragment` 自动落「场景图」桶，分桶判据未改）；`WiringExemptScenes` 现为**两项**（`FragmentSandbox` 已移出）。「巨图 1 永远存在属已接受成本」这句仍然成立。
- 与 ending 链迁移的关系：ending 链迁移（f01/f29/ch1_to_ch2 新家）**不依赖**本节结论，可独立推进；但即便 ending 步改指新图、巨图运行期入口全部解引用，巨图资产仍须因本节夹具而保留。ending 链迁移已于 2026-11-09 按方案甲完成（`ending` 步改指 `game/dialogue/ch1_ending` / `f01`）；巨图退役评估亦已按「保留资产」前提完成，结论定稿见 `docs/60-执行/14-巨图用途定稿-长期保留.md`（形态 3 保持现状，巨图不再列入退役候选），本节不再留待办。
  > 更正（2026-11-09）：本行原末句为「巨图退役评估须在 ending 链迁移完成后，以『保留资产、仅解引用』为前提重做」，其前置条件已满足且评估已完成，故按 14 号文档口径改写；历史原文保留于此以存溯源。
