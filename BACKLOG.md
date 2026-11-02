# BACKLOG — 任务索引（Issue Index）

> **当前真源（Source of Truth）= 本文件（纯本地兜底）。** 仓库尚未配置远程 / 未启用 GitHub Issues。
> 未来配置远程并启用 GitHub Issues 后，真源切换为 GitHub Issues，本文件转为索引快照，每次合并 PR 时同步。

## 进行中
- [ ] **T04 — 运行时对话 UI（仅剩手感实测）**：代码已交付（`7330a79`）；2026-11-03 经 unity-mcp 完成 A1（Console 0 error/warning、EditMode 31/31）与 Play 冒烟（渲染出字、首项 `▸` 高亮、灰显 `勇气还不足够` 无数字、心尘条随映界显示、上限 20 触发「该醒了」）—— 见 `docs/60-执行/06` §7.1.1 / §7.3。**剩余动作在人类一侧**：空格推进、↑↓ 切换、长按快进的输入手感，以及抖动与琥珀描边的观感确认。

## 待办（按优先级分组）

### P0（最高优先级 / 阻塞项）
- [ ] Steam 商店页与宣传素材定稿（对齐 `docs/70-发行与运营/01-Steam上架与发行Checklist.md`）。
- [ ] 第一章内容完稿 + 本地化极小预留落地（参考 `docs/60-执行/02-` 系列交付）。
- [ ] 自动化测试门禁接入 CI（沿用 `docs/60-执行/03-测试与QA规范.md`）。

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
