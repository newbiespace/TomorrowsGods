# 项目长期记忆：《明日神明》童话风格 RPG

> 项目已于 2026-10-28 从 `D:/AI/GameDesign/明日神明/` 迁至 GitHub 仓库 `D:/Work/GitHub/Tomorrow-s-Gods/`。本文件为**项目共享记忆（共有、工具无关）**，已入库 Git（`memory/`），所有 AI 工具统一读取此处。旧位置 `memory/MEMORY.md` 已改为重定向指针。

## 目录结构（新）

- 仓库根：`D:/Work/GitHub/Tomorrow-s-Gods/`
- 策划文档：`Tomorrow-s-Gods/docs/`（约 30 份 .md + 美术资产；2026-10-28 重归为 10 个主题文件夹 + 99-Archive，统一 2 位编号 `00–90` 大类；旧版编号 16/17/19/06 为历史引用，文档间互引以当前文件名为准）
  - `00-提案/`：00 总览与一页纸提案、01 市场与商业分析
  - `10-核心设计/`：01 世界观设定集、02 玩法系统设计、03 叙事与内容设计、04 设计支柱与验收清单
  - `20-美术/`：01 角色与美术设定、02 美术概念与风格基准、03 Unity2D 美术量产规范与 AI 提示词库 + 美术方向板.miora + 美术方向板_assets/ + 概念图/
  - `30-技术/`：02 同图异层技术原型、03 Unity 技术栈方案（个人AI开发版）〔原 01 技术实现方案已归档至 99-Archive〕
  - `40-开发/`：01 开发流程与里程碑、02 运营与社区方案、03 个人+AI 智能体开发模式
  - `50-剧本/`：01 第1章完整剧本《小猪的新房》、02 第2–5章剧情大纲
  - `60-执行/`：01 VerticalSlice 执行方案、02 最小可交付作品-第1章、03 测试与 QA 规范、04 任务规格-T01-GraphView对话编辑器
  - `70-发行与运营/`：01 Steam 上架与发行 Checklist
  - `80-体验设计/`：01 UI 与交互规范、02 音频与本地化规范
  - `90-技术规范/`：01 数据字典与命名总表、02 性能与画质档位规范、03 扩展性架构审计与Mod底线、05 Addressables 引用规范〔04 空缺，用户指定 05〕
  - `99-Archive/`：01 技术实现方案-已作废（原 30-技术/01，被 03 取代）
  - 根级：`docs/00-项目规则规范.md`（CRLF 绝对规则）、`docs/00-文档地图.md`（目录索引）
- Unity 工程：`Tomorrow-s-Gods/unity-project/`
  - 脚手架已放入 `Assets/_Project/`（17 文件，3 个 asmdef：MRS.Core / MRS.Data / MRS.EditorTools）
  - ✅ 工程**已被 Unity 6000.3.13f1 初始化**（2026-10-29 核实）：`ProjectSettings/`、`Packages/manifest.json`+`packages-lock.json`、`Library/`、`.meta` 均已生成并编译过（ScriptAssemblies 有 MRS.Core.dll / MRS.Data.dll）。URP 2D 管线配置已由 `MRS/工程配置` 菜单脚本完成。详见 `2026-10-29.md`。
- 旧目录 `D:/AI/GameDesign/明日神明/` 仅残留空 `Unity脚手架/`（可删）。

## 关键约束（不可动摇）

- **开发模式**：1 人独立开发 + 多 AI 工具协作（WorkBuddy / Qoder / Cursor / Claude Code 等），无全职团队。权威见 `docs/40-开发/03-个人+AI智能体开发模式方案.md`。
- **技术栈（用户指定）**：Unity 6.3 LTS（6000.3.x）+ URP 2D Renderer 做 2.5D + C#；5 章，8–10 小时，PC(Steam)+Steam Deck 单一平台。**版本锁死到发布，永不升级**（⚠️ 别用 6.0 LTS，本月停更）。定价 ¥48/¥78。
- **同图异层定案**：表现层替换（排序组 + Sprite 切换 + 2D 光照切换 + 交叉淡入 0.8s + 局部 UV 呼吸），**不做顶点变形**。
- **智能体接入**：unity-mcp（CoplayDev, MIT, 49 工具）**已连通**（2026-10-31 WorkBuddy / 2026-11-02 Qoder 双端验证：均 49/49 工具，`manage_scene` 实时读取 LayerSandbox 场景与 28 根节点）。硬性规则：只在分支工作、禁止删资产、任务前打 tag、产出必过编译。server 地址 `http://127.0.0.1:8080`（mcp.json 用 `localhost:8080` 同样生效）。
- **美术**：水彩手绘+四季；**AI 终稿路线（2026-11-14 用户裁决）**：终稿由 WorkBuddy 生成 + 后处理产出（生成草稿→去水印→抠透明→修边→缩放，见 `20-美术/03 §9.1`），**最终入库资产 = AI 生成 + AI 精修**，按 Steam 要求如实披露（Steamworks 勾选「是 → Pre-Generated AI Content」）。权威口径见 `70-发行与运营/01 §2.3` 与 `20-美术/03 §9`；原「人工重绘 + 统一上色 + 不披露」口径**已作废**，仅存于 git 历史。
- **核心机制**：三层世界栈（现实青禾镇/映界/碎片世界）、五维心灵成长、非暴力共鸣对决、时间跳跃、梦想图鉴与日记。
- **文档格式红线（CRLF）**：所有 `.md`/`.csv`/`.cs` 必须 CRLF；`git config core.autocrlf=true` 已设，`.gitattributes * text=auto` 归一化。详见 `docs/00-项目规则规范.md`。
- **设计支柱**：见 `docs/10-核心设计/04-设计支柱与验收清单.md`，新增内容先对照自检。
- **最重要交付原则**：第 1 章《小猪的新房》必须可独立成立、随时可发布（见 `docs/60-执行/02-最小可交付作品-第1章.md`）。

## ⚠️ 当前阻塞链（2026-10-28 更新）

- ✅ **(已解决) .gitignore 路径陷阱**：已在 `unity-project/.gitignore` 放入去根锚定的标准 Unity 忽略规则；`git check-ignore` 验证 `unity-project/Library|Temp|Obj|UserSettings|Logs` 均被忽略。
- ✅ **(已解决) Git 内容未提交**：已 `git add Docs README.md UnityProject`（未提交 `.workbuddy/`），commit `9ee0ee7`（53 文件 / 8794 行），打注解 tag `v0.0.0-skeleton`。`Initial commit` 仍仅含 `.gitattributes/.gitignore/LICENSE`。
- ✅ **(已解决 2026-10-29) Unity 工程初始化**：用户已在 Unity Hub 用 6000.3.13f1 打开过 `unity-project/`，全部配置目录已生成。剩余动作：补齐 `Packages/manifest.json`（已完成，9 个包）+ 跑一次 `MRS/工程配置/一键配置 URP 2D 管线`（脚本已就位）+ 补 commit 把 `ProjectSettings/`、`Packages/` 纳入版本控制（目前仍 untracked）。
- ⚠️ **沙箱仍无法启动 Unity Editor**（`Unity.dll failed to load`，PowerShell `Process.Start` 被拦）→ 任何需要开编辑器验证的步骤都必须由用户在本机执行。
- ✅ **unity-mcp 已连通（2026-10-31 WorkBuddy 验证；2026-11-02 Qoder 验证）**：`~/.workbuddy/mcp.json`（streamableHttp @ http://localhost:8080/mcp）已生效，49/49 工具启用；`manifest.json` 已注入 `com.coplaydev.unity-mcp`(#main) + 显式 `com.unity.nuget.newtonsoft-json:3.0.2`。已通过 `manage_scene` 实时读取 LayerSandbox 场景（28 根节点）验证闭环。T-01「智能体读 Unity Console」前置已满足（可用 `read_console`）。
  - **Qoder 端（2026-11-02 已打通）**：用户级 `~/.qoder-cn/settings.json` 新增 `mcpServers.unity-mcp`（`url: http://127.0.0.1:8080/mcp`, `timeout: 60000`），App 识别为 streamableHttp、status ready、**49/49 工具**加载；`manage_scene(get_active)` 实时返回 LayerSandbox（28 根节点），与 WorkBuddy 结果一致。同日确认工具已注入 Qoder **活动会话**（会话内直调 `manage_scene` 成功），后续任务可直接使用 `read_console` / `run_tests` 等全量工具。
- ✅ **T-01 已交付并验收**（2026-10-29 完成，提交 `d4a2044`；`DialogueGraph/Editor` 工具链在 `MRS.EditorTools/Editor/DialogueGraph/`，A1 0 error 已回填）。第 2 章及以后仍只有大纲（`docs/50-剧本/02-第2至5章剧情大纲-个人版.md`），**详稿未写** —— P0 待办。


## 建议下一步顺序

- 今天：修 `.gitignore` 陷阱 → Unity Hub 打开 `UnityProject` 初始化并配 URP 2D → 校验脚手架编译 → 跑 **Day 3 同图异层原型**（`SkinAnchor`+`WorldStateDirector`，技术闸门）。
- 本周：`git add` 内容 + 首个 tag → 装 unity-mcp → 正式下发 T-01；并行写第 2 章详稿（不占 Unity 环境）。
- 排序依据：`docs/16` 明文规定 Day 3 同图异层原型优先级高于编辑器（已知可行 vs 未知举证）。若用户要求「先 T-01」可重排。

## 一致性审计结论（2026-10-28 · 资深制作人&技术总监视角）

> 已完成 Docs 全量地毯式审计 + 代码对照（SaveSystem/DialogueRunner/NpcRecord）。代码为权威基准。

### A. 五维心灵属性 · 权威英文键名（唯一正确，禁止他用）
| 维度 | 英文键（代码） | 代码位置 |
|---|---|---|
| 勇气 | `courage` | SaveSystem.cs:46 / DialogueRunner.cs:164 / NpcRecord.cs:47(顺序) |
| 温柔 | `tenderness` | 同上 |
| 知识 | `knowledge` | 同上 |
| 守护 | `protection` | 同上 |
| 童心 | `childlike` | 同上 |
- 顺序固定：勇气/温柔/知识/守护/童心 = index 0–4。条件表达式格式 `维度:符号:值`（符号 lt/le/gt/ge/eq/ne），为空=始终可选。
- **已发现错误键名（需修）**：16 号 §6.2 写成 `{ courage, warmth, knowledge, guardian, childlike }`（`warmth`/`guardian` 错）；06 号 §5.2 用 `player.gentle`（错）。错键会被 `DialogueRunner.CheckCondition` 判为 -1 → 静默 `return true`（门槛永远通过），是运行时 bug。
- **19 号裁决已落地**：16 号 §6.2 已改为「扁平单类 `DialogueNode` + 内嵌 `choices[]` + `condition` 字符串」，与脚手架一致；原 7 节点独立类设计已废弃。

### B. 三处最严重冲突（详见审计报告，已交用户复制覆盖）
1. 维度命名（16 §6.2 / 06 §5.2）— 见 A。
2. 顶点变形残留（违反纪律#2）：06 §3.2「顶点位移与缩放变形」、§10「顶点位移 Shader」；10 号 §3.4「映界只改顶点与材质」、§3.3「变形着色器」；05 号 NPR/toon 渲染；13 号 §2.3「顶点着色器」误称（实为 UV 位移）。
3. 美术命名分裂：10 号 §3.3 用 `Env_/Chr_/UI_/FX_` 大写+中文+无 _S/_R，对齐已作废的 06 目录；17 号 §4.3 用 `env_..._S/_R` 小写。两文档色板数值也不一致（10 §3.1 vs 17 §2）。需统一到 17 号，并补 PPU=100 说明。

### C. 引擎/团队残留（多文档，已有顶栏声明但正文仍危险）
- 06 号：Godot 备选、FMOD 音频、NPR、Switch 平台、15人模块清单、§12.1 旧目录结构（Scripts/Core/World/... 与代码 MRS.Core/MRS.Data/MRS.EditorTools 不符）。顶部虽有「部分作废」声明，但 §3.2/§10/§11/§13/§12.1 未单独标注。
- 07 / 11 / 10 / 05：仍有 FMOD、Godot、NPR、变形着色器、团队人数（11 号 8–10人/9人、07 号 15–20人）等残留（11/07 顶部有「已被 14 取代」声明）。
- 14 号、15 号、02-最小可交付：已正确替换（Godot→Unity、NPR→2D、顶点变形→表现层替换、FMOD→Unity Audio、Switch→取消）。

### D. 缺失文档（2026-10-28 已全部补齐）
用户「缺失文档清单」5 项 + 早前 UI 规范，共 6 份，现已全部落地、互相引用且编号互引一致：
- ✅ `docs/80-体验设计/01-UI与交互规范.md`（UI/交互四屏流转 + 五维 UI 对接 + 无障碍）。
- ✅ `docs/80-体验设计/02-音频与本地化规范.md`（Unity Audio 自适应三层 + 事件命名 + Unity Localization Key 提取）。
- ✅ `docs/90-技术规范/01-数据字典与命名总表.md`（五维键/条件/锚点/资产/音频/程序集一页速查 + AI 生成强制清单）。
- ✅ `docs/70-发行与运营/01-Steam上架与发行Checklist.md`（合规/云存档缺口/Deck 验证/物料尺寸/SteamPipe）。
- ✅ `docs/60-执行/03-测试与QA规范.md`（编号顺延，因 02 已占；EditMode/PlayMode/人工三层 + G1–G5 门禁）。
- ✅ `docs/90-技术规范/02-性能与画质档位规范.md`（Low/Medium/High 三档 + CPU/GPU 红线 + 后处理 Fallback 矩阵 + 跌帧保护）。
> 六份均通过红线自检：无战斗/数值惩罚、无纯黑纯白、色觉友好、虚构代号、AI 披露口径一致。

## 当前进度（2026-10-29 收尾）

- T-01 GraphView 编辑器：**完成**（提交 `d4a2044`，A1 已由用户验证 0 error）。
- 第 1 章《小猪的新房》骨架：**完成**（`dialogue_ch1.csv` 116 节点 / 21 选项，CSV 导入管线 `%#D`）。
- T-04 运行时对话 UI：**已关闭（2026-11-04 修复合入并推送，2026-11-06 BACKLOG 归档移入「近期已完成」）**。四个提交 FF 合入 `main`（`fd1a396` → `e9b7d09`），源分支 `task/T04-playmode-input-tests` 已按用户指示删除；推送已完成，本地 `main` 与 `origin/main` 对齐。历史链条：~~已验收~~ → 验收结论被实测推翻（2026-11-03）→ 逐例修复 → 复测符合预期。A1 编译与 EditMode 31/31 仍成立，但用户 Play 实测「空格 / ↑↓ / 长按 / 抖动 / 琥珀描边 / 水彩一项都没体验到」。根因：`DialogueTest.unity` 是四个场景里唯一没有 `EventSystem` 的（`SetupDialogueScene.cs:68` 用 `NewSceneSetup.EmptyScene`，三个沙盒用 `DefaultGameObjects` 自带）→ UI Toolkit 指针事件整条断掉 → 「点击对话框推进」「点击选项」全死，而 `Shake()` 只在选项点击分支里调用，玩家卡在 `a01`，首个选项节点 `a03` 从未出现，连锁导致高亮 / 描边 / ↑↓ 全部无从体验。
  - ~~键盘路径本身没问题：四道闸门已逐条查证（场景内无锁定源），唯一前提是 Game 视图焦点。~~ **此结论已被用户复测推翻**（见下一条）：那句「场景内无锁定源」只对 `DialogueTest` 成立，「这个场景没有锁」不等于「锁与对话不会同时存在」。
  - **缺陷二（2026-11-03 复测暴露，已修 `7505ade`）：沙盒场景里 NPC 对话的键盘全灭**。`NpcInteractable.cs:80` 为「对话期间不许走动」上 `InputLock.Lock()`，而 `DialogueUI.cs:278` 把任何锁都当成「玩家什么都不该操作」直接 return → 空格推进 / ↑↓ 选项 / 长按快进全被对话自己刚上的锁挡死；点击回调（`:544`）不读这把锁，故表现是「点得动、按不动」且 Console 零报错。只有沙盒发病：`DialogueTest` 靠 `autoStart:1` 起对话、场景里没有 NPC，从不进锁态；三个沙盒全是 `autoStart:0`、对话一律经 NPC 起。修法 = `InputLock` 记来源（`InputLockSource { Cutscene, Dialogue }`），DialogueUI 只挡非对话来源，其余消费者照读 `IsLocked`（不许走动的行为不变）。
  - **教训（第二轮）**：与移动平台无关 —— 曾按「是不是 bc3adfa / 75c9469 那笔跨平台重构改坏的」查证并否证（键盘读取仍在 `#if ENABLE_INPUT_SYSTEM` 分支里）。真正的坑是**同一把全局锁被两个组件按不同含义使用**：查输入问题时先问「谁在锁、这把锁是不是被检查方自己上的」。
  - **水彩质感确认为未实装**（无 UXML/USS），不是「装了没生效」，勿与真 Bug 混报。
  - 已修（2026-11-03 桥恢复后）：生成脚本复用 `SetupSaveUi.EnsureEventSystem()`（`962dc08`）+ **已入库场景实际装配落盘**（`cc8ce88`，80 行新增 / 0 行删除）；强制重编译 0 错误、EditMode 31/31 回归通过。未走菜单执行是因为 `SetupDialogueScene` 结尾的 `DisplayDialog` 模态框会挂住桥侧编辑器线程，改用反射调同一个装配方法。
  - 复测结果（2026-11-03 用户反馈，2026-11-04 落账）：①`DialogueTest` 的点击流程（点击推进 → `a03` 选项 → 灰显抖动）与 ②`Sandbox` 的 NPC 键盘（按 E 开对话 → 空格 / ↑↓ / 长按）**均与预期一致**，两条人工项已在 `BACKLOG.md` 勾选。仍只有玩家能判的：真机手感节奏、0.4s 阈值是否跟手、抖动幅度与琥珀描边观感。
  - **教训**：§7.3 那类「反射绕过输入层」的证据只能证明画面装配，不能证明玩家能操作；交付报告的验收表必须区分这两层。
  - **这一层已经补上了（2026-11-04，`c502589`）**：`Assets/_Project/Tests/PlayMode/` = `MRS.Tests.PlayMode.asmdef` + `DialogueInputPlayModeTests`（8 个 `[UnityTest]`，`InputTestFixture` 注入真实键鼠事件，走 `DialogueUI.Update` 与 `EventSystem` 拾取两条玩家链路，只用公开 API 断言玩家看得见的输出）。缺陷一（EventSystem/`InputSystemUIInputModule`）与缺陷二（`Dialogue` 来源锁放行对话键）各有一道回归闸门，再犯会直接跑红。用例映射与四条时序约定见 `docs/60-执行/03-测试与QA规范.md` §3.7-3.8。
  - **写 PlayMode 输入测试必须知道的几条（踩过才知道，别再重新发现）**：① 选项跟正文一起建进元素树，抢在 `Typewriter` 打完之前按确认会先撞「补全整句」分支，且末字与 `_typing` 清零差一帧 → 要轮询到连续两帧文本不变；② 一次跑批只重载一次域，**设备状态跨用例复用**，上个点击用例留下的指针位置会在新场景里补发 `PointerEnter` 把默认高亮挪走 → 用例开头 `ParkPointer()`；③ `PanelSettings` 走 ConstantPhysicalSize 缩放时面板坐标与屏幕像素约 1.97:1 且 y 轴反向 → 注入点要现算比例换算，否则是「假失败」；④ `SaveSystem` 是 `DontDestroyOnLoad` + 120 秒自动存档，进场景后必须关掉它的 GameObject，否则会覆盖开发机上的真实 `save_auto.json`。

- **输入系统事实**：`ProjectSettings.asset:683 activeInputHandler: 1` = 只启用 Input System Package → **禁止使用 `UnityEngine.Input`**（运行时抛异常）。
- **asmdef 事实**：`MRS.Core.asmdef` 已加 `Unity.InputSystem` 引用（自定义 asmdef 不会自动获得 autoReferenced 包程序集；证据：`MRS.Core.rsp` 265 条引用里没有它）。
- **待办 P1**：心尘（Dust，上限 20）无存档字段、数据字典也无键 → 接心尘系统前必须先补 `90-技术规范/01` + SaveData v2 + 迁移器。UI 侧已留 `DialogueUI.SetHeartDust(int)`。
- **待办 P1**：全灰选项节点会让玩家卡死，建议并入 `DialogueGraph.Validate()` 做内容校验。
- 沙箱仍禁止启动 Unity / 调用编译器 → **A1 永远只能由用户本机验证**，不得臆造。

## 用户协作偏好

- 自主推进、无需逐项确认；完成后自行验证优化。
- 设计「灵魂先行」：世界观→玩法→设计原则。
- 中文沟通，技术细节详尽、善用表格。
- 排期一律按「个人 + 多 AI 工具协作」，不按团队规模假设。
- 技术栈默认 Unity，不因成本/特性差异建议换引擎（含 unity-mcp 生态价值）。

## 已知受保护残留（Known Protected Residue）

- `unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/Setup/SetupURP2D.cs` 第 11、16 行仍含旧 `Docs/` 路径注释（第 11 行指向 `Docs/30-技术/03-Unity技术栈方案（个人AI开发版）`，第 16 行指向 `Docs/90-技术规范/02`）。因 `AGENTS.md` §7 硬约束「不改 MRS.EditorTools/」，本批次（P3，2026-11-02）未予修正，登记为已知受保护残留；待未来解除该约束或统一处理路径引用时一并修正。
- 本批次扫描（含 `git grep` 全仓 `.cs`/`.md`）未发现其他同类受保护残留（其余旧 `Docs/` 注释已于 P2 在 `MRS.Core` 内修正，不在 `MRS.EditorTools/` 下）。

## 阶段 B 交付与公共记忆治理状态（2026-11-22 同步）

- **公共记忆唯一化**：`memory/MEMORY.md`（长期）+ `memory/YYYY-MM-DD.md`（每日）是唯一公共记忆落点；AI 工具私有记忆禁止规则见 `AGENTS.md` §1/§1.1/§1.2/§1.2.1。`TG-MEMORY-GOVERNANCE-01` 已把三份工程内私有记忆中的 8 条有效知识迁移到 `memory/2026-11-22.md`，详细盘点、对照表、自动写入检查与清理结果以该文件为准。
- **B-G2 正式交付**：PR #3 已从 Draft 转 Ready 并在服务端合并，合并提交 `a78a6e1c72fcd4c04b1e969eb419d765ff85e093`；35 个证据文件进入远程 main，本轮只读复核 `deliverables/phase-b-evidence/` 共 35 个文件，`MANIFEST.sha256` 34/34 校验通过。B-G2 本地/远程分支、远程 `chore/unified-public-memory-governance`、残留远程跟踪引用均已清理；本地与远程当前仅保留 main。任务文本中「本地 main=`5ef7a9d`、远程 main=`a78a6e`」是下达时快照；本轮执行基线为本地 main 与 origin/main 同为 `a78a6e`，未执行 pull/reset/clean/stash。
- **B-G1 与验收口径**：第②项真实基线失败补证已执行并归档至 `deliverables/phase-b-g1-supplement/`（4 个文件）；第①、③项在当前扫描器下仍为 `TECHNICALLY_BLOCKED`。93/93 保持「有条件通过」，不得改写为无条件通过。
- **扫描器版本（2026-11-22 历史状态，已由下条取代）**：当时实际运行 RuleVersion 仍为 `guard-public-memory-readonly/1.1-fix`；已批准目标 `guard-public-memory-readonly/1.2-c1c3` 尚未实施（B-D2 / VERSION_PENDING）。当时工作树扫描器未提交修改 SHA256 `98103889aad53513b271b32357f69aa93deaadde3053301124e1da6b4ee167f5`，该状态不得描述为当前事实。
- **扫描器版本（2026-11-28 CLEAN-05 当前状态）**：`tools/guard-public-memory-readonly.ps1` 实际 RuleVersion 为 `guard-public-memory-readonly/1.2-c1c3`，A/B/C/D 真实回归在 Windows PowerShell 5.1 下 19/19 通过，B-D2 已按本地受控提交前验证关闭。脚本修改前 SHA256 `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`，最终提交前文件 SHA256 同值（回归通过无需代码修复）；Git commit SHA 见 CLEAN-05 交付报告，不在文件内自引用。该状态不等于已推送/已合并；阶段 C/D/E 未授权。详见 `memory/2026-11-28.md` 与设计文档 17 §17.1。
- **轻量归档 CI 设计历史（未实施）**：B-G2-R5 提出独立 Python 标准库验证器、四层分离、Git blob 哈希、`pull_request` 触发、最小 token 与相对路径日志；R5-D1 增加六个信任边界方向（验证器来源、evidence-anchor 不可变信任锚、PR 上下文与 checkout、触发与三态、NUL 分隔 Git 解析、fail-closed 退出码/日志），并列出 main 无分支保护、无 Required Checks、正则漏报与 13 份路径隐私等残余风险。两者均为设计记录，尚未获代码实施授权，不得当作已上线能力。
- **治理基础设施历史快照（2026-11-21）**：当时个人 Free + 私有仓库无法使用 protected branches；Actions 可用但无活动工作流、无自托管 runner，Unity 门禁因本机许可与 Unity 6 支持不足而停用。该快照未在本轮重新核验账号/配置，不作为当前事实。
- **宿主自动记忆**：工程内没有发现自动写入私有记忆的脚本或配置；宿主级自动持久化在任务范围内无法关闭或验证，状态 `AUTO_PERSISTENCE_UNKNOWN`，不得宣称已永久禁用。防止重新生成的措施见 `memory/2026-11-22.md`。

