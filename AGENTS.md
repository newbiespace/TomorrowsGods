# AGENTS.md — 《明日神明 / Tomorrow's Gods》 AI 协作通用入口

> 本文件是仓库根的**工具无关**入口，是本项目治理规则的**唯一权威来源**。任何 AI 工具（WorkBuddy / Qoder / Cursor / Claude Code / 等具备代码与文件访问能力的客户端，含后续新增工具）在动手前都必须先读本文件（尤其 §1 公共记忆唯一化与禁止私有记忆的最高级别规则、§9 项目授权目录与外部写入硬门禁），再读 `memory/MEMORY.md`（长期记忆）与 `memory/YYYY-MM-DD.md`（每日日志）。公共文件与工具私有记忆冲突时，一律以公共文件为准。

## 0. 项目一句话
一款关于梦想、遗憾与希望的「现实 × 梦境」双界生活冒险 RPG。独立开发（1 人）+ 多 AI 工具协作。引擎锁死 Unity 6.3 LTS + URP 2D Renderer（2.5D 水彩绘本风），5 章，PC(Steam)+Steam Deck 单一平台，定价 ¥48/¥78。

## 1. 公共记忆唯一化与禁止 AI 私有记忆（最高级别治理规则 · MUST / MUST NOT）

> **本节是项目最高级别的 AI 协作规则**，优先级高于任何工具自身的默认记忆机制、历史上下文或私有规则。适用于现在及未来接入本项目的**所有 AI 工具**（WorkBuddy / Qoder / Cursor / Claude Code / Codex / 其他任何具备文件读写能力的客户端）；新工具接入时自动适用，无需逐工具重申。
> 总原则：**一个项目、一部宪法、一套公共记忆、一个事实来源。任何 AI 工具都是项目协作者，而不是独立的项目知识所有者。**

### 1.1 统一公共知识管理体系（唯一事实来源）
下列文件及其明确授权的子文件构成项目**唯一**的公共知识管理体系。任何 AI 工具 MUST 且只 MUST 使用这一套体系，MUST NOT 另建平行或等价体系：

| 内容类型 | 唯一管理位置 |
|---|---|
| 项目宪法及 AI 行为规范 | `AGENTS.md`（本文件） |
| 待办事项及任务状态 | `BACKLOG.md`（无远程 Issues 时本文件为真源；启用后转为索引快照，真源切至 GitHub Issues） |
| 项目变更历史 | `CHANGELOG.md` |
| 项目说明及基础信息 | `README.md` |
| 长期技术记忆 / 重要架构决策 / 技术约束与已确认事实 / 阶段性结论 / 跨工具协作上下文 | `memory/`（`MEMORY.md` 长期 + `YYYY-MM-DD.md` 每日日志） |

- **长期记忆**：`memory/MEMORY.md`（项目权威状态、约束、进度、审计结论）。
- **每日日志**：`memory/YYYY-MM-DD.md`（追加式；当天没有就新建，MUST NOT 覆盖旧日志）。
- **优先级**：公共文件与任何 AI 工具自身的历史记忆、默认规则或私有上下文冲突时，MUST 以公共文件为准。
- 若现有文件已对职责作出更细致划分，MUST 优先遵循现有约定，MUST NOT 擅自改变。
- 所有 AI 工具开工前 MUST 优先读取相关公共文件（见 §1.5）。

### 1.2 禁止 AI 工具私有记忆（MUST NOT）
任何 AI 工具 MUST NOT 在项目目录内创建、写入、更新或维护工具私有记忆、私有上下文、私有规则副本，或其他仅供自身使用的知识库。以下行为一律禁止：
1. 创建 AI 工具专属记忆目录；
2. 创建 AI 工具专属项目记忆文件；
3. 将项目决策、技术方案、任务进展、待办事项或重要上下文写入工具私有存储；
4. 将公共记忆复制到工具私有目录，并将其作为后续工作的独立事实来源；
5. 通过私有记忆机制绕过、覆盖或替代公共治理文件；
6. 未经授权自动生成工具专属规则、记忆、索引或上下文持久化文件。

禁止的目录和文件包括但不限于：`.workbuddy/`（含 `.workbuddy/memory/`）、`.workbuddy-ai/`、`.qoder/`、`.qoder cn/`、`.claude/` 中的项目私有记忆或规则副本、`.codex/`、`.cursor/` 中的项目私有记忆或规则副本，以及其他名称或格式但实际用途为 AI 工具私有记忆的目录与文件。
**禁止范围按实际用途判定，不限于目录名称；MUST NOT 通过改名、改文件格式或更换目录规避本规则。**

对已存在的历史私有记忆（如 `.workbuddy/memory/`、`.workbuddy-ai/memory/`）：MUST 认定其为私有记忆，MUST NOT 继续写入，MUST NOT 作为高于公共文件的事实来源。用户已于 2026-11-19 正式裁定：项目仓库内所有 AI 私有记忆**全面禁止**，此前"保留 `.workbuddy/memory/`"的例外已作废；历史私有记忆应按 §1.2.1 统一流程迁移有效知识后清理。AI 工具仅在获得明确授权的执行轮中按 §1.2.1 流程清理；未获授权时 MUST 保留并报告，MUST NOT 擅自删除工具配置或其他有效数据。

### 1.2.1 AI 私有项目记忆全面禁止（2026-11-19 用户正式裁定 · 强制条款）

> 用户已裁定：项目仓库内**所有 AI 工具私有项目记忆完全禁止**，覆盖此前任何保留例外。以下为强制规则（MUST / MUST NOT），基于**实际用途**判定，防止工具更名或目录变体绕过治理。

1. 所有 AI 工具 MUST NOT 在项目仓库内创建、写入、维护项目级私有记忆。
2. MUST NOT 创建 Workspace Memory、Project Memory、私有知识库、会话知识副本，或其他任何具有相同用途的存储（无论目录名、文件名或格式）。
3. 项目级事实、决策、任务进度与长期知识 MUST 写入公共文件（`AGENTS.md` / `memory/` / `BACKLOG.md` / `CHANGELOG.md` / `README.md`），MUST NOT 只存入工具私有位置。
4. AI 工具 MUST NOT 将任何私有记忆作为项目事实来源；与公共文件冲突时一律以公共文件为准。
5. 任何工具 MUST NOT 将公共记忆复制到自己的私有目录并继续维护副本；一旦发现此类副本，按本条流程迁移后清理。
6. 历史私有记忆 MUST 按统一治理流程处理：先核验内容 → 仅将有效、可核实、有长期价值的**独有**知识追加迁移进公共记忆 → 确认重复/过期/会话噪声的不重复迁移 → 清理已完成迁移的文件及空目录；敏感凭据 MUST NOT 进入公共记忆。
7. 新工具接入项目时，MUST 先核验其是否会自动创建私有记忆；无法关闭该功能的，MUST 禁止其在本项目工作区使用该功能，并明确报告技术限制。
8. 私有记忆目录与文件的判定 MUST 基于实际用途（是否为工具专属、是否为项目级长期知识、是否跨会话复用、是否为公共记忆副本），MUST NOT 仅因目录名白名单、文件类型白名单或工具配置身份就判定安全。工具目录变体（含更名、大小写/空格变体、未知新工具目录）同样适用。
9. 阶段 B 只读扫描器 MUST 持续检测常见及新出现的 AI 私有记忆目录；新增私有记忆 MUST NOT 因目录白名单或文件类型白名单被判安全（见 §7 与扫描器治理要求）。
10. 无法读取内容、超限或受限格式的候选文件 MUST 保留盲区与待确认状态，MUST NOT 被白名单直接宣布为安全。

### 1.3 公共记忆写入规则
AI 工具在工作中产生需要跨会话、跨工具保留的信息时，MUST：
1. 判断信息是否具有长期项目价值。
2. 按 §1.1 表格确定应写入的公共文件。
3. 将经核实的信息写入对应公共文件，保留原有有效信息和历史记录。
4. MUST NOT 为方便自身后续使用而另建私有记忆。
5. 对尚未确认的信息 MUST 明确标注「待确认」，MUST NOT 将推测写成项目事实。

不同 AI 工具可共同维护公共记忆，但 MUST 遵守现有文件结构、命名规范、版本管理与变更追踪要求。无法判断应写入哪个文件时，MUST 先提出说明，MUST NOT 自行创建私有记忆作为替代。

### 1.4 工具运行配置 ≠ 私有记忆（区分规则）
本规则禁止的是 AI 工具私有记忆及私有知识管理体系，MUST NOT 错误扩大为禁止所有工具运行配置：
- 工具正常运行必需的临时缓存、运行状态、日志及系统生成文件，不当然属于私有记忆；
- 为工具提供项目专属规则的文件，如与 `AGENTS.md` 内容重复、形成独立规则来源或造成治理分叉，MUST NOT 擅自创建；
- 工具要求特定入口文件时，MUST 优先采用该工具支持的方式直接读取或引用 `AGENTS.md`，MUST NOT 维护独立规则副本；
- 工具无法直接读取公共规则时，MUST 明确报告兼容性限制并等待项目授权，MUST NOT 自行建立另一套记忆体系；
- MUST NOT 擅自删除已有工具配置、运行数据或其他未知用途文件。

任何工具配置如需新增，MUST 先确认用途并取得项目授权。

### 1.5 启动时强制检查（每次开工必做）
1. 定位项目根目录。
2. 读取 `AGENTS.md`，确认项目宪法。
3. 读取与当前任务相关的 `README.md` / `BACKLOG.md` / `CHANGELOG.md`。
4. 检查 `memory/` 中与当前任务相关的公共记忆。
5. 检查是否存在 AI 工具私有记忆目录或文件。
6. 确认本次工作不会创建、更新或依赖私有记忆。
7. 确认本次所有输出路径（含临时目录、构建产物、日志、截图、测试结果）都落在 §9 授权写入根内；项目外路径未经 §9.3 逐次授权即判 `BLOCKED`。

发现私有记忆时：MUST NOT 继续向其中写入项目知识；MUST NOT 将其作为高于公共文件的事实来源；MUST NOT 擅自删除；MUST 识别其实际用途并报告发现结果；若其中包含尚未进入公共记忆的重要项目知识，MUST 提出迁移建议，经核实后纳入公共记忆。

### 1.6 违规处理
AI 工具 MUST NOT 以下列理由违反本规则：工具默认启用了自动记忆；工具认为私有记忆更方便；为减少重复读取公共文件；为提升工作效率；工具默认要求创建专属配置目录；工具自身的其他默认行为或产品设计限制。

工具若无法关闭某项自动私有记忆功能，MUST 如实报告并说明影响范围，MUST NOT 宣称已实现完全禁止。对工具无法控制的外部账户级记忆，MUST 与项目目录内私有记忆明确区分，MUST NOT 用其建立与公共知识冲突的事实来源。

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

### 4.1 多 AI 并行协作与文件认领保护（项目级治理要求 · MUST / MUST NOT）
> 本节为多 AI 工具在同一仓库并行工作时的强制规则，与 §1 同为项目级治理要求。认领与任务状态**复用 `BACKLOG.md` §任务领取流程**，MUST NOT 另建私有任务系统、私有看板或锁文件。多个 AI 可并行工作，但 MUST NOT 相互覆盖、各自保存独立项目记忆，或形成互相冲突的项目事实。

1. **唯一主执行 AI**：每个任务 MUST 明确唯一主执行 AI（主执行者）；同一任务 MUST NOT 由两个 AI 同时以主执行者身份改动。
2. **改前检查**：开始修改前 MUST 检查 Git 工作区状态（`git status --short`）与目标文件的当前内容/状态。
3. **公共文件并发检查**：涉及 `AGENTS.md`、`memory/`、`BACKLOG.md`、`CHANGELOG.md` 等公共文件时，MUST 检查是否有其他任务正在修改（查 `BACKLOG.md`「进行中」认领栏 + 未提交 diff）。
4. **禁止并发覆盖**：两个 AI MUST NOT 同时覆盖同一公共文件。
5. **他人未提交改动**：发现其他会话产生的未提交修改时，MUST NOT 擅自覆盖、回滚、删除，也 MUST NOT 将其纳入自己的提交。
6. **归属不明即停**：无法确认文件归属时，MUST 停止修改并报告，MUST NOT 猜测后继续。
7. **追加式/精确局部修改**：公共记忆 MUST 采用追加式或精确字符串局部修改（Edit）；MUST NOT 基于过期内容整文件覆盖（如读取后 Write 整个文件）。
8. **交接写入公共记录**：任务交接 MUST 写入公共记录（`memory/YYYY-MM-DD.md` 与 `BACKLOG.md`），MUST NOT 只留在会话或私有记忆中。
9. **完成核对范围**：每项任务完成后 MUST 核对自身修改范围（`git status` + `git diff`），确保未混入其他会话的改动。

**认领落地**：沿用 `BACKLOG.md` §任务领取流程——在「进行中」登记任务编号 / 主执行 AI / 分支，完成后移入「近期已完成」并附 commit hash；以此作为唯一认领事实来源。无远程 Issues 时 `BACKLOG.md` 为真源。

### 4.2 Git 生命周期自动闭环（项目级治理要求 · MUST）
> 项目唯一维护者已授权：AI 开发任务在满足安全与治理要求后，MUST 自动完成完整 Git 生命周期，不要求维护者反复提醒清理。

1. **短生命周期分支**：功能开发 MUST 优先从最新 `main` 创建开发分支；原则上一个任务对应一个开发分支和一个 PR。
2. **自动闭环**：验证通过后 MUST 自动完成提交、Push、PR、技术审查、正式 Merge、主线验收，以及合并后分支与临时 worktree 的安全清理。
3. **自动清理准入**：仅当成果已完整保留于 `main`、无独有未提交文件、无开放依赖、无进程占用且必要验收通过时，才允许清理；否则 MUST 保留该对象并报告具体阻断。清理 MUST 使用正常命令（如 `git branch -d`、正常 worktree 移除、普通远端分支删除），禁止 `--force`、force push、`git clean` 与破坏性 `reset`。
4. **例外保留**：未提交或未合并的独有成果、原工作区受保护文件、被 Unity 或其他进程占用的环境、存在真实测试/安全/治理阻断的对象、明确标记为需保留的特殊验收环境，MUST 保留，不因自动化名义删除。
5. **不降低安全标准**：自动化 MUST NOT 绕过服务端门禁、伪造 Review Approval 或降低测试/审查要求；无独立人工 Approval 时如实标注为 AI 辅助技术审查。
6. **记忆与记录**：AI 工具 MUST NOT 写入私人持久化记忆或持久化工作日志；任务状态与交接 MUST 仅写入 `AGENTS.md` / `memory/` / `BACKLOG.md` / `CHANGELOG.md` / `README.md` 等公共治理文件。

## 5. 目录结构（小写，已规范化）
- `docs/`：所有设计 / 设定 / 规范文档（不打包进游戈）。完整索引见 `docs/00-文档地图.md`。
- `unity-project/`：Unity 工程根目录（用 Unity Hub 打开这里）。
- `unity-project/Builds/`：**唯一**的构建与人工验收产物落点（已被 gitignore）；历史残留清理后，项目外不再保留任何 Player / 测试工程副本。
- `concept-art/`：概念图原图（AI 生成基准，不入库、不直接入包）。
- `tools/`：外部工具脚本（Python 等）；路径门禁 `guard-project-write-boundary.ps1` 与本地门禁 `ci-local-gate.ps1` 均在此。
- `tools/.tmp/`：门禁与测试的**仓库内**受控临时目录（已 gitignore）；禁止改用系统 Temp（见 §9）。
- `memory/`：**唯一**的公共记忆目录（长期记忆 `MEMORY.md` + 每日日志 `YYYY-MM-DD.md`），所有 AI 工具共享；禁止另建工具私有记忆，详见 §1。
- 根级另有 `.gitignore`、`.gitattributes`、`README.md`、`BACKLOG.md`、`CHANGELOG.md` 等公共治理文件（完整职责见 §1.1 与 §8）。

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

## 9. 项目授权目录与外部写入硬门禁（项目级治理要求 · MUST / MUST NOT）

> 本节与 §1、§4.1、§4.2 同为**项目级治理要求**，优先级等同于其他治理章节；不得被任何工具默认输出目录、临时目录约定或"测试需要"理由覆盖。
> 起因：历史上 AI 开发工具在项目根目录之外创建了 `D:\TGWorkspace`、`D:\TGDev*`、`D:\GitHub\Builds` 等隔离工程与构建产物，累计数 GB、数万文件，且无明确路径授权记录（TG-MAINT-03）。

### 9.1 唯一默认授权写入根

- **授权写入根 = 正式项目仓库根目录**，由 `git rev-parse --show-toplevel` 取得并规范化，当前为 `D:\GitHub\Tomorrow-s-Gods`。
- 所有 AI 工具、WorkBuddy、Unity 自动化脚本、辅助脚本、测试驱动产生的文件 **MUST** 位于该根目录之内，包括但不限于：源码、测试脚本、Unity 测试工程、Player 构建、`Library`、`Temp`、`Logs`、`Results`、`Screenshots`、临时脚本、诊断文件、报告、备份、Git worktree、自动生成的缓存。
- **MUST NOT** 以"临时文件 / 缓存 / 测试产物 / 可再生"为理由在授权根之外写入任何文件或目录。

### 9.2 项目外写入一律禁止

以下位置默认禁止创建任何新文件或目录（示例非穷举，规则适用于所有授权根之外的位置）：`D:\TGWorkspace`、`D:\TGDev*`、`D:\TGAccept*`、`D:\GitHub\Tomorrow-s-Gods-*`、`D:\GitHub\Builds`、`D:\` 根目录、`%TEMP%`、`%TMP%`、`%USERPROFILE%\Downloads`、`%LOCALAPPDATA%`、`%APPDATA%`、其他用户目录与系统临时目录。

**MUST NOT** 通过以下方式绕过：PowerShell 临时目录、Python `tempfile`、系统 Temp、Git worktree、Unity 自动化脚本、Docker volume、junction / symlink、工具自身默认输出目录、后台任务或其他 AI 工具代为创建。

- **临时文件与系统 Temp 同样受限**：测试夹具、隔离目录、诊断输出 **MUST** 落在授权根内的受控目录（如 `tools/.tmp/`，已 gitignore），**MUST NOT** 使用 `[System.IO.Path]::GetTempPath()` 等系统临时目录作为默认输出位置。
- **Git worktree 路径受限**：worktree **MUST** 建在授权根内（如 `unity-project/Builds/worktrees/` 或仓库内其他受控目录），**MUST NOT** 建在 `D:\` 根、`D:\GitHub\` 同级或任何项目外位置。
- **Unity 相关路径受限**：`Library` / `Temp` / `Logs` / `Build` / `Builds` / Player 输出 / 截图 / 测试结果 **MUST** 全部落在授权根内（`unity-project/` 及其 gitignore 目录）。`unity-project/Builds/` 是构建与人工验收产物的唯一落点。
- **Unity Player 的 `persistentDataPath` 默认位于用户目录**：没有针对该具体路径的授权，**MUST NOT** 启动会创建该目录或写入数据的测试 Player。可行时优先用启动参数把存档根重定向到授权根内，并如实标注验证状态。

### 9.3 外部路径例外授权机制

只有用户**明确批准具体绝对路径**，才能在项目外创建文件。每次授权 **MUST** 明确：① 完整绝对路径；② 创建目的；③ 允许生成的内容；④ 预计空间占用；⑤ 使用期限；⑥ 清理条件。

- "允许开发""允许测试""执行 TG-DEV-XX"等笼统表述 **MUST NOT** 被解释为项目外路径授权。
- 一次路径授权 **MUST NOT** 被解释为永久授权，也 **MUST NOT** 外推到同级或子目录。
- 未获授权的写入需求 **MUST** 判定为 `BLOCKED_EXTERNAL_PATH_NOT_AUTHORIZED` 并停止。

### 9.4 写入前强制检查（fail-closed）

任何写操作开始前 **MUST**：① 获取真实仓库根目录；② 获取目标文件完整路径；③ 规范化目标路径；④ 检查是否在授权根内（按目录分隔符做边界比较，防止同前缀目录逃逸）；⑤ 检查授权根到目标之间每一级是否存在 junction / symlink / reparse point，并确认最终物理路径未逃逸授权根。

任何一项无法确认，**MUST** 立即停止写入并标记 `BLOCKED_EXTERNAL_PATH_NOT_AUTHORIZED`，**MUST NOT** 猜测放行。

- 可执行门禁：`tools/guard-project-write-boundary.ps1`（退出码 0=PASS，1=BLOCKED，2=参数/环境错误）；回归测试 `tools/tests/guard-project-write-boundary.tests.ps1` 与 `tools/tests/ci-local-gate.boundary.tests.ps1`。
- 该门禁已接入本地开发检查入口 `tools/ci-local-gate.ps1` 的写入边界预检步骤（**fail-closed**：门禁缺失或任一目标 BLOCKED 即阻断，不启动 Unity、不创建输出目录；覆盖日志/测试 XML/Builds/Library/Temp），并接入 `BuildScript.cs` 构建前输出路径校验（目标必须落在 `unity-project/` 内）。

### 9.5 自动化与历史脚本

- **自动化工具适用同一规则**：Unity 构建脚本、Player 驱动脚本、CI 脚本、测试驱动、后台任务 **MUST** 遵守本节；**MUST NOT** 递增 `TGDevXXPlayer` 目录，**MUST NOT** 未经批准创建第二份 Unity 工程副本。
- **历史归档脚本不可执行**：`deliverables/tgdev-history-evidence*/` 内的历史构建/探针脚本仅供审计与追溯，**MUST NOT** 直接执行；重新使用前 **MUST** 先移除历史外部路径并通过 9.4 门禁。历史脚本中出现过的路径文本 **MUST NOT** 构成任何外部路径授权。

### 9.6 违规与例外处理

- 无法保证路径安全时 **MUST** 停止并报告，**MUST NOT** 以"先跑了再说"的方式继续。
- 发现已违规创建的项目外目录：**MUST NOT** 擅自隐藏、移动或删除；**MUST** 报告路径、来源、占用与是否含独有成果，等待处理决定。
- 清理项目外残留 **MUST** 满足：先确认归属本项目、先保护独有成果（先复制后哈希验证）、**MUST NOT** 使用通配符批量删除、**MUST NOT** 清空回收站、**MUST NOT** 直接操作 `$RECYCLE.BIN`、**MUST NOT** 修改系统删除策略。
- 无法证明"本轮未发生未授权的项目外写入"时，任务 **MUST NOT** 标记为完全通过。

### 9.7 任务收尾强制核对

每个任务收尾 **MUST** 核对：`git status`、`git worktree list`、项目内临时目录、本轮产生的全部文件、是否存在项目外新增路径；并确认临时分支已清理。无法核对即视为未通过。
