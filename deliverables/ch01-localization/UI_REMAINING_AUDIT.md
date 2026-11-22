# TG-CH01-L10N-16｜剩余 UI 候选归属与接入审计报告

基线：`main` / `c946a99db2c0a1108b43476a44695a6bec6cb594`，暂存区空；String Table 接入前 20 Key。
方法：逐条核对 `LocalizationSource.csv`、`CONTENT_CONFLICTS.md`、`docs/80-体验设计/02-音频与本地化规范.md`、第一章运行时 UI 调用链；对 12 条剧本文本在 `MRS.Core` 脚本与 `Data` / `Scenes`（含 YAML `\uXXXX` 解码）做定向精确匹配，并枚举 `ToastUI.Show` / `QuestTrackerUI.SetObjective` / 日记写入的全部调用点。未做全工程无范围搜索，未重新提取剧本。

分类口径：A=已实现且玩家可见但未本地化；B=仅剧本/设计，无运行时调用点；C=属于全局 UI；D=Demo 未实现；E=内容或映射存在争议。

## 1. 13 条逐项结果

| # | Key | ZH | SourceAsset | Context | 分类 | 实际运行时调用点 | 本轮接入 | 不接入原因 |
|---|---|---|---|---|---|---|---|---|
| 1 | UI_CH1_RESULT_CHAPTER_NAME | 第 1 章 · 小猪的新房 | `unity-project/Assets/_Project/Data/Resources/Chapter/ch1.asset` | `CH1;ch1.asset;field=displayName;stepId=;type=name;玩家可见` | B | 无。仅 `ch1.asset:16` 的 `displayName` 字段与 `ChapterSequenceConfig.cs:168` 默认值、`SetupChapterSequence.cs:128` 编辑器赋值；`MRS.Core` 无任何消费者 | 否 | 字段存在但不显示；接入需要新建 UI 功能，超出授权 |
| 2 | UI_CH1_HINT_CLUE | 获得线索：木板来自一个成年男人；钉得很密，是不想散开 | `docs/50-剧本/01-第1章完整剧本-小猪的新房.md` | `CH1;line=103;type=线索提示;玩家可见;非内部设计备注` | E | 无该文本的 UI 调用点；近似内容为旁白节点 `a16`/`s2_09`（`DLG_CH1_NARR_002`/`034`），文本不同且标记 `RuntimeOnly;PendingCanonConfirmation` | 否 | `CONTENT_CONFLICTS.md` §4 已登记 UI 标签式旁白迁移待裁决；新建 `UI_CH1_*` 会与既有 `DLG_CH1_NARR_*` 形成并行 Key |
| 3 | UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE | 图鉴·小满：表面愿望 已解锁 | 同上 | `CH1;line=104;type=图鉴解锁 Toast;玩家可见;非内部设计备注` | C | 无该具体文本的实际调用点。真实路径是全局 `CodexUI.OnCodexUnlocked`（`CodexUI.cs:231`），且已于 L10N-14 通过 `L.Get("UI_CH1_TOAST_CODEX_UNLOCK_PREFIX", …) + name` 本地化 | 否 | 图鉴解锁 Toast 属全局 Codex UI；具体「小满·表面愿望」文案未在运行时出现，新增章节专属 Key 会造成重复且需全局命名规则裁决 |
| 4 | UI_CH1_HINT_ANOMALY | 异常提示：纸板屋上有一层极淡的、不属于这个世界的东西——像水汽在冷玻璃上凝结 | 同上 | `CH1;line=110;type=心象异常提示;玩家可见;非内部设计备注` | E | 无该文本的 UI 调用点；近似旁白节点 `a22`/`s2_15`（`DLG_CH1_NARR_003`/`036`），文本不同且 `RuntimeOnly;PendingCanonConfirmation` | 否 | 同 #2，映射迁移与正典归属未裁决 |
| 5 | UI_CH1_TUTORIAL_001 | 教学：入睡 → 灵魂离体。镜头拉出身体，向上穿过天花板。 | 同上 | `CH1;line=144;type=教学提示;玩家可见;非内部设计备注` | B | 无。脚本方括号演出提示；运行时无教学提示 UI 调用点 | 否 | 接入需新建教学 UI，超出授权 |
| 6 | UI_CH1_TUTORIAL_002 | 教学：心尘（Dust）机制首次提示 — 顶部出现月相图标 | 同上 | `CH1;line=145;type=教学提示;玩家可见;非内部设计备注` | B | 无该教学文案调用点。运行时的 `DustMeterUI` / `DialogueUI` 只有全局 HUD 标签「心尘」，无首次提示文本 | 否 | 只存在全局 HUD 标签；新建教学文案属新功能 |
| 7 | UI_CH1_TUTORIAL_003 | 教学：映界导航。玩家用现实的记忆走路——篱笆还在，坡度还在，只是全都换了一层。 | 同上 | `CH1;line=152;type=教学提示;玩家可见;非内部设计备注` | B | 无。剧本括注式演出说明，运行时无对应 UI | 否 | 接入需新建教学 UI |
| 8 | UI_CH1_HINT_FRAGMENT_ENTRY | 碎片入口发现：储蓄罐（投影边缘的圆形轮廓） | 同上 | `CH1;line=160;type=碎片入口提示;玩家可见;非内部设计备注` | E | 无该文本的 UI 调用点；近似旁白 `b15`（`DLG_CH1_NARR_011`）文本不同且 `RuntimeOnly;PendingCanonConfirmation`。`LockedFragmentHint.cs` 运行时提示为另一文案「这里有什么东西在发光……」 | 否 | §4 分类候选，映射迁移未裁决；替换会改变既有提示文案 |
| 9 | UI_CH1_TUTORIAL_004 | 教学：碎片世界结构提示 — 冻结态的灰调、无居民、事件在循环 | 同上 | `CH1;line=176;type=教学提示;玩家可见;非内部设计备注` | B | 无。运行时碎片灰盒场景存在，但未显示该教学文本 | 否 | 接入需新建教学 UI |
| 10 | UI_CH1_TOAST_RELATION_UNLOCK | 解锁：周有山·"点头" 好感 | 同上 | `CH1;line=127;type=好感解锁 Toast;玩家可见;非内部设计备注` | C | 无运行时 Toast。全部 `ToastUI.Show` 调用点（8 处）已枚举，无好感解锁；`Resonance` 仅有数值描述 | 否 | 属全局关系系统通知，未实现；需全局 UI 命名规则，不能硬编码 `UI_CH1_*` |
| 11 | UI_CH1_DIARY_LAOZHOU | 日记：老周说，有些人要先学会等。 | 同上 | `CH1;line=127;type=日记新增;玩家可见;非内部设计备注` | E | 非 UI 常量调用点。日记经 `DialogueRunner.AppendDiary` 写入 CSV 的 `diaryNote`；`dialogue_ch1.csv` 中 `a06`/`a35`/`a36` 及 s1 备用节点存在标点不同的近似文本（如「老周说，有些人，要先学会等。」） | 否 | 多节点映射且标点不一致；修改 CSV / 日记逻辑受本轮保护范围禁止 |
| 12 | UI_CH1_TOAST_CODEX_GAIN | 科普手账 +1 · 动物 | 同上 | `CH1;line=313;type=手账获取 Toast;玩家可见;非内部设计备注` | C | 无该具体文本的调用点；实际走 #3 的全局图鉴解锁 Toast（通用前缀已本地化，`name` 来自图鉴资产） | 否 | 全局 Codex UI；具体文案未实现，新增会与已批准的通用前缀 Key 重复 |
| 13 | UI_CH1_RESULT_EVALUATION | 你蹲下来的时候，它就不怕了。 | 同上 | `CH1;script §7.4;章节评价;完整版目标;Demo未实装` | D | 无。`DemoEndScreen` 仅显示标题、副标题、日记长文与导出反馈，无章节评价 | 否 | Context 明示 Demo 未实装，属完整版目标 |

分类计数：A 0 · B 5 · C 3 · D 1 · E 4。

## 2. 本轮实际接入与资产变更

**新增 Key 0 条，新增运行时调用点 0 处，修改文件 0 个（本报告除外）。** Game Shared Data / Game_zh-CN 仍为 20 Key；Shared Data 与 zh-CN 的 m_Id 唯一且一一配对；DialogueGraph 9 个 locKey、`ch1.asset` 7 个 locKey、`L.cs`、`CsvImporter.cs` 均未改动。未创建虚假场景、按钮或脚本以提高接入率；未把 `UI_CH1_*` 硬编码到全局 UI 调用点。

全局 UI 命名裁决（待后续）：Codex 解锁 Toast、好感解锁 Toast、科普手账 Toast 均属于 `UI_{模块}_{名称}` 全局命名空间（规范 §5.3）。现有 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` 为历史章节前缀 Key，本轮按「不重命名、不改已有 Key」保留；若未来新增全局 Toast 文案，应先裁决全局 Key 规则，不自动修改 `LocalizationSource.csv`。

## 3. 验证证据（真实 Unity CLI 运行）

- 通道：mcp=不可用（8080 无监听、无 Editor 进程、无锁）；cli=可用（batchmode exit 0 / 无锁）。
- Unity 编译：exit 0，`error CS` 0。
- EditMode：**36/36 PASS**；PlayMode：**34/34 PASS**；结果均为 `result="Passed"`，失败 0。
- 一次性隔离探针（`Assets/_Project/Editor/L10n16RemainingProbe.cs`，`-executeMethod`，跑完已删除）：**45/45 PASS**。
  - `EXISTING_HITS 20/20`：既有 20 个 Key 在 String Table 全部命中且中文不变。
  - `REMAINING_ABSENT 13/13`：13 条候选均未误入表，`L.Get` 返回传入 fallback。
  - 缺失 Key / 空 Key / null Key 回退中文；未初始化（无效 init handle 隔离模拟）回退中文；不删除任何正式条目。
  - `GameInput.InteractHint` = 「按 E 交谈」；`CodexUI.BuildCodexUnlockToast("小满")` = 「解锁新图鉴：小满」（前缀与 name 来源不变）。
  - 设备提示：键盘「按 E 交谈」/ 手柄「按 A 交谈」/ 触屏「轻触 交谈」，与既有转换一致。
  - 2000 次缓存查询 0ms 量级，无非阻塞回归。
- 最终日志：`error CS` / `Exception` 均为 0；临时探针及 `.meta` 已清除，无临时 CSV / 资产残留。
- NOT_VERIFIED：mcp/GUI 实时场景观察与人工 Play 观感（通道不可用）；本轮无新增 Key，故「新增 Key 命中」项不适用（N/A），以既有 20 Key 无回归替代。

## 4. 剩余覆盖与下一步边界

- 源表 24 条 `UI_CH1_*`：已接入 11 条（L10N-14 的 9 条新增 + 既有 `UI_CH1_HINT_INTERACT`、`UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`）；剩余 13 条已全部明确归属并登记，无符合 A 类条件的调用点。
- 后续开发边界：① 教学 / 线索 / 异常 / 碎片入口提示若要上线，需先实现对应 UI 并裁决 `DLG_CH1_NARR_*` → `UI_*` 的迁移与正典归属（E 类）；② 图鉴 / 好感 / 手账 Toast 应走全局 UI 命名规则裁决（C 类），不得新增 `UI_CH1_*` 硬编码；③ 章节评价等待 Demo 完整版实装（D 类）；④ `displayName` 若要显示，须新增实际使用点并补 Key（B 类）。本轮均不实施。

## 5. 保护与 Git 状态

- 扫描器 `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`；设计文档 `3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1` —— 均仍为未提交修改，哈希不变。
- `LocalizationSource.csv`、`CONTENT_CONFLICTS.md`、六份 Unity CSV、`DialogueGraph_ch1.asset`、`L.cs`、`CsvImporter.cs` 哈希未变。
- `main` / HEAD `c946a99db2c0a1108b43476a44695a6bec6cb594`；暂存区 0；工作区仅上述 2 份受保护文件（另加本报告为新增未跟踪文件）。`origin/main...main` = `0 4`（behind 0 / ahead 4），未执行任何远程操作。

## 6. Batch B 归档记录（D2 有条件批准）

依据：`CH01_L10N_APPROVAL_MINUTES_PENDING.md` D2（FormalDecision `APPROVED_WITH_CONDITIONS`，审批人 Nook，决定日期 2026-11-23，EvidenceReference `ChatGPT裁决`，依据提交 `6444d8c`）及 `TG-CH01-L10N-32` 独立实施授权。独立签署凭据仍为 `SIGNATURE_EVIDENCE_PENDING`，本记录不构成 Nook 的电子签名或工程实施授权。本轮仅按授权执行 Batch B，不改变 D3 / D4 决定或其他事项权限。

归档对象（两条历史设计候选，原始中文 / 来源 / 审计证据原样保留）：

| Key | 原始中文（不改写） | SourceAsset | Context | 归档状态 |
|---|---|---|---|---|
| `UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE` | 图鉴·小满：表面愿望 已解锁 | `docs/50-剧本/01-第1章完整剧本-小猪的新房.md` | `CH1;line=104;type=图鉴解锁 Toast;玩家可见;非内部设计备注` | `ARCHIVED_APPROVED`（已获 D2 有条件批准，归档为历史设计候选） |
| `UI_CH1_TOAST_CODEX_GAIN` | 科普手账 +1 · 动物 | `docs/50-剧本/01-第1章完整剧本-小猪的新房.md` | `CH1;line=313;type=手账获取 Toast;玩家可见;非内部设计备注` | `ARCHIVED_APPROVED`（已获 D2 有条件批准，归档为历史设计候选） |

归档口径与边界：
- 两条候选标记为**已获归档批准的历史设计候选**；`LocalizationSource.csv` 历史行不删除，原始中文、SourceAsset 与 Context 不改写。§1 第 3、12 行及分类计数（A 0 / B 5 / C 3 / D 1 / E 4）保持不变，仅以本节追加可追溯归档状态。
- **原固定文案未逐字实现**：运行时无该两句的调用点。通用 Codex 解锁 Toast（`CodexUI.OnCodexUnlocked` + `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX` + 动态 `name`）仅构成**功能覆盖**，与候选固定文案**不逐字等价**，不得据此认定原文案已实现或已本地化。
- 不新增、不重命名 String Table Key；Game String Table 现有 Key 与 `m_Id` 保持不变。不修改 Codex、ToastUI 或任何 Unity 代码与资源。
- 不涉及 `UI_CH1_TOAST_RELATION_UNLOCK`（D3 `DEFERRED`），不涉及四条 `CANON_PENDING` UI/NARR 候选（D4），不启动 Batch C。
- 本轮仅更新本归档记录，未创建重复审批文件或新报告；未执行 Git 提交、推送或远程操作。
