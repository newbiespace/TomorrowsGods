# TG-CH01-L10N-22｜阿萤手册剧情解锁端到端验证报告

基线：`main` / `d41e5bd6277c85e0b4e0220fdec4365b6815b809`，暂存区空，`origin/main...main` = `0 7`。本轮未执行任何 Git 提交或远程操作。

**最终状态：AYING_CODEX_E2E_PASS**（集成覆盖范围：真实剧情链 + 真实 UI 组件事件链 + 正式存档恢复，均在 PlayMode batchmode 完成；**实际屏幕观感 GUI_VISUAL_NOT_VERIFIED**，见 §6）

---

## 1. 使用的正式剧情图与测试入口

- 剧情图：`Resources/Dialogue/DialogueGraph_ch1.asset`（地址 `game/dialogue/ch1_intro`——与 `DialogueRunner` 生产默认地址一致）。
- 加载路径：测试内 `AddComponent<DialogueRunner>()` → `Awake` → `AssetProvider.Instance.LoadAsset<DialogueGraph>("game/dialogue/ch1_intro")`——**生产默认链路**，测试未注入任何替代图。
- 推进接口：`StartDialogueAt(address, "f10")` → `Advance()` / `Choose(0)`（f12 唯一选项）逐帧推进；f13 证据采集后经 `GoTo("__e2e_stop__")` 走生产 `End()` 路径归还输入锁。未直接调用 `UnlockCodex` 跳过剧情事件（用例 2 的直接调用仅作幂等对照）。
- 新增测试：`Tests/PlayMode/AyingCodexE2EPlayModeTests.cs`（2 个用例）。

## 2. f10–f13 实际推进证据

用例 1（`E2E_StoryF10ToF13_UnlockToastAndCodexDisplay`，PASS）：

- `OnNodeChanged` 实录节点序列包含 `f10 → f11 → f12 → f13 → f14` 且相对次序成立（断言各节点 IndexOf 严格递增）。
- f12 选项 `Choose(0)` 后进入 f13；`f13.collectCodexId = codex_note_animal_2` 由剧情链真实消费（非测试注入）。
- 奖励路径不受影响：`save.knowledge` 由基线 +1（f12 选项 `rewardDimension=knowledge, amount=1`）。
- 对白、跳转、条件与演出状态零改动（本轮未修改任何剧情资产）。

## 3. 解锁 API 调用与事件触发结果

- `OnCodexUnlocked` 在进入 f13 的同一同步链上触发**恰好一次**，参数 `codex_note_animal_2`。
- 全程无其他图鉴条目被解锁：`SaveData.unlockedCodex` 全程恰为 `[codex_note_animal_2]` 一条。
- 无重复写入、无分支/奖励/任务推进变化。

## 4. Toast 文本及 UI 事件验证结果

三层验证区分（§四.C 要求）：

| 层级 | 结果 | 证据 |
|---|---|---|
| 文本拼接 | PASS | `CodexUI.BuildCodexUnlockToast(LocalizedTitle(e))` 断言（既有 EditMode 覆盖 + 本轮链路复证） |
| 真实 UI 组件收到事件 | PASS | 在 `OnCodexUnlocked` 同步链内直接读取 `ToastUI.Instance` 真实组件：`_label.text == "解锁新图鉴：手账·动物｜家猪的感官"`、`_box.style.display == Flex`、`_remaining ≈ 1.8`（≥1.7 断言通过）——CodexUI 经 `FindFirstObjectByType` 真实订阅（`_subscribedRunner == true` 断言） |
| 实际屏幕可见 | **GUI_VISUAL_NOT_VERIFIED** | batchmode 无渲染窗口，不做视觉断言 |

- Toast 前缀 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` 命中 String Table（「解锁新图鉴：」）；时长保持既有 `1.8f`；未改变其他 Toast。

## 5. CodexLibrary 与 CodexUI 显示结果

- `CodexLibrary.Reload()`（生产刷新路径）从正式 Resources 扫描发现 6 条、id 唯一（含新增 1 条与既有 5 条）。
- `CodexUI.Open()` → 反射调用生产 `SetTab(Note)` / `SetPage(动物分区)`：
  - 手账页真实渲染 `LocalizedTitle` → 「手账·动物｜家猪的感官」（DOM Label 断言）；
  - 正文 `LocalizedBody` 逐字命中定稿 §72 原文；
  - 目录进度标签 `1 / 2 已解锁`——证明动物分区同时计入既有 `codex_note_animal_1`（未解锁，占位渲染）与新条目，**既有 5 个 CodexEntry 收集进度结构不受影响**；
  - 解锁条目不显示 NPC 名称（Note 类 npcId/npcName 为空）。
- 缺失/空 Key 回退与初始化未就绪回退：本轮未改 `L.cs`/`CodexUI.cs`，由既有 EditMode 回归断言覆盖（43/43 含全部回退用例）。

## 6. SaveSystem 保存、恢复结果

用例 2（`E2E_SaveReload_RepeatStoryTrigger_IsIdempotent`，PASS）：

1. 真实剧情链进入 f13 → 解锁事件 1 次 → `Save(MaxSlots-1)`（默认槽位 2）返回 true，文件含该条目。
2. 清空运行时 `unlockedCodex` → `Load(slot)` 返回 true → 恢复后仍为 `[codex_note_animal_2]`。
3. 图鉴条目仍可读（用例 1 证明读取链与存档无关、仅依赖库+解锁列表）。

**不覆盖真实存档**：SetUp 备份 `save_2.json` / `save_auto.json`，TearDown 还原（测试前不存在则删除）。实测：`save_2.json` 已按「测试前不存在」清除；既有 `save_0.json` 未被触碰；无「恢复失败」告警。SaveData 序列化结构零改动。

## 7. 重复触发及幂等性结果

- 读档恢复后再次 `StartDialogueAt(addr, "f13")`（同一剧情事件重入）：事件**不再**广播（fired 仍为 1）、存档无重复条目。
- 直接 `UnlockCodex(id)` 返回 false（幂等对照）。
- 无重复 Toast（Toast 仅在首次解锁事件链上触发一次）、无重复奖励。

## 8. 原有五个 Codex 资产回归情况

- 文件级：本轮零修改（`git status` 仅新增测试文件）。
- 行为级：EditMode 43/43（含 5 资产发现/内容逐字/Toast 组合等既有断言）与 PlayMode 37/37 全量通过；动物分区 `1 / 2 已解锁` 证明既有条目的收集进度照常呈现。

## 9. Unity 编译、EditMode、PlayMode 测试数量与结果

| 通道 | 结果 |
|---|---|
| Unity 编译（batchmode，正式通道） | PASS，exit 0，`error CS` 0（首轮 1 次编译失败：测试代码自身 `_toast` 残留引用 + 缺 using，修正测试代码后通过；未触碰生产代码） |
| EditMode 全量 | **43/43 PASS**（与 L10N-20 持平，无回归） |
| PlayMode 全量 | **37/37 PASS**（原 35 + 新 2；DialogueInput 两个鼠标点击用例无污染——新夹具未加载场景、TearDown 全量恢复） |
| Console Error | 三份日志（l10n22_compile2 / edit / play）`[Error]`/`error CS`/`Compilation failed` 均为 0 |

## 10. GUI 可视化验证状态

- **GUI_VISUAL_NOT_VERIFIED**：batchmode 无渲染窗口，实际屏幕像素观感（Toast 淡入淡出动画、手账排版）未验证。
- 已验证到的层级：真实 ToastUI/CodexUI 组件收到事件并写入正确文本与样式状态（Flex / 1.8s）。
- 如需补足：在有显示器的 Unity Editor 中人工 Play，从 f10 推进到 f13 观察解锁提示与手账页（约 2 分钟）。

## 11. 新增文件清单与 Git 状态

新增（2）：
- `unity-project/Assets/_Project/Tests/PlayMode/AyingCodexE2EPlayModeTests.cs`
- `unity-project/Assets/_Project/Tests/PlayMode/AyingCodexE2EPlayModeTests.cs.meta`（GUID `cd34fb56ba654cc7918a4862810a0079`）

新增报告：`deliverables/ch01-localization/AYING_CODEX_E2E_REPORT.md`（本文件）。

零修改：剧情图、Codex 资产（全部 6 个）、String Table、全部生产代码、既有测试、定稿剧本、源表与冲突记录。测试内 `PanelSettings` 为运行时创建（asmdef overrideReferences 未引用 UnityEditor.dll，且 Resources 无 PanelSettings；与 SetupDialogueScene 降级路径同做法，仅读文本值不依赖主题渲染），TearDown 销毁。

Git：HEAD 仍为 `d41e5bd`；暂存区空；`origin/main...main` = `0 7`；未执行 add/commit/push/pull/fetch/reset/clean/stash。

## 12. 受保护文件哈希

- `tools/guard-public-memory-readonly.ps1`：`286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`（未变、未提交、未暂存）
- `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md`：`3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1`（未变、未提交、未暂存）

## 13. 尚未验证的事项与实际阻塞原因

| 事项 | 状态 | 原因 |
|---|---|---|
| 实际屏幕观感（Toast 动画、手账排版像素级） | NOT_VERIFIED | batchmode 无渲染窗口（GUI_VISUAL_NOT_VERIFIED，§6/§10） |
| 隔离初始化未就绪回退探针 | 沿用 L10N-16 45/45 证据 | 本轮未改回退路径，回归由既有 EditMode 用例覆盖 |
| f29→ch1_to_ch2 跨章跳转 | 不在本轮范围 | 属第二章接线，本轮于 f14 后即经生产 End 路径收束 |

无生产逻辑缺陷发现，无待修复项。
