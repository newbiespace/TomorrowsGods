# TG-CH01-L10N-10｜Unity 最小闭环资产收敛与交付验收

日期：2026-11-22
基线：`main` / HEAD `76b5e7cf3b1d4fb48e134d8b97be1fefe5cfd937` / 暂存区为空 / 两份受保护文件仍未提交。
通道：unity-cli batchmode。mcp 8080 无监听、无 Editor 进程，本轮未做 GUI 手动 Play。

## 1. 本轮实际修改文件（相对本任务开始时的未提交工作区）

| 文件 | 修改 |
|---|---|
| `unity-project/Assets/_Project/Data/Resources/Dialogue/DialogueGraph_ch1.asset` | 仅 9 条已批准节点的 `text` 行替换为定稿正典；`locKey`、nodeId、speaker、跳转、分支、条件、奖励、diaryNote 未动；未批量重导入 |
| `unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/CsvImporter.cs` | `ImportDialogue` 重建节点前按 nodeId 保存旧 `locKey`，重建时回填；仅此一处最小修正 |
| `unity-project/Assets/_Project/Tests/PlayMode/DialogueInputPlayModeTests.cs` | 经用户批准，将 f13 闸门期望由旧扩写长文改为 L10N-04 批准的定稿短文，并更新注释 |
| `deliverables/ch01-localization/INTEGRATION_PILOT_REPORT.md` | 新增本验收报告 |

未修改：第一章定稿剧本、`LocalizationSource.csv`、`CONTENT_CONFLICTS.md`、六份已提交 Unity CSV、公共文件/设计文档/扫描器、AGENTS.md、BACKLOG/CHANGELOG、SaveData/日记逻辑、其他剧情资源、全局配置（本轮内）、运行记忆。未执行任何 Git 写操作，未新建分支/Worktree。

## 2. a19 三方对照

| 项 | 实际值 |
|---|---|
| `DialogueGraph_ch1.asset` → a19 `locKey` | `DLG_CH1_XIAOMAN_008` |
| 同节点原始 `text`（Key 缺失时的 fallback） | `……等我有钱了，我给它买真的房子。` |
| `Game_zh-CN.asset` String Table（m_Id 2211577856） | `……等我有钱了，我给它买真的房子。` |
| `LocalizationSource.csv` 同 Key ZH | `……等我有钱了，我给它买真的房子。` |

Key 命中、Key 缺失、空 Key、null Key、未初始化隔离模拟五条路径均返回正典中文；没有通过永久删除正式 Key 来测回退。

## 3. 其他已批准正典节点的资产同步状态

本轮对 9 条已批准节点逐一核对，资产内 `text` 现全部与 `LocalizationSource.csv` 一致：

`a02/a17/a19/a32/a35/b04/c05/f13/f21`。

其中 a19 是唯一带 `locKey` 的试点节点；其余 8 条仍走原始中文 fallback，未扩大 Key 覆盖。六份 Unity CSV 的相应文本在 L10N-05/06 已同步，本轮未再修改。f13 的旧 S10-A 长行断言已按用户裁决定稿短文；原长行压力覆盖因此不再由 f13 承担，属后续补测项。

无法唯一映射或未批准的节点（28 个 `br_*` 支线节点与 `ch1_to_ch2` 跳转节点）未改动。

## 4. CsvImporter 后续重导入是否保留 locKey

结论：**保留**。改动后 `ImportDialogue` 在覆盖 `graph.nodes` 前按 nodeId 收集已有非空 `locKey`，新建节点时回填。该值来自当前资产自身，不来自历史脚本临时映射、不读取工程外数据、不含 deliverables 路径硬编码、不生成其余 230 条映射。

隔离验证：临时 CSV + 临时 Graph 资产（先置 a19 旧文 + 试点 Key），反射调用同一 `ImportDialogue` 入口并带齐 ch1 extras；结果 a19 `locKey` 保留为 `DLG_CH1_XIAOMAN_008`、`text` 刷新为正典。临时资产与 CSV 在 `finally` 中全部删除，正式图未被重导入。

## 5. Localization / Addressables 资产完整性

- LocalizationSettings 由 `EditorBuildSettings.m_configObjects` 注册（GUID `086dede0…`）；Addressables 通过 DefaultObject 注册（GUID `6a8eece4…`）。
- zh-CN Locale、Game StringTableCollection / SharedData / `Game_zh-CN.asset` 齐全，三者 GUID 互指一致。
- 三个试点 Key（DLG_CH1_XIAOMAN_008、UI_CH1_HINT_INTERACT、UI_CH1_TOAST_CODEX_UNLOCK_PREFIX）在 SharedData 中唯一，中文值与正典一致。
- Addressables 三个 Localization 分组及 Schema、Locale 条目、String Table 条目互指正确；静态扫描 93 处 GUID 引用全部可解析、0 重复 GUID、0 缺失/孤立 `.meta`。
- `MRS.Core.asmdef` 含 `Unity.Localization` / `Unity.ResourceManager` / `Unity.InputSystem`；未安装或升级 Package，未删除任何仍被引用的 Unity 自动生成文件。

## 6. Unity 编译及运行验证结果

| 项 | 结果 |
|---|---|
| A1 编译（最终，探针删除后） | exit 0，`error CS` 0 |
| 隔离运行探针（全新 Editor 进程） | 17/17 PASS |
| EditMode 全量（最终） | 31/31 Passed |
| PlayMode 全量（最终） | 33/33 Passed |
| 最终日志 Console/编译错误 | 0 |
| 多次全新 batchmode Editor 进程读盘后 | a19 资产文本与 locKey 仍存在 |

探针覆盖：Key 命中/缺失/空/null/未初始化回退、未接入节点展示、GameInput.InteractHint、2000 次缓存查询 0 ms（无主线程同步等待）、CsvImporter 隔离重导入、正式资产未被探针改写。受保护文件哈希与任务开始时完全一致。

未执行/不适用：mcp 实时场景观察与人工 Play 观感；EN/JA 翻译；其余 228 条 Key 批量导入；ToastUI/CodexUI/NPC 运行时本地化。

## 7. 正式交付文件与临时日志边界

正式交付（本地，未提交）：
`deliverables/ch01-localization/LocalizationSource.csv`、
`CONTENT_CONFLICTS.md`、
`INTEGRATION_PILOT_REPORT.md`；
Unity 侧修改文件见第 1 节及本任务前的 L10N-09 未提交改动。

本轮新增、保留在 `unity-project/Logs/` 的验证日志（未删除任何原有 Logs）：
`L10N10_compile.log`、`L10N10_compile_final.log`、`L10N10_probe.log`、`L10N_final_probe.md`、`L10N10_edit.log/.xml`、`L10N10_play.log/.xml`、`L10N10_edit_final.log/.xml`、`L10N10_play_final.log/.xml`。

临时验证脚本 `Assets/_Project/Editor/L10nFinalProbe.cs`（及 `.meta`）与隔离重导入用临时 CSV/资产均已删除，不在交付范围。

## 8. Git 状态与受保护文件哈希

HEAD 未变，暂存区为空。工作区改动：

- 已跟踪修改：`docs/60-执行/17-阶段B公共记忆只读扫描器设计.md`、`tools/guard-public-memory-readonly.ps1`（任务开始即存在，未动）、`DialogueGraph_ch1.asset`、`GameInput.cs`、`DialogueRunner.cs`、`L.cs`、`MRS.Core.asmdef`、`DialogueUI.cs`、`EditorBuildSettings.asset`（以上七项属 L10N-09 既有改动，本轮未动）、`CsvImporter.cs`、`DialogueInputPlayModeTests.cs`（本轮改动）。
- 未跟踪：`Assets/AddressableAssetsData.meta` / 目录、`Assets/_Project/Audio/Localization.meta` / 目录（L10N-09 既有，本轮未改）。

关键 SHA256（与任务开始一致）：

```
85037878bb2b9f578d35c7592ec6918e1e4d2b2439064507d0fcfde4b1a71835  LocalizationSource.csv
6d257fcbed9311599bb48b96b4d07d091286bec5aa4161b5d5d552bd30690513  CONTENT_CONFLICTS.md
3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1  17-阶段B公共记忆只读扫描器设计.md
286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0  guard-public-memory-readonly.ps1
acb606687b125795dfc1f3edf931a85a1cdbad5340d72b2cde472824199166da  L10N_pilot_report.md
```

六份 Unity CSV 与第一章定稿剧本、AGENTS.md、BACKLOG.md、CHANGELOG.md 均 `git diff` 为空。

最终状态：L10N_PILOT_DELIVERY_READY
