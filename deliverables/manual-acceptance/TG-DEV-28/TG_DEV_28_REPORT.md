# TG-DEV-28 报告（隔离工作区，非生产仓库）

## 结果
`TG_DEV_28_INPUT_FIX_READY_FOR_MANUAL_ACCEPTANCE`

## 1. 真实缺陷根因
`PlayerCustomizationUI.cs` 的 `ValueChangedCallback → TrySetName → RefreshPreview` 在每次按键时执行 `_nameField.value = Draft.Name`（原第 289 行）。当草稿因中间态拒绝输入（单字母长度<2 / IME 拼音组合 / 退格后不足 2 字）时 `Draft.Name` 不更新，回写随即把用户所见文本撤销：
- I03 英文逐字：首个字母被写回旧值，永远卡在 1 字符。
- I05 Backspace：删到不足 2 字时写回旧值，字符弹回。
- I04 IME：组合中间态被回写打断，候选确认时重复提交 → 中英混合。
纯 UI 事件回写缺陷，不在 `PlayerNameRules`、不在 Input System、不在 GameOpeningController。项目自身 `CollectBadge.cs:141`、`JumpToNodeView.cs:239` 早已用 `SetValueWithoutNotify` 防同类回环，本文件未遵守。

## 2. 受影响源码与行号
- `unity-project/Assets/_Project/Scripts/MRS.Core/UI/PlayerCustomizationUI.cs`：原第 195 行 callback、第 79-84 行 TrySetName、第 280-300 行 RefreshPreview（原第 289 行回写）、第 65-77/148-154 行数据入口。
- `unity-project/Assets/_Project/Tests/Core/PlayerCustomizationEditModeTests.cs`：新增 5 个 TG28 回归测试（第 483-566 行）。
- `PlayerCustomization.cs`（PlayerNameRules/Draft）：**未修改**，规则本身正确。

## 3. 最小修复内容
- 从 `RefreshPreview` 移除每键回写 ` _nameField.value = Draft.Name`。
- 新增 `SyncNameFieldFromDraft()`：仅在 `BindSave / LoadFromSaved / Show` 数据回显入口用 `SetValueWithoutNotify` 同步输入框，避免重入 ValueChangedCallback。
- 共 20 增 1 删（UI）+ 5 个测试。

## 4. 输入事件处理变化
- 用户输入路径：TextField → callback → TrySetName（更新草稿/错误提示）→ RefreshPreview（只更新预览标签，**不再回写输入框**）。
- 数据回显路径：Load/Save/Show → RefreshPreview + SyncNameFieldFromDraft（SetValueWithoutNotify，不触发回调）。
- 不再有其他 KeyDown 拦截或 VisualElement 重建（已核查 PlayerCustomizationUI 无 RegisterCallback<KeyDownEvent>、无中途重建）。

## 5. 原有姓名规则保持情况
`PlayerNameRules`（2–8/16 字符、CJK/拉丁/空格、FormKC 归一化、非法字符拒绝、blockedTerms）与 Save Schema v3 完全未改；最终合法性校验仍在确认阶段 `Draft.TryApplyTo`（第 336 行）。未放宽任何限制，未改存档保护。

## 6. EditMode 测试结果
- 针对性：`MRS.Tests.Core.PlayerCustomizationEditModeTests` 29/29 通过，5 个 TG28 新测试全 Passed（单字母不回退、退格不回退、英文逐字一致、IME 中间态不回退、数据回显无回环）。
- 完整回归门禁：冒烟 PASS；EditMode 306/306；PlayMode 44/44；`SUMMARY: PASS`。
- 均无 `error CS`（日志中 4 条 `abort_threads` 为 Unity 退出噪声）。

## 7. Player 动态测试结果
- 复用唯一隔离工作区 `D:\TGWorkspace\AcceptancePlayer`，未创建新永久目录。
- `TGDev28Player.exe` 构建 Succeeded errors=0 warnings=0，build_identity schema `tg28.build.v1`，修复文件哈希 `bc08e83c...` 正确。
- 两版 `MRS.Core.dll` 哈希不同（13764781→915b3b1c），其余 141 个 DLL 全同 → 修复确已编入新 Player。
- 非图形启动探测 exit 124（存活 35s 未崩溃），`Loaded All Assemblies` 正常，无 Exception/Crash。

## 8. 实际 OS 输入验证等级
本会话无真实桌面，未做 OS_REAL_INPUT。自动化为 UI 层/数据层 EditMode（`INPUT_DIRECT` 等价的逻辑验证），非真实键鼠。真实 I03/I04/I05 待人工验收。证据等级：`INPUT_DIRECT`（逻辑回归）/ 人工项 `NOT_TESTED`。

## 9. 中文 IME 验证状态
EditMode 锁住"IME 组合中间态不被回写打断"这一根因回归（通过）；真实 OS IME 候选/上屏/中英混合仍 `NOT_TESTED`，须用户在 Windows 桌面验证。

## 10. Backspace 验证状态
EditMode 锁住"退格后不足 2 字不被回写撤销"（通过）；真实 OS 退格仍 `NOT_TESTED`。

## 11. 分辨率设置设计核查（只读）
- `docs/10-核心设计/05-主角自定义与开局流程.md`：仅定义姓名/代词/外观与开局流程，无分辨率选择要求。
- `docs/00-交接报告.md:121`：登记"窗口化／多分辨率"主要在单一分辨率验证，极端宽高比未测——属已知待办/验收缺口，非已裁决的 Settings 功能。
- 全仓 docs/BACKLOG/README 未见"分辨率设置菜单/全屏切换"的正式设计条目。
- 结论：当前无分辨率选择功能的设计要求；这是一个设计缺口，建议优先级 P2（随 Options/Settings 系统统一裁决），本轮不新增设置系统。

## 12. Git/PR/merge 状态
- 开工 main `f9c83eb...`；backup tag `backup/2026-12-04`。
- 分支 `fix/name-input-ime-tgdev28`，commit `4d7ec2c8423343de0cf6a5d4330db17102430d54`。
- PR #22（AI 辅助技术审查评论，非人工 Approval），squash 合并成功，合并提交 `4f3aa52f8b1cfe512b942d9418ce64bd41898a6b`。
- 合并后 main = origin/main = `4f3aa52...`，修复与测试已在 main；临时分支（本地+远端）已普通删除；仅 1 worktree；stash@{0} 未动。
- 未提交工具运行产生的未跟踪 `Skins.meta`（Unity 自动生成，非本任务成果）。

## 13. 新旧 Player 版本对应关系
- 旧：`TGDev27Player.exe`（哈希 `ebf71251...`），构建身份 TGDev27Accept/ManualAcceptance，验证前版本，保留未删除。
- 新：`TGDev28Player.exe`，同隔离身份，含姓名输入修复；`MRS.Core.dll` 为唯一变化程序集。
- 两者 exe 壳哈希相同属正常（Unity 启动器），真实差异在 `_Data/Managed`。

## 14. 安全门禁
- 受保护 Addressables 两文件哈希与基准一致；TG-ART 常量 `false` 未变；未动 stash/AGENTS.md/剧情/Save Schema/NPC GUID。
- 未进正式 Editor Play Mode（仅 batchmode 自动化）；未读真实玩家存档（`newbiespace/明日神明` mtime 仍 11-28）；未改全局代理/系统安全；未清理回收站；未创建私人记忆/工作日志。

## 15. 仍需用户人工验收的事项
在真实 Windows 桌面用 `TGDev28Player.exe` 验证：I03 英文逐字符、I04 中文 IME（候选确认/中英混合）、I05 Backspace 删除；并复测 I01/I10/I13 无回归。V01/V02/V03 视觉项仍 NOT_TESTED。按 `操作说明与身份确认.md` 与 `人工验收清单与结果模板.md` 填写并回传。
