# AGENTS.md — 《明日神明 / Tomorrow's Gods》 AI 协作通用入口

> 本文件是仓库根的**工具无关**入口。任何 AI 工具（WorkBuddy / Qoder / Cursor / Claude Code / 等具备代码与文件访问能力的客户端）在动手前都必须先读本文件，再读 `memory/MEMORY.md`（长期记忆）与 `memory/YYYY-MM-DD.md`（每日日志）。

## 0. 项目一句话
一款关于梦想、遗憾与希望的「现实 × 梦境」双界生活冒险 RPG。独立开发（1 人）+ 多 AI 工具协作。引擎锁死 Unity 6.3 LTS + URP 2D Renderer（2.5D 水彩绘本风），5 章，PC(Steam)+Steam Deck 单一平台，定价 ¥48/¥78。

## 1. 共享记忆协议（最重要）
- **长期记忆**：`memory/MEMORY.md`（项目权威状态、约束、进度、审计结论）。
- **每日日志**：`memory/YYYY-MM-DD.md`（追加式；当天没有就新建，不要覆盖旧日志）。
- **规则**：每次开工先读这两处；完成 substantive 工作后，把要点追加到当天日志。本仓库下的 `.workbuddy/memory/` 仅是 WorkBuddy 本地运行态，**不是权威来源**。

## 2. 设计红线（违反即打回）
1. 主角永远不是天选之子，没有隐藏血统，故事发生在配角身上。
2. 没有惩罚性失败（无 Game Over、无体力、无抽卡、无战斗数值）。
3. 战斗是「共鸣对决」：靠理解、倾听、举证化解心结，绝不挥拳。
4. 时间必须流动：每次章节跳跃必须包含「一次失去」与「一次得到」。
5. 绝不出现真实人物姓名、宗教布道及纯黑纯白高对比画面。

## 3. 技术实现纪律（不可摆动）
1. 引擎版本锁死 Unity 6.3 LTS（6000.3.x），**永不升级**到发布。
2. 同图异层靠「表现层替换」（排序组 + Sprite 切换 + 2D 光照 + 0.8s 交叉淡入 + 局部 UV 呼吸），**绝不做顶点变形**。
3. AI 工具只在分支上工作，产出必过编译；禁止删除资产；任务前打 `git tag backup/YYYY-MM-DD`。

## 4. 协作纪律
- **每任务 = 一分支 = 一 PR**；任务前 `git tag backup/YYYY-MM-DD`（Unity 工程崩了能回退）。
- **禁止删除资产**：需删除由人类手动执行。
- **C# 必过编译**（零容忍）；改动走分支便于 review 与回滚。
- **unity-mcp（CoplayDev, MIT）是工具无关的桥**：任何 MCP 客户端可接入，让 AI 直接操作 Unity 编辑器（场景 / 脚本 / 测试 / 构建）。各工具的 MCP 配置文件位置不同（如 WorkBuddy 的 `~/.workbuddy/mcp.json`、Cursor 的 `.cursor/mcp.json`），但 server 地址均为 `http://127.0.0.1:8080`。
- **涉及 Unity 操作先按 `tools/unity-channel-runbook.md` 探测通道**：先 mcp、不可用即转 unity-cli（batchmode），两者都不可用才上报阻塞，不得直接判"环境阻塞"。详见该 runbook。
- **五维心灵键名唯一正确**：`courage / tenderness / knowledge / protection / childlike`，禁用 `warmth / guardian / gentle`。
- **文档格式红线**：所有 `.md`/`.csv`/`.cs` 必须 CRLF（`git config core.autocrlf=true` 已设，详见 `docs/00-项目规则规范.md`）。

## 5. 目录结构（小写，已规范化）
- `docs/`：所有设计 / 设定 / 规范文档（不打包进游戈）。完整索引见 `docs/00-文档地图.md`。
- `unity-project/`：Unity 工程根目录（用 Unity Hub 打开这里）。
- `concept-art/`：概念图原图（AI 生成基准，不入库、不直接入包）。
- `tools/`：外部工具脚本（Python 等）。
- `memory/`：共享记忆（本文件 + MEMORY.md + 每日日志）。
- 根级另有 `.gitignore`、`.gitattributes`、`README.md`。

## 6. 红线自检（每次交付后必做）
> 一句话自检：**本次输出是否违反了上述任何一条红线？** 若违反，立即说明并修正。

## 7. 硬约束（Hard Rules）
- **禁止直接 push main**：所有改动必须走「分支 + PR」流程，经人类 review 合并；AI 工具不得直接推送 `main` / `master`。
- **敏感内容需人工审批**：涉及 `README.md`、冻结基线（freeze baseline）、五条设计红线及其相关表述的修改，**必须人工审批后方可提交**，AI 工具不得擅自落地。
- **提交纪律（commit discipline）**：
  - 一个 commit 一个意图（one intent per commit）；
  - 重命名（rename）与内容修改（content change）必须分开提交；
  - **禁止 `git add -A`**：只 `add` 明确的文件，避免误带未跟踪 / 设备名文件入库。
- **设备名文件禁止入库**：`nul` / `con` / `aux` / `prn` / `com1`–`com9` / `lpt1`–`lpt9` 等 Windows 设备名文件**绝不入库**（即便未跟踪也不要 `git add`）。
  - Windows 下删除设备名文件用长路径前缀：`` `del \?\D://Work//GitHub//Tomorrow-s-Gods//nul` ``（通用形式 `` `del \?\<绝对路径>` ``）。

## 8. 文件角色约定（等价物映射）
> 为避免与通用 AI 协作模板（如 CLAUDE.md / Cursor 规则）里的术语混淆，明确本项目对以下「角色文件」的仓库落点；**不另建根级等价文件**。

- **PROJECT-CONTEXT（长期记忆 / 架构底色）** = `memory/MEMORY.md`（长期项目记忆）+ `docs/00-文档地图.md`（文档索引）。不另建根级 `docs/PROJECT-CONTEXT.md`。
- **HANDOFF（交接 / 审计）** = `docs/00-交接报告.md`。不另建根级 `HANDOFF.md`。
- **BACKLOG（任务）** = `BACKLOG.md`（索引快照）+ GitHub Issues（真源；无远程时本文件暂作真源）。
- **CHANGELOG（变更审计）** = `CHANGELOG.md`（Keep a Changelog 结构）。
- 通用入口仍为 `AGENTS.md`（本文件）与共享记忆 `memory/`；映射详情见 `docs/00-文档地图.md` 关键速查。
