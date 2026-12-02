# TG-DEV 历史测试证据归档（脱敏公共副本）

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
