# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to semantic versioning.

## [Unreleased]

### Added
- **切换日批次 3b-2-lite 笔一 · 三条支线独立成图，窗台改指 `ch1_branch`（巨图 `br_*` 副本保留）**（2026-11-07，分支 `feat/P0-switch-b3-2-lite`，**本批未推送**）：
  - 新增导入入口 `CsvImporter.ImportDialogueCh1Branch`（菜单「MRS/工具/从 CSV 导入对话图（ch1 支线）」，薄封装惯例照 `ImportDialogueCh1S1ShopNight`），产出 `Data/Resources/Dialogue/DialogueGraph_ch1_branch.asset`（+`.meta`，guid `d1e0af5c2b482284794608dae6907e53`）：地址 `game/dialogue/ch1_branch`、默认入口 `br_shelf_01`、27 个节点（货架 / 木工 / 油漆各 9 句）。**`br_*_08` 终端不加 jump 回汇**（裁决 ①）—— 回主线由玩家再次交互触发，图自包含、不依赖巨图命名空间。
  - `ImportDialogueCh1` 的 extra 实参（`dialogue_ch1_branch` / `dialogue_ch1_jump`）**故意保留不摘**：按「巨图长期保留作历史稿与测试夹具，不追求退役」的总原则与裁决 ①「巨图里的 `br_*` 副本暂不删」，摘掉就意味着下次点该菜单会静默删掉巨图里那 27 个 `br_*` 节点，制造「生成器与资产不一致」。运行期真源已迁到支线图，巨图副本降级为历史稿 —— 这层关系写进了 `CsvImporter.cs` 与 `SetupLayerScene.cs` 两处注释。
  - 接线同步两处：`SetupLayerScene` 的 `IntroGraphAddress` 常量替换为 `BranchGraphAddress = "game/dialogue/ch1_branch"`（`BuildProp` 窗台 `graphAddress` 改吃它，`startNodeId: br_shelf_01` 不动）；`LayerSandbox.unity:1814` 定向改一行 `ch1_intro → ch1_branch`（**未重跑整场景生成器**，fileID 全不动，CRLF 5694 行不变）。全仓已无 `IntroGraphAddress` 引用。
  - 自包含性双重取证：无头导入 `exit=0`，日志「跨文件链接校验：`dialogue_ch1_branch` 26 节点，跨文件引用 **0** 处，无断链、无碰撞」＋「对话图导入完成：27 个节点，无断链」；另用 perl 独立审计源 CSV（12 列 33 行、27 个唯一 id 全为 `br_*`、跨命名空间引用 0 处），不靠导入器自证。
  - 门禁实测全绿（stamp `20261107-185208`）：G1 三份日志 `error CS` 各 **0**；G3 `SUMMARY: PASS`、错误 0 警告 0、分类四行齐 —— **对话图 6 / 巨图 1 / 场景图 4 / 测试图 1 / 未归类 0**（总数 5→6，`锚点·LayerSandbox：5`）；EditMode **31/31**（1.62s）、PlayMode **8/8**（7.51s）、整链退出码 **0**。`GraphBuckets` / `ClassifyGraph` **未改**：既有兜底口径（非 `_intro`/`_test` 的带地址图 = 场景图）已把支线图正确归桶，改判定反而多余。
  - 附带只读发现（本批未处理）：`PropInteractable.cs:33-34`/`:38` 的 Tooltip 仍写「支线 `br_xxx` 与主图共用一张图」「留空可触发 `br_xxx`」，自本笔起已过时；属声明范围外的文案，留给后续批次。
- **切换日批次 3a · 分类计数安全阀 + `dialogueGraphAddress` 承载字段（零运行期行为变化）**（2026-11-07，分支 `chore/P0-switch-b3a-prep`）：
  - `QaSmokeTest` 对话图**分桶计数**：报告在总数之下多出四行 —— 实测 `对话图：5 / 巨图 1 / 场景图 3 / 测试图 1 / 未归类 0`。**口径按 `graphAddress` 归桶，不按资产名前缀**：地址是运行期寻址真源（`AssetProvider` 按它建索引、跨图跳转按它校验），而资产名会随重命名漂移 —— 当天 `…_s2_sample` → `…_s2` 正是活例，用名字分类等于把门禁挂在会变的键上。规则：slug 以 `_intro` 结尾 = 巨图，`_test` 结尾 = 测试图，其余带地址者 = 场景图，地址为空者 = 未归类（与既有「靠资产名兜底」那条警告同批暴露）。**不设「样例」桶**：A1 样例已按 2026-11-06 裁决转正，样例态是空集。**只加统计输出**：`SUMMARY` 判据仍是 `Errors.Count == 0`，未新增也未放宽任何断言，桶数不参与判定。作用是批次 3b 切换后总数若从 5 掉到 4，能直接指出少的是哪一类，而不是只看到一个 PASS。
  - `ChapterStepActions` 新增序列化字段 `dialogueGraphAddress`（`ChapterSequenceConfig.cs:95-98`，Inspector 可见带 Tooltip）；`Chapter1Director.StartDialogue` 改调 `runner.StartDialogueAt(graphAddress, nodeId, …)`。**留空即旧行为，且不是靠 if 分支保证的**：`StartDialogue(id, cb)` 本身就是 `StartDialogueAt(null, id, cb)`（`DialogueRunner.cs:321-324`），而 `StartDialogueAt` 对空地址的处置正是「取默认图」（`:336-338`），两条路径逐字等价 —— 少一个分支就少一处会与 DialogueRunner 漂移的地方。地址解析失败时 DialogueRunner `LogError` 后**照样回调 `onComplete`**，流程推进不死锁（既有安全阀，本次未改）。
  - `SetupChapterSequence` 同步：`ending` 步显式写 `dialogueGraphAddress = ""`（f01 目前仍在巨图里），并在流程线注释里钉死一条约束 —— `FillChapter1` 是**整表覆盖**（`c.steps = new List<…>`，对已存在资产同样调用），所以**任何只改 ch1.asset 的手改都会在下次点菜单时被冲掉**，切换日的地址值必须写进生成器。**ch1.asset 本批零改动**：加字段后重编译并跑完整门禁，资产未被重新序列化（`git diff` 空），新字段按默认空串反序列化，旧资产不失效、无需重导。
  - 门禁实测全绿：G1 三份日志 `error CS` 各 0；G3 `SUMMARY: PASS`、错误 0 警告 0、分类四行齐、总数仍为 5；EditMode **31/31**（2.05s）、PlayMode **8/8**（7.33s）、整链退出码 0。
  - 附带只读发现（未处理，登记给批次 3b）：Demo 包只含 `LayerSandbox`（启动）+ `FragmentSandbox`，`Sandbox`/`DialogueTest` 在 `BuildScript.ExcludedSceneNames` 里；四个场景的 runner 都是 `graphAddress: game/dialogue/ch1_intro` **加** `graph` 直接引用巨图（guid `12739a37b5cd…`）双份接线；`DialogueUI` 只有 `startNodeId` **没有** graphAddress 字段，而 LayerSandbox 的开场正是靠它自动播 `a01`（**该句已于 2026-11-07 更正**：LayerSandbox 的 DialogueUI 是 `autoStart: 0`，开场实际靠 `NPC_小满` 交互，见 `792ea44` 与 `docs/60-执行/10` §2）；`Prop_窗台` 指向 `br_shelf_01`（支线 CSV 合并进巨图命名空间的节点，场景图里没有）—— 这三点决定批次 3b 的最小改动集，详见 `memory/2026-11-07.md`。
  - review 后补注释（`1ab7700` 之上的第二笔，纯注释零逻辑改动）：① `QaSmokeTest` 的 `GraphBuckets` / `ClassifyGraph` 钉住**分桶边界** —— 空地址 = 未归类，但**后缀不认识的（含未来 `_sample` 之类）兜底进「场景图」**，即新图不会静默消失却会被当成正式场景图且零报错；要按新类型分桶须同步改 `GraphBuckets` + `ClassifyGraph`，只加桶名该桶恒 0，只改判定则 `bucketCount[...]++` 抛 `KeyNotFoundException` 直接把冒烟跑红；「各桶之和 == 总数」恒成立，不成立说明有图加载失败（那步同时记 Error）。② `Chapter1Director.StartDialogue` 的注释把裁决钉死为**「空地址时等价于 StartDialogue，勿在此加 if 分支」**，并补上理由：DialogueRunner 今后改空地址语义时本方法自动跟上，不会出现两处判断打架。
- **P0-B 铺图 §3 B 段·映界夜场景图（并存期第三张）**（2026-11-06，分支 `task/P0-b-mirror-night`，**本批未推送**）：
  - 新建 `dialogue_ch1_b_mirror_night.csv`（12 列表头 × 17 数据行）→ 新增薄封装入口 `CsvImporter.ImportDialogueCh1BMirrorNight`（菜单 `MRS/工具/从 CSV 导入对话图（ch1 b 映界夜）`）生成 `DialogueGraph_ch1_b_mirror_night.asset`（地址 `game/dialogue/ch1_b_mirror_night`，入口 `b01`）。既有入口逻辑零改动。
  - 七项裁决（2026-11-06，全部按草案建议，详见 `docs/60-执行/09` §6）：**R1 列数口径 = 方案甲 12 列**（依据是 importer 按表头名取列、非固定列位；切换日再按 `dialogue_ch1_jump.csv` 的 15 列写法扩列）；**R2 台词照巨图现文**，与剧本 v0.1 的 D1–D6 六处分歧逐条标注不擅自统一；**R3 `b17` 出边留空作终端**（巨图原文接 C 段 `c01`，不在本图命名空间）；**R4 机制缺口 M1–M4 只登记**（离体过场/心尘月相图标/碎片世界/映界导航教学），不动代码、不造字段或假数据；**R6 节点规模按实测 17**（启动清单估的「b01–b22」与实测不符，CSV 与资产双查均无 b18–b22）；**R7 映界导航教学括注照巨图现文**，不新增 `b10a`。
  - 断言防复发实证（本批前置）：临时造列数不齐的 scratch CSV 跑无头导入，得 `列数断言失败：scratch_col_assert.csv 第 3 行：期望 12 列，实际 11 列` + `InvalidDataException` + `Aborting batchmode due to failure`、**exit=1**，且**未写出任何资产**（断言位于写资产之前）；临时入口/文件/分支已清理。
  - 文风按已裁基准「原文照录 + 最小口语化」；`diaryNote` 17 行逐行照抄巨图现文；`beat` 列照抄为 `B`（已核该列不被 importer 读取、不进资产字段）。运行期入口仍走巨图 `game/dialogue/ch1_intro`，本图不被任何场景/序列接线引用。
  - 门禁实测全绿：冒烟 **SUMMARY: PASS、对话图 4→5**；EditMode **31/31**、PlayMode **8/8**、整链退出码 0；`QaSmokeTest` 计数口径零改动（并存期照实报总数）。
- **P0-防复发 CSV 列数断言 + 列数规整**（2026-11-06，分支 `task/P0-s1-shop-night`）：
  - `CsvImporter.ReadNodes` 逐行用既有 `SplitCsvLine`（引号感知）比对列数与表头，不一致先 `Debug.LogError`（文件名+行号+期望列数+实际列数）汇总，再抛 `InvalidDataException` **中止导入、不写资产**；无头 `-executeMethod` 因异常返回非零码，门禁天然 fail-fast。不改 CSV 格式、不引新依赖、不做自动修复。
  - 落地前先扫描全部 6 份 `dialogue_*.csv`（**只汇报未顺手改**），按裁决做**纯逗号规整**（不动任何文字/标点内容）：`dialogue_ch1.csv` 删 6 行尾逗号、`dialogue_ch1_branch.csv` 删 1 行尾逗号（13→12 列，第 13 列本就是空列）；`dialogue_ch2_test.csv` 17 行补至 15 列；`dialogue_ch1_s2_sample.csv` 第 21 行 `text→diaryNote` 间 7→8 个逗号。逐行 diff 已证明增删**全部只发生在逗号上**。
  - **修复 A1 遗留真实缺陷**：`s2_15` 节点日记因串列被静默吞（`DialogueGraph_ch1_s2_sample.asset` 中 `diaryNote:` 为空，已随 `807afe5` 进 main）。补逗号重导后日记恢复「今天，第一次心象异常提示…」，guid 不变。
  - **暴露并存事实**：`DialogueGraph_ch2_test.asset` 自 2026-11-02 起就落后于 CSV，重导补回 15 个节点级 `diaryNote`（该资产 diff 仅 `+15` 行、零删除）。巨图 `DialogueGraph_ch1` 与 `DialogueGraph_ch1_s1_shop_night` 重导后与 HEAD **零差异**，证明规整无语义副作用。
  - 门禁实测全绿：冒烟 **SUMMARY: PASS、对话图仍为 4**；EditMode **31/31**、PlayMode **8/8**、整链退出码 0。
- **P0-铺图 §2.1 便利店夜班场景图（并存期第一张）**（2026-11-06，分支 `task/P0-s1-shop-night`）：
  - 新建 `dialogue_ch1_s1_shop_night.csv` → `CsvImporter.ImportDialogueCh1S1ShopNight` 生成 `DialogueGraph_ch1_s1_shop_night.asset`（地址 `game/dialogue/ch1_s1_shop_night`，入口 s1_01，17 节点；台词照巨图 a01–a07/a08b/a31–a36 现文抄录，s1_01 舞台说明转旁白为唯一新增文）。
  - 裁决落地：**运行期仍走巨图（选项 1）**，本图纯内容组织产物，未动任何接线（Runner/场景/序列零改动）；老周支线按 ① 照搬图内回汇 s1_08；并存期冒烟计数照实报总数不分类。s1_08 终端化（巨图原接 a08），切换日改 jumpToAddress 的待办清单见交付文档 §5。
  - 门禁实测全绿：冒烟 **SUMMARY: PASS、对话图 3→4**；EditMode **31/31**（1.57s）；PlayMode **8/8**（7.06s）；整链退出码 0。已知待修注记：Sandbox 场景 a01 交互 NPC 的 npcName 序列化为「小满」，留切换日处理。详见 `docs/60-执行/08-s1便利店夜班铺图交付.md`。
- **P0-B2 商店素材尺寸与缺口清单**（2026-11-06，分支 `task/P0-a1-dialogue-sample`）：新建 `docs/70-发行与运营/04-商店素材尺寸与缺口清单.md` —— 素材底账（现有 6 张 1536×1024 概念图，根 `concept-art/` 为空）× Steam 商店位规格（中/小胶囊、Header、竖版胶囊、截图、About 图、宣传片）对照表，每条缺口标注「需你决策」或「AI 可代跑草稿」；结论：真正阻塞项是**实机截图/录屏**（依赖可玩版本），胶囊/Header 可用概念图走 ComfyUI 双模式出草稿；具体尺寸以 Steamworks 后台实配为准（文档未替你选定任何图、未跑任何生成）。03 号文档位预留给 B1 文案框架。
- **P0-A1 第一章样例对话图（§2.2 猪圈黄昏 · 粒度/文风校准）**（2026-11-06，分支 `task/P0-a1-dialogue-sample`）：
  - 新建 `dialogue_ch1_s2_sample.csv` → `CsvImporter.ImportDialogueCh1S2Sample` 生成 `DialogueGraph_ch1_s2_sample.asset`（地址 `game/dialogue/ch1_s2_pigsty_dusk`，17 节点、1 组三选项，五维奖励 tenderness/knowledge/childlike 按剧本 v0.1）。资产落 `Data/Resources/Dialogue/`——`AssetProvider` 走 `Resources.LoadAll` 寻址，`Content/` 目录运行期不可达。
  - 实况声明：§2.2 台词在既有巨图 `DialogueGraph_ch1` a08–a22 中已有转换稿，本样例定位为**「按场景一张图」粒度对照**，非首次转换；交付文档含映射表、九条改动点清单（含「猪是 pigs」原文保留 vs 巨图改写的文风分歧）、巨图/场景图粒度对照。详见 `docs/60-执行/07-A1样例图交付-猪圈黄昏对话图.md`。
  - 门禁实测全绿：冒烟 **SUMMARY: PASS、对话图 2→3**；EditMode **31/31 通过**（1.64s）；PlayMode **8/8 通过**（7.07s）；整链退出码 0。
  - 裁决（2026-11-06）：A1 样例图经用户裁决作为全章「按场景一张图」组织模板，文风基准定为「原文照录 + 最小口语化」（含「猪是 pigs」保留）；巨图改写版不再作为基准，既有 `DialogueGraph_ch1` 暂不迁移、作历史稿保留。详见交付文档 §8。
- **P0-CI 自动化测试门禁（阶段一：本地）**（2026-11-06，分支 `task/P0-ci-smoke-gate`）：
  - `MRS.EditorTools/Editor/QA/QaSmokeTest.cs` —— G3 内容冒烟**首次实装**（此前门禁清单里唯一阻塞项是空的）：对话图 `Validate()` + 五维 condition/rewardDimension 白名单 + graphAddress 唯一性与跨图跳转存在性、NpcRecord `Validate()` + id 查重、场景锚点文本扫描（`m_Script` GUID 匹配 SkinAnchor/SceneAnchor，不打开场景）。菜单 `MRS/QA/冒烟测试`，无头入口 `RunBatchSmoke`（退出码即门禁结果），报告 `unity-project/Logs/QA_Smoke_*.md` 末行 `SUMMARY: PASS/FAIL`。注：**0 份 NpcRecord 资产为当前事实**（NPC 数据仅在 `npc.csv`，尚未导入 SO），非回归失败。
  - `tools/ci-local-gate.ps1` —— 本地一条链门禁：G1+G3（编译+冒烟）→ G4 EditMode → G4 PlayMode；编辑器发现顺序 参数 → `UNITY_EDITOR_PATH` → 标准 Hub 路径 → Hub CLI `editors list`（覆盖本机非标准安装位）。**实测全绿：冒烟 SUMMARY: PASS、EditMode 31/31、PlayMode 8/8、整链退出码 0**（热 Library 约 3 分钟）。
  - `.github/workflows-disabled/ai-delivery-gate.yml` —— 阶段二自托管 runner 骨架，**占位/未启用，且刻意放在 `workflows-disabled/`（GitHub 不解析该目录）**：若在 `workflows/` 内带 `on: pull_request`，推送后任何 PR 都会排入无 runner 的队列挂起；启用时移回 `workflows/` 即可。只调用本地脚本，逻辑零重写；云 runner 不可行（Unity 6 许可证需本机 Manual Activation，game-ci 对 6.x 支持不成熟）。
  - 踩坑固化（详见 `docs/60-执行/03-测试与QA规范.md` §4.3）：test-framework 1.6.0 只认 `-runTests -testPlatform`，带 `-quit` 会「加载完即 Shut down、exit=1、零测试」；首轮 `-runEditModeTests` 写法与 G1 拦下的 12 个编译错误（插值内三元、`MRS.EditorTools.DialogueGraph` 命名空间撞类名）均由门禁自身暴露后修复，最终 0 编译错误。
- **PlayMode 输入层测试**（提交 `c502589`，分支 `task/T04-playmode-input-tests`，2026-11-04 交付）：新建 `unity-project/Assets/_Project/Tests/PlayMode/` —— `MRS.Tests.PlayMode.asmdef`（不带 `includePlatforms: ["Editor"]`，`references` 含 `MRS.Core` / `Unity.InputSystem` / `Unity.InputSystem.TestFramework`，`overrideReferences: true` + `precompiledReferences` 列 `nunit.framework.dll`）与 `DialogueInputPlayModeTests.cs`（8 个 `[UnityTest]`）。
  - 这一层存在的理由：2026-11-03 两例阻断缺陷都是「反射取证全绿、玩家什么都做不了」。测试改用 `InputTestFixture` 往输入队列注入**真实按键与指针事件**，走 `DialogueUI` 自己的 `Update` 与 `EventSystem` 拾取链路，断言只看玩家看得见的输出（当前第几句、哪一项带 `▸ `、提示条有没有出现、灰显项抖不抖），且**只用公开 API**（句子进度问 `DialogueRunner.CurrentNode`，元素状态从 `UIDocument.rootVisualElement` 读）—— 重构 UI 内部实现不必改测试。
  - 覆盖：空格「先补全整句再推进」、回车同义、↑↓ 切换含两端回绕、确认键选中当前高亮项、长按 >0.4s 快进且不越选项节点、点击对话框推进、点击灰显项抖动 + 说明原因 + 不推进；另含两条回归闸门 —— 缺陷一（`EventSystem.current` 在位且模块为 `InputSystemUIInputModule`）、缺陷二（`NpcInteractable` 上的 `Dialogue` 来源锁必须放行对话键，叠加 `Cutscene` 锁时才全面冻结）。
  - 取证：强制重编译 0 错误，**PlayMode 8/8**、**EditMode 31/31** 回归通过；Console 除既有的 `SaveSystemMigrationTests` 故意非法 JSON 预期日志外零报错。
- `docs/60-执行/03-测试与QA规范.md` §1「测试程序集」改为工程里实际落地的三个 asmdef；§3 新增 **3.7 键盘链路真按得动 / 3.8 指针链路真点得动** 两条用例，并附「写这一层测试要知道的四条约定」—— 都是本轮只有真注入才暴露出来的坑：① 选项节点必须等打字机自己打完并连续两帧稳定（选项跟着正文建进元素树，抢在打完之前按确认会先撞「补全整句」分支，表现为「按了确认却什么都没选」）；② 设备跨用例复用，上一个点击用例 warp 的位置会在新场景里补发 `PointerEnter` 把默认高亮挪走，键盘用例开头必须 `ParkPointer()`；③ 面板坐标与屏幕像素约 1.97:1 且 y 轴反向（`PanelSettings` 走 ConstantPhysicalSize 缩放），注入点要用「面板根/屏幕」现算比例换算并断言落在屏内；④ 跑批必须关掉 `SaveSystem` 的 GameObject —— 它是 `DontDestroyOnLoad` 且 120 秒自动存档，会覆盖开发机上的真实 `save_auto.json`。
- T-04 交付报告新增 §7.1.1「A1 实测记录」、§7.3「Play 模式冒烟实测」与 §10「红线自检」：验收证据改由 unity-mcp 直连 Unity 编辑器实测取得（Console 0 error/warning、三程序集全加载、EditMode 31/31、`DialogueTest.unity` 场景已生成接线并进 Build Settings；运行时首句渲染出字、首项 `▸` 高亮、灰显选项文案不含数字、心尘条随映界图层显示、上限 20 触发「该醒了」）。
- T-04 交付报告新增 §11「用户实测『一项都没体验到』的根因」：EventSystem 缺失的失效链条、键盘四道闸门逐一排除（唯一前提是 Game 视图焦点）、水彩质感确认**未实装**（属美术批次而非 Bug），以及对 §7.3 越界措辞的更正与「AI 侧能证 / 只能由玩家判」的验收分工。
- `BACKLOG.md` 新增「PlayMode 真实输入测试」任务：现有两个测试程序集都是 Editor-only，反射取证证明不了「玩家点得动」；`Unity.InputSystem.TestFramework` 已在工程内，需建 PlayMode 程序集覆盖空格推进 / ↑↓ 切换 / 长按跳过 / 点击灰显抖动（补 `docs/60-执行/03-测试与QA规范.md` §3 缺的那一层）。

### Changed
- **切换日批次 3b-1 · LayerSandbox 运行期切至 s1 场景图（保留巨图作支线/ending/回归对照）**（2026-11-07，分支 `feat/P0-switch-b3-1`，**本批未推送**，拆两笔见下）：
  - **四条裁决全部按数据落地，`DialogueUI.cs` 零改动**：A 路 2 —— `LayerSandbox.unity:252` 的 `DialogueUI.startNodeId` `a01 → s1_01`（**事实更正**：该 DialogueUI 是 `autoStart: 0`，生成器写死，第一章真实开场触发器是 `NPC_小满` 交互，所以这行只是把一条死线也指到同一张图，**零运行期效果、保留无害**；旧记载「开场靠 DialogueUI 自动播 a01」已在 `792ea44` 更正）。B 路 1 —— `Prop_窗台`（`:1813-1814`）`startNodeId: br_shelf_01` 不动、`graphAddress` 由空串填 `game/dialogue/ch1_intro`：支线 `br_*` 只存在于「支线 CSV 合并进巨图」的命名空间，场景图查不到。C 双改 —— runner（`:3616-3617`）地址 `ch1_intro → ch1_s1_shop_night` **且** `graph:` 引用 guid 同步换成 s1 资产（`4309b5f4…`），使「地址解析失败静默沿用巨图引用」这条回落路径在数据上不存在（`DialogueRunner.Awake:265-269` 失败时不打任何日志）。D 生成器优先 —— 值先写进 `SetupLayerScene.cs`（常量 `GraphPath`/`GraphAddress`/`SceneStartNodeId`/`IntroGraphAddress` + runner/NPC/窗台/DialogueUI 四处 `SetString`）与 `SetupChapterSequence.cs:241`（`ending` 步 `dialogueGraphAddress = game/dialogue/ch1_intro`），再重生成资产。**窗台那两行原先是纯手改**（`BuildProp` 根本不写 `startNodeId`），本批收进生成器，重跑菜单不再丢。
  - **改动量（逐行核对，无 Unity 顺手重排）**：`LayerSandbox.unity` **6 行**（DialogueUI 1 + 窗台 1 + 小满 2 + runner 2），CRLF 5694 行不变、fileID 全不动 —— 场景**没有**重跑整场景生成器（那会重写全部 fileID，diff 无法逐行核对），而是按行号定向替换；`ch1.asset` 相对提交 1 **只多 1 行**（`:245` ending 地址）；`SetupLayerScene.cs` +33/−5、`SetupChapterSequence.cs` +5/−4。`graphLibrary: []` 保持空：`ResolveGraph`（`:624-650`）在索引与注入 provider 都落空后会走 `AssetProvider.Instance.LoadAsset` 兜底，而 `AssetProvider` 按 `Resources.LoadAll` + `AssetAddress` 建索引，四张图都在 `Data/Resources/Dialogue/` 下，跨图跳转与巨图地址均可解析。
  - **门禁实测**：G1 三份日志 `error CS` 各 0；G3 16:29:36 `SUMMARY: PASS`、错误 0 警告 0、分类四行齐（巨图 1 / 场景图 3 / 测试图 1 / 未归类 0）、总数仍 **5**；EditMode **31/31**（0.22s）、PlayMode **8/8**（6.80s）、脚本退出码 **0**。**三条覆盖边界（绿 ≠ 验收通过）**：① `QaSmokeTest` 只校验图字段/地址重复/跨图跳转目标 + 场景锚点，**不校验场景里的对话接线**；② PlayMode 8 例跑的是本批未触碰的 `DialogueTest`（仍走巨图），只证明没打破存量；③ `advanceDay`/`DayClock` 在 `_Project/Tests` 零命中。故「开场→小满→s1_08→s2_01→s2_15→b01」「窗台支线」「ending f01」「第 1/2/3 天编号」四项**必须人工 Play**，步骤见 `docs/60-执行/10-切换日布线交付-批次3b-1.md` §6。
  - **未触碰（逐路径核验 diff 为空）**：`Sandbox.unity`、`DialogueTest.unity`、`FragmentSandbox.unity`（三个保留场景 = 巨图回归对照）、巨图 `DialogueGraph_ch1.asset`、`DialogueUI.cs`、`DialogueRunner.cs`、`QaSmokeTest.cs`（判据未改）、`tools/ci-local-gate.ps1`（BOM `EF BB BF` 完好）、三份场景图 CSV 与其资产。3b-2（支线单独成图 / 巨图退役 / FragmentSandbox 切换 / 冒烟口径补场景接线校验）**未启动**，前置清单见交付文档 §8。
- **切换日批次 2 · 两处终端节点补跨图跳转**（2026-11-07，分支 `feat/P0-switch-b2-jumps`，提交 `dcaf37c`）：`dialogue_ch1_s1_shop_night.csv` 的 `s1_08` 填 `jumpToAddress=game/dialogue/ch1_s2_pigsty_dusk`、`dialogue_ch1_s2.csv` 的 `s2_15` 填 `game/dialogue/ch1_b_mirror_night`，`jumpToNodeId` 一律留空走目标图默认入口（`s2_01` / `b01`），`b17` 终端按裁决等 C 图落地再补。**运行期语义**（读源码确认）：`CsvImporter.cs:259` 见到非空地址强制 `NodeKind.Jump`，故资产里 `nodeKind: 0→1` 是派生结果而非手工改动；`DialogueRunner.Advance`（`DialogueRunner.cs:448-454`）对**带正文**的跳转节点先把该句说完、玩家点「继续」时才真跳走，`s1_08` 的「去吧。天黑前回来。」与 `s2_15` 的旁白＋日记因此一句不丢。**并存期不变**：巨图 `game/dialogue/ch1_intro` 与其接线一字未动，玩家路径仍是巨图，本批不产生任何玩家可见效果（裁决 ② 已接受）。**门禁**：`tools/ci-local-gate.ps1` 全链绿 —— G1 三份日志 `error CS` 各 0、G3 `SUMMARY: PASS`（对话图 5、错误 0、警告 0，跨图跳转存在性由 `QaSmokeTest.CheckCrossGraphJumps` 按地址逐个命中）、EditMode 31/31（1.56s）、PlayMode 8/8（7.19s）、整链退出码 0。
- **s2 场景图去掉 `sample` 后缀（纯重命名，内容零改动）**（2026-11-07，分支 `chore/rename-s2-sample`）：`git mv` 四件 —— `dialogue_ch1_s2_sample.csv` → `dialogue_ch1_s2.csv`、`DialogueGraph_ch1_s2_sample.asset` → `DialogueGraph_ch1_s2.asset`（两份 `.meta` 同步搬，**guid 一字不变**：资产 `08fb9364…` / CSV `1a8cead8…`）；入口 `CsvImporter.ImportDialogueCh1S2Sample` → `ImportDialogueCh1S2`，菜单文案「（ch1 s2 样例）」→「（ch1 s2 猪圈黄昏）」，`mainFileName`/`assetName`/`authorNote` 三处常量随文件名更新。**图地址 `game/dialogue/ch1_s2_pigsty_dusk` 与入口节点 `s2_01` 未动** —— 依据是 `AssetProvider` 按 `IAddressableAsset.AssetAddress` 建索引、仅在 address 空时靠资产名兜底（`AssetProvider.cs:16-18`），资产内 `graphAddress` 字段有值，故改名不影响运行期寻址。改名理由：A1 样例经 2026-11-06 裁决已是 §2.2 的正式场景图与全章组织模板，`sample` 后缀持续误导且越晚改引用越多。**历史记载不改写**：CHANGELOG 的 A1 段、`docs/60-执行/07` 正文各节、`memory/2026-11-06.md` 相关条目一律保留当时文件名，仅在 07 号文档表头加改名注记。
- **切换日批次 1 · 三份场景图 CSV 扩至 15 列（结构预留，值全空）**（2026-11-07，分支 `chore/P0-switch-b1-csv15`，提交 `bb3759e`）：`dialogue_ch1_s1_shop_night.csv`、`dialogue_ch1_s2_sample.csv`（本批后改名 `dialogue_ch1_s2.csv`）、`dialogue_ch1_b_mirror_night.csv` 的表头与每一行末尾统一补 `jumpToAddress,jumpToNodeId,nodeKind` 三列，值为空，目的是让批次 2 只改两三格而不再动结构。**安全依据（只读核实）**：`CsvImporter.ParseLine`（`CsvImporter.cs:546-551`）按**表头名**而非列位建映射；列数断言（`CsvImporter.cs:287-293`）在写资产**之前**中止；`ParseNodeKind` 对空串返回默认 `NodeKind.Talk`。**证据**：三次无头重导 `exit=0`，各自「对话图导入完成：17 个节点，无断链」，三份对话图资产语义零 diff。踩坑固化两条 —— ① PowerShell `Start-Process -ArgumentList` 用字符串拼接会把 `-executeMethod` 的方法名吞成空串，首轮实际三次 `exit=1`，据此得到的「资产 md5 未变」是**没跑导入的假绿**，须参数分列出数组、以退出码 + 日志业务行双重取证；② Unity 以 LF 回写 `.asset` 造成幻影 `M`，先证明「工作区字节 == HEAD blob」再复位 CRLF，最终提交只含 3 份 CSV。
- `BACKLOG.md`：T04 关闭归档 —— 「进行中」清空，条目移入「近期已完成」（`962dc08`…`e9b7d09`）；`memory/MEMORY.md` 同步「已推送、本地与 origin/main 对齐」实况（原「领先 4 个提交未 push」已过时）。
- `docs/60-执行/03-测试与QA规范.md`：§7 待定项 2「CI 是否接入」落定为两阶段方案；§3 运行方式改为实测有效的 `-runTests -testPlatform`；新增 §4.3 本地门禁脚本规范（含 G4 参数踩坑固化与实测基线）。
- `docs/00-文档地图.md`：目录树与速查登记 `tools/ci-local-gate.ps1` 与本地门禁链路。
- T04 的四个提交（`c502589` 测试代码 → `86278a4` 文档与记忆 → `d7bd45d` .gitignore 治理 → `e9b7d09` 交接状态）按用户指示 **FF 合入本地 `main`**（`fd1a396` → `e9b7d09`，无历史改写；合并前双向核对分叉计数并打备份 tag `backup/2026-11-04-merge-t04`），源分支 `task/T04-playmode-input-tests` 以 `git branch -d` 删除。本地 `main` 领先 `origin/main` 4 个提交，**推送仍由用户本人执行**。
- `BACKLOG.md`：T04 的两项人工复测（DialogueTest 点击流程 / Sandbox 的 NPC 键盘手感）由用户 2026-11-03 实测确认**均与预期一致**，勾选完成，任务标题改为「缺陷已修，用户复测通过，待分支合入」；「PlayMode 真实输入测试」关闭并移入「近期已完成」（`c502589`）。
- `BACKLOG.md`：T01 关闭并移入「近期已完成」，「进行中」换为 T04 的观感实测项（Play 模式目视确认，人类侧动作）。
- `BACKLOG.md`：T04 的「过编译」「场景带上 EventSystem」「水彩确认未实装」三项勾选完成，剩余「用户实测」保留为人类侧动作。
- `memory/MEMORY.md`：T-04 状态由「A1 待回填」改为「已验收」；清除阻塞链中与事实矛盾的旧条目「T-01 无产出」。**该「已验收」随后被用户实测推翻**，现状态为「缺陷已修复，待复测」。

### Fixed
- **ch1 流程配置资产的历史滞后：`advanceDay` 此前从未生效**（2026-11-07，分支 `feat/P0-switch-b3-1`，**本批未推送**）：`ch1.asset` 自 `7dac2f7`（目录改小写那次，也是该资产唯一一次入库改动）之后就没再被生成器重写过，而 `ChapterStepActions` 的 `advanceDay` 与 3a 新加的 `dialogueGraphAddress` 两个字段在资产里**一行都没有**（`grep -c` 均为 0）。Unity 不会主动重写旧资产，所以门禁一直是绿的，缺陷靠「跑一次生成器」才暴露。本批按裁决甲把资产与生成器对齐：无头跑 `SetupChapterSequence.CreateMenu`（退出码 0），`ch1.asset` diff **恰为 +24/−0**（12 个空 `dialogueGraphAddress:` + 10 个 `advanceDay: 0` + 2 个 `advanceDay: 1`，后者正是生成器里 `reflectia` 与 `ending` 两步的 `onEnter`）。
  - **定性：修复，非本批引入的功能**。`Chapter1Director.cs:179-183` 的 `DayClock.AdvanceDay()` 一直等这两个字段，字段缺席时按 `bool` 默认 `false` 反序列化 → 天数从未推进，属设计红线 #4「时间必须流动」的漏接线。生效后一章 +2 天，连带 `DialogueRunner.cs:297` 写入日记的 `day` 与 `SaveStateBridge.cs:81` 存档的 `gameDay`。
  - **本笔不含任何接线改动**：`SetupChapterSequence.cs` / `SetupLayerScene.cs` 均保持 HEAD（ending 步地址仍是 3a 的显式空串），场景 YAML 一行未动；3b-1 的 LayerSandbox 接线在下一笔 `feat(3b-1)`，以便「日数生效」可单独归因、单独回滚。
  - 门禁实测（提交 1 内容 = HEAD + 仅 `ch1.asset`）：G1 三份日志 `error CS` 各 0；G3 16:24:26 `SUMMARY: PASS`、分类四行齐（巨图 1 / 场景图 3 / 测试图 1 / 未归类 0）、总数仍 5、错误 0 警告 0；EditMode **31/31**（1.72s）、PlayMode **8/8**（7.43s）、三步退出码均 0。**诚实标注**：`_Project/Tests` 里 `advanceDay` / `DayClock` 零命中，所以「门禁绿」只证明没打破既有用例，**不证明日数推进正确**；第 1/2/3 天的日记编号需人工 Play 验收。
  - 防复发口径：新增序列化字段后**必须跑一次对应生成器**并核对资产 diff，否则「字段已加」会被误读成「行为已变」（3a 当时只验证了「资产没被重写」，方向对，但结论被误读成「无需重导」）。
- **ch2_test 对话图资产的历史遗留缺失**（2026-11-06 复核登记，**非本批引入**）：`DialogueGraph_ch2_test.asset` 自 `7dac2f7`（2026-11-02）起就落后于它的 CSV —— CSV 的 `diaryNote` 当时被列错位（12 列数据 vs 15 列表头）吞掉，导致 15 个节点级日记缺失。已由「CSV 列数断言 + 纯逗号规整」批次补回并重导验证（该资产 diff 仅 `+15` 行、零删除）。定性为**修复**，不是新功能。
- **沙盒场景里 NPC 对话的键盘全灭**（提交 `7505ade`，分支 `fix/T04-dialogue-keyboard-deadlock`）：`NpcInteractable.cs:80` 为「对话期间不许走动」而 `InputLock.Lock()`，`DialogueUI.cs:278` 却把任何输入锁都当成「玩家什么都不该操作」直接 `return` —— 空格推进、↑↓ 选项、长按快进全被对话自己刚上的锁吃掉，且点击路径（`:544` 的 `ClickEvent` 回调）不读这把锁，表现是「点得动、按不动」，Console 零报错。只有沙盒场景发病：`DialogueTest` 靠 `autoStart` 起对话、场景里没有 NPC，从不进这把锁；三个沙盒场景一律 `autoStart: 0`，对话全靠 NPC 交互体起。
  - 修法：`InputLock` 记录锁的来源（新增 `InputLockSource { Cutscene, Dialogue }`，默认 `Cutscene`），DialogueUI 改读 `IsLockedByAnythingExcept(Dialogue)`。`PlayerController` / `Interactable` / `DustSystem` 仍读 `IsLocked`，故对话期间不许走动、不许误触其它交互的行为**完全没变**；层间过渡 / 控制台 / 菜单期间对话照旧不吃键盘（`[c3fbe75]` 的原意保住）。
  - 顺带：`NpcInteractable` 的上锁与三处解锁都改为按来源，不再顺手清掉别人的锁；`DebugConsoleUI` 弃用 `InputLock.Set(bool)` 改直接 `Lock()/Unlock()`，该兼容入口随之删除。
  - 实测：Play 模式逐态驱动（对话开 → 叠过渡锁 → 过渡结束 → 对话结束），锁与对话闸门各自符合预期；强制重编译 0 错误，EditMode 31/31 回归通过；真实存档未被污染。`Chapter1Director.cs:407` 的锁经查只盖时间跳跃过场、不裹对话，不在此病列。
- **对话测试场景点什么都没反应**：`SetupDialogueScene` 用 `NewSceneSetup.EmptyScene` 建场景，漏了 UI Toolkit 指针事件路由所需的 `EventSystem`（三个沙盒场景走 `DefaultGameObjects`，故自带）。缺失导致「点击对话框推进」与「点击选项」整条断掉，而灰显抖动只在选项点击分支里触发，连锁使玩家卡在首个节点、选项高亮 / 琥珀描边 / ↑↓ 切换全部无从体验。
  - 生成脚本：复用 `SetupSaveUi.EnsureEventSystem()`（该方法 `private` → `internal`，两处不各写一份）。
  - 已入库场景：`Assets/_Project/Scenes/DialogueTest.unity` 已实际装配并落盘（新增 `EventSystem` + `InputSystemUIInputModule`，YAML 80 行新增 / 0 行删除）。改生成脚本不会自动改已生成的场景，这一步必须单独做。
  - 回归：强制重编译后 0 编译错误，EditMode 31/31 通过。Console 里的 `[Save] 读档失败：JSON parse error` 是 `SaveSystemMigrationTests` 故意写入非法 JSON 的预期日志（测试自身 `LogAssert.Expect` 认领并还原真实存档），G2「零错误」判定应排除这类预期日志。
- T-04 交付报告 §11.4：更正上一轮把「反射绕过输入层的渲染证据」写成「交互路径结论可信」的越界措辞。

### Removed

## [0.1.0] - 2026-11-02

### Added
- 目录小写规范化：`Docs/`→`docs/`、`UnityProject/`→`unity-project/`、`ConceptArt/`→`concept-art/`、`Tools/`→`tools/`（git 识别为 387+ 个 rename，大小写安全两步法）。
- 多 AI 工具协作 + 共享记忆骨架：新增仓库根 `AGENTS.md`（工具无关通用入口：身份 / 设计红线 / 技术纪律 / 协作纪律 / 硬约束 / 记忆协议 / 目录地图 / 自检），以及 `memory/`（共有、入库）——`MEMORY.md` 长期记忆 + 按日追加日志 `memory/YYYY-MM-DD.md`。
- `.editorconfig`（仓库根）：统一 `charset=utf-8`、`end_of_line=crlf`、`insert_final_newline=true`；`[*.cs]` 4 空格缩进；`[*.md]` 关闭行尾空格修剪（保护 Markdown 硬换行）；`[*.{json,yml,yaml}]` 2 空格缩进。
- `.gitattributes` 强制 CRLF：`* text=auto eol=crlf`，并对 `*.md`/`*.cs`/`*.txt` 显式 `eol=crlf`；全仓历史 LF 文档（含 `docs/00-交接报告.md`、`docs/20-美术/05-第一批量产提示词清单.md`、`docs/70-发行与运营/02-Demo试玩指南.md` 及 80 个 Unity `.cs`）已规范化，全仓 LF-only 计数归零。
- `.github/` 协作模板：PR 模板（关联 Issue / 改动类型 / 红线自检 / CRLF 自检 / 人工审批）与 Bug / Feature Issue 模板。

### Changed
- 文档内路径引用同步为小写（9 份文档：README、文档地图、交接报告、总览、测试 QA、Steam Checklist、T01/T04 交付报告及其任务规格），并保护 `MRS.EditorTools/` 内部路径不被误改。
- AGENTS.md §7 硬约束：禁止直接 push main（分支 + PR）、敏感内容（README / 冻结基线 / 设计红线）须人工审批、提交纪律（一 commit 一意图、重命名与内容修改分离、禁止 `git add -A`）、设备名文件（nul/con/aux 等）禁止入库。

### Fixed
- 退出 `.workbuddy` 私有记忆作为共享记忆来源：`.workbuddy/memory/MEMORY.md` 改为重定向指针，指向仓库根 `memory/`；共享记忆改为单一、入库、工具无关。

### Removed
- （无）
