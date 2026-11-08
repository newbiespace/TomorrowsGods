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
