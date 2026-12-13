# TG-DEV 历史测试证据归档（脱敏公共副本）

> ⛔ **不可执行声明（TG-MAINT-03，2026-12-13 追加）**
> 本目录内的 `.cs` / `.ps1` 等脚本与源码**仅供审计、追溯与参考**，**不允许直接执行**。
> 历史脚本不构成任何外部路径授权；重新使用前必须先移除历史外部路径并通过当前路径门禁
> （`tools/guard-project-write-boundary.ps1`，规则见 `AGENTS.md` §9）。详见文末「不可执行声明」。

本目录是 `deliverables/tgdev-history-evidence/`（本地原始归档，176 文件）经**脱敏、白名单筛选**后的公共持久化副本，纳入正式仓库版本控制。原始归档保持只读不变；本副本不覆盖原件。

## 基线
- 对应 main SHA：`b0eb862827f4d1fc920253e1ff7ab4540e706793`
- 原始归档：176 文件，MANIFEST.sha256 校验 PASS（归档时点）
- 覆盖任务：TG-DEV-10/12/13/14/15/16/17/18/19/20/21/22/23/24/25
- 归档日期：2026-12-03

## 脱敏规则
仅替换本机路径与网络标识为一致占位符，**不修改任何测试结论、断言结果、失败原因、关键 SHA 或时间戳**：
- `<USER_PROFILE>`：Windows 用户目录
- `<TEST_ROOT>`：`D:\TGDev*` 隔离测试根
- `<REPO_ROOT>`：正式仓库路径
- `<ISOLATED_PERSISTENT_ROOT>`：隔离测试存档根
- `<PLAYER_SAVE_ROOT>`：真实玩家存档路径文本
- `<INTERNAL_IP>`：内网 IP
- `WindowsEditor(<ID>)`：Unity Editor 连接标识中的主机信息

脱敏明细见 `REDACTION.md`；排除清单见 `EXCLUSION.md`；来源追溯见 `TRACEABILITY.md`。

## 目录结构
每任务目录含：`README.md`（任务结论）、`results/`（最终结果 JSON/XML）、`sources/` 或 `worktree-sources/`（复现探针/构建脚本，不含敏感信息）、`tools/`（驱动脚本）、`logs/`（必要测试日志，已脱敏）、`images/`（关键截图）。

## 完整性
- `MANIFEST.sha256`：覆盖本目录内全部相对路径文件的 SHA256。
- 恢复校验：`sha256sum -c MANIFEST.sha256` 应全部 OK。

## 状态
本归档为历史测试证据的**公共持久化副本**，不构成任何新功能开发或阶段关闭授权。

## 不可执行声明（TG-MAINT-03，2026-12-13）

本目录是**证据档案，不是可运行工具集**。以下为强制约束：

1. **仅供审计与参考**：`sources/`、`worktree-sources/`、`tools/` 下的 `.cs` / `.ps1` 文件保留的是当时任务的原始（已脱敏）形态，用于追溯构建身份、探针逻辑与驱动方式。
2. **不允许直接执行**：这些脚本当年写入 `D:\TGDev*`、`D:\TGWorkspace` 等**项目外**目录。直接执行会在授权根之外创建文件，违反 `AGENTS.md` §9。
3. **重新使用前必须先改造**：如确需复用，必须先移除全部历史外部路径（含 `<TEST_ROOT>` 等占位符的实际取值），改用授权仓库根内的输出目录，并通过 `tools/guard-project-write-boundary.ps1` 判定为 `PASS` 后才可运行。
4. **不构成路径授权**：本归档中出现过的任何路径文本（含 `<TEST_ROOT>`、`D:\TGDev*`、`D:\TGWorkspace`）**都不构成**对项目外写入的授权；外部路径授权只能按 `AGENTS.md` §9.3 逐次、逐路径由维护者明确批准。
5. **证据完整性优先**：本次仅在本 README 内追加声明，未改动任何证据文件；`MANIFEST.sha256` 仅同步更新本 README 自身一行哈希，其余 172 条保持不变。
