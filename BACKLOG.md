# BACKLOG — 任务索引（Issue Index）

> **当前真源（Source of Truth）= 本文件（纯本地兜底）。** 仓库尚未配置远程 / 未启用 GitHub Issues。
> 未来配置远程并启用 GitHub Issues 后，真源切换为 GitHub Issues，本文件转为索引快照，每次合并 PR 时同步。

## 进行中
（无。T05 已于 2026-11-21 关闭并移入「近期已完成」；阶段 B 治理裁定后续任务见「待办」§阶段 B 治理裁定后续。）

## 待办（按优先级分组）

### 阶段 B 治理裁定后续（2026-11-21 B-D1 裁定登记，均待另行授权，禁止自行实施）
- [x] **B-D2 — RuleVersion 升版实施（VERIFIED_LOCAL_2026-11-28，本地受控提交前验证）**：已将 `tools/guard-public-memory-readonly.ps1` 的 `$RuleVersion` 升为已批准目标版本 `guard-public-memory-readonly/1.2-c1c3`，并同步核对 JSON `ruleVersion` 字段、文本 summary 头部文案及 JSON 消费方兼容性。**2026-11-21 裁定当时的状态**为“仅批准文档登记、脚本尚未修改、实际运行版本 `1.1-fix`”，该表述已由本轮验证取代，不再作为当前事实。升版原则见 `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` §17。**收口证据**：CLEAN-05 隔离 worktree / 分支 `dev/tg-wb-clean-05-public-memory-guard`，`tools/tests/guard-public-memory-readonly.clean05.tests.ps1` 在 Windows PowerShell 5.1 下 19/19 通过（A 3、B 3、C 3、D 4、E 6）；路径级 P1、路径边界 fail-closed、基线边界 fail-closed、RuleVersion/JSON 兼容性、无未授权写入均已实测。脚本 **修改前 SHA** `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0`，**最终提交前文件 SHA** 同值（回归通过，无需代码修复）；**Git commit SHA** 由本轮交付报告登记，文档不写自引用哈希。未 push、未建 PR，不构成阶段 C/D/E 授权。
- [ ] **B-D3 — P2「治理自描述文件」分类设计**：用户已批准后续独立设计该分类（精确路径、明确用途、内容检测继续生效；不允许目录级豁免或白名单直接跳过检测）。候选对象：扫描器脚本、设计文档 17、缺陷修正报告、C1+C3 实施报告四项治理自描述文件；`.miora` 继续保持 P2 待人工核验。**当前 P2 判定语义不变，本轮未实施，规则细节须另行授权设计。**
- [ ] **B-D4 — C2/C4/C5 需求裁定（编号存在，需求未定义，禁止实施）**：三个编号仅在「未实施」边界声明中出现过，无正式功能定义、无验收标准、未获实施授权；须由用户逐项裁定定义/取消/并入。为避免与 T01 对话编辑器运行时契约及美术色板的 C1–C5 编号冲突，文档语境一律标注「阶段 B 扫描器治理语境」，后续建议采用 `B-C2/B-C4/B-C5` 区分性编号（仅为建议，未批准为正式编号变更）。**禁止自行推断、开发或合并。**
- [ ] **B-G1 — C1+C3 证据缺口补证**：补齐三项缺口——① 强匹配与真实目标方法失败组合；② 强匹配与真实基线方法失败组合；③ 真实目标方法失败统计语义；并对无法恢复的历史原始证据（runner 修改前快照、首轮 19/21 失败日志、json_compat.py 原始 stdout）作不可恢复声明及替代验证方案。**必须在下一次实质性扫描器规则变更前完成。** 93/93 保持「有条件通过」，不改写为无条件通过。
- [ ] **B-G2 — Temp 验收证据保全归档**：复核 Temp 验收证据完整性、最小归档清单及逐项 SHA256；检查敏感信息与本机绝对路径；不直接提交 42.7MB / 14.5MB 大型扫描 JSON；明确原始证据与摘要证据区别；不伪造已丢失的历史日志或快照；不顺带提交旧版未跟踪 C1+C3 实施报告。

### P0（最高优先级 / 阻塞项）
- [ ] Steam 商店页与宣传素材定稿（对齐 `docs/70-发行与运营/01-Steam上架与发行Checklist.md`）。
- [ ] 第一章内容完稿 + 本地化极小预留落地（参考 `docs/60-执行/02-` 系列交付）。**进展（2026-11-06）**：A1 样例图已裁定为场景级模板，文风基准已定（原文照录 + 最小口语化，含「猪是 pigs」保留），后续按场景逐张铺图，裁决与步骤见 `docs/60-执行/07-A1样例图交付-猪圈黄昏对话图.md` §8。
- [ ] 自动化测试门禁接入 CI（沿用 `docs/60-执行/03-测试与QA规范.md`）。**进展（2026-11-06）**：本地门禁 A 路线已落地并实测全绿 —— `tools/ci-local-gate.ps1` 串 G1 编译 / G3 内容冒烟（`QaSmokeTest.cs` 首次实装）/ G4 EditMode 31 例 + PlayMode 8 例，规范见 QA 规范 §4.3；B 路线 workflow 骨架 `.github/workflows-disabled/ai-delivery-gate.yml` 已备好**未启用**，待开发机挂自托管 runner（云 runner 不可行：Unity 6 许可证需本机激活）。

### P1（高优先级 / 下一阶段）
- [ ] `concept-art/` 概念图量产与风格校验（参考 `docs/20-美术/05-第一批量产提示词清单.md`）。
- [ ] 五维心灵系统（courage / tenderness / knowledge / protection / childlike）数值与演出打磨。
- [ ] 运行时对话 UI 多分辨率适配回归（720p / Steam Deck）。
- [ ] **心尘（heartDust）系统接入**：`DialogueUI.SetHeartDust` 已就位但数据缺位 —— 需先补 `docs/90-技术规范/01-数据字典与命名总表.md` 的 `heartDust` 键 → `SaveData` schemaVersion 2 + 迁移器 → 再回接 UI（上限 20，当前恒为 0）。
- [ ] **对话内容校验规则**：全灰选项节点会让玩家卡死，需并入 `DialogueGraph.Validate()`（当前第 1 章数据无此情况，属前置防线）。

### P2（中优先级 / 规划中）
- [ ] Steam Deck 真机验证。
- [ ] 章节 2–5 内容规划与脚本骨架。
- [ ] 音效 / 音乐素材整合与触发逻辑。

## 近期已完成（近 10 条，带 commit hash）
- `6952e26`（PR #23，merge commit；原 3 提交 `076db37`/`9fd3c08`/`8a295d6`）— **TG-MAINT-03 项目外写入硬门禁 + 历史外部目录清理**（2026-12-13 合并，**状态 `TG_MAINT_03_PARTIAL`**，2026-12-31 由 TG-MAINT-04 更正，非 `ENFORCED`）：落地 `AGENTS.md` §9、`tools/guard-project-write-boundary.ps1`（28/28）、`tools/tests/guard-public-memory-readonly.clean05.tests.ps1` 去系统 Temp（19/19）、历史归档不可执行声明、TG-DEV-28 材料归位与 `D:\TGWorkspace\AcceptancePlayer` 等外部残留清理。未完成项（门禁 fail-open、多目标校验、BuildScript 未接门禁、Unity 测试系统 Temp、§9 与 SavePathPolicy/TG-ART-19 规则冲突）由 **TG-MAINT-04** 承接。
- **TG-MAINT-04 项目外写入边界最终封闭**（2026-12-31，分支 `task/TG-MAINT-04-write-boundary-close`，PR 合并提交由 GitHub 生成、不在文件内自引用）：`ci-local-gate.ps1` 门禁缺失/失败一律阻断（fail-closed）并校验 9 个实际输出目标；`BuildScript.cs` 构建前输出路径门禁；新增 `tools/tests/ci-local-gate.boundary.tests.ps1`（10/10 负向回归）；12 个 Unity 测试逐项分类（全部属"存档安全设计必须使用仓库外隔离"类，未迁移未削弱）；提出不改 `SavePathPolicy` 语义的隔离方案（待授权，未实施）；TG-MAINT-03 公开记录状态更正为 `PARTIAL`。最终状态见 `memory/2026-12-31.md`。
- `c2760a3`…`2d40df2` — **T05 阶段 B 扫描器第一版缺陷修正**（2026-11-21 关闭）：修复 `tools/guard-public-memory-readonly.ps1` 第一版已确认缺陷 F1–F12 共 12 组，补齐合成测试（T01–T20 共 21 断言 + F/G/H/I 共 22 断言 = 43 项全 PASS），形成 `deliverables/阶段B只读扫描器缺陷修正报告.md`，规则版本升至 `guard-public-memory-readonly/1.1-fix`。经 PR #1 合入 main（`c2760a3` 提交、`2d40df2` merge Fast-forward）。依据 2026-11-21 B-D1 治理裁定关闭；**C1+C3 后续补证（B-G1）不属于 T05 原始范围，另立条目承接**。
- `962dc08`…`e9b7d09`（含 `cc8ce88` / `7505ade` / `c502589` / `86278a4`）— **T04 运行时对话 UI**（2026-11-04 关闭）：用户实测暴露的两例阻断缺陷均已修复并复测通过——① `DialogueTest.unity` 缺 EventSystem 致指针事件整条断掉（`cc8ce88` 落盘修复）；② NPC 对话的输入锁把自己挡死键盘（`7505ade`，`InputLock` 按来源放行，「对话期间不许走动」行为不变）。用户 11-03 复测 DialogueTest 点击流程与 Sandbox 键盘链路均符合预期；输入层已由 PlayMode 8 例回归覆盖（见下条）。四提交经 `task/T04-playmode-input-tests` FF 合入 `main`（`fd1a396` → `e9b7d09`），已推送，`origin/main` 与本地对齐。仍开放的下游项在待办：多分辨率适配回归（P1）、水彩质感演出（美术批次）。
- `c502589`…`e9b7d09` — **PlayMode 真实输入测试**（2026-11-04 交付并 FF 合入 main：`fd1a396` → `e9b7d09`，源分支 `task/T04-playmode-input-tests` 已删）：新增 `MRS.Tests.PlayMode` 程序集与 `DialogueInputPlayModeTests`（8 例，`InputTestFixture` 注入真实键鼠，只用公开 API，断言玩家看得见的输出），把「反射全绿但玩家点不动」那一层缺口补上；PlayMode 8/8 + EditMode 31/31。用例映射与四条时序约定见 `docs/60-执行/03-测试与QA规范.md` §3.7-3.8。
- `d4a2044` — **T01 GraphView 对话编辑器**（2026-10-29 交付，A1 0 error；规格 `docs/60-执行/04`、报告 `docs/60-执行/05`；2026-11-03 关闭）
- `1651cbe` — record known protected residue in MEMORY.md
- `7227553` — fix BACKLOG source-of-truth wording
- `a173038` — clarify BACKLOG fallback switch-to-index condition
- `b74320d` — fix stale Docs/ path references in MRS.Core code comments
- `89fa315` — log P1 governance batch in shared memory
- `08d83dd` — enforce CRLF via .gitattributes + normalize legacy LF docs
- `ee2d0dc` — strengthen AGENTS.md hard rules
- `3550802` — add .editorconfig (CRLF, C#/Markdown conventions)
- `b02f6fc` — add shared memory scaffold (AGENTS.md, memory/, .workbuddy redirect pointer)

## 任务领取流程
1. **认领**：从 GitHub Issues 认领任务（无远程时从本文件「待办」认领），记录编号。
2. **建分支**：`git checkout -b task/<编号>-<简述>`（如 `task/101-steam-checklist`）。
3. **提 PR**：按 `.github/pull_request_template.md` 填写（关联 Issue / 改动类型 / 红线自检 / CRLF 自检 / 人工审批）。
4. **合并后同步**：将完成的条目移入「近期已完成」并附 commit hash，更新「进行中 / 待办」。
