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
