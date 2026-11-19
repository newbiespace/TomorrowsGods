# BACKLOG — 任务索引（Issue Index）

> **当前真源（Source of Truth）= 本文件（纯本地兜底）。** 仓库尚未配置远程 / 未启用 GitHub Issues。
> 未来配置远程并启用 GitHub Issues 后，真源切换为 GitHub Issues，本文件转为索引快照，每次合并 PR 时同步。

## 进行中
- **T05 — 阶段 B 扫描器第一版缺陷修正**：修复 `tools/guard-public-memory-readonly.ps1` 第一版已确认缺陷，补齐合成测试并形成修正报告。主执行 AI：WorkBuddy。分支：`chore/unified-public-memory-governance`（本轮获准沿用的现有分支）。状态：进行中。
（无。T-04 已于 2026-11-04 关闭并移入「近期已完成」；剩余复测与推送均已完成，详见该条目与 CHANGELOG Unreleased。）

## 待办（按优先级分组）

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
