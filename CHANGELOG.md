# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to semantic versioning.

## [Unreleased]

### Added

### Changed

### Fixed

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
