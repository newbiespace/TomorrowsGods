# TG-CH01-L10N-26R｜GUI 人工验收环境阻塞与 Git 跟踪基线差异记录

> 本轮为只读溯源 + 有限环境记录。未执行 Git 写操作、远程操作、Unity 编译/EditMode/PlayMode，未重新探测已确认不可用的 GUI 通道。
> 结论：**GUI_ENV_BLOCKED**；**GUI_VISUAL_NOT_VERIFIED**。
> 远程跟踪引用变化的发起来源无法由本地证据确认：**REMOTE_TRACKING_CHANGE_ORIGIN_UNKNOWN**。
> GitHub 服务器真实 HEAD 未验证：**REMOTE_SERVER_STATE_NOT_VERIFIED**。

---

## 1. 当前 Git 基线

| 项目 | 实际值 |
|---|---|
| 工作区 | `D:\GitHub\Tomorrow-s-Gods` |
| 分支 | `main` |
| HEAD | `e88f2de2ca6e596a409c110f79ec16784b5915d6` |
| `refs/remotes/origin/main` | `e88f2de2ca6e596a409c110f79ec16784b5915d6` |
| `origin/main...main` | `0 0` |
| 暂存区 | 空 |
| 工作区 | 仅两份既有受保护修改；本轮新增本报告 |

`main` 与本地远程跟踪引用 `origin/main` 当前指向同一 SHA `e88f2de`。本轮不再把历史 `0 9` 当作必须恢复的状态。

---

## 2. `origin/main` 跟踪引用变化证据

只读命令：`git reflog show refs/remotes/origin/main`、`git reflog show main`、`git log --oneline --decorate -12`。

关键记录：

- `origin/main` 最新 reflog：
  - `e88f2de refs/remotes/origin/main@{2026-11-23 04:59:55 +0800}: update by push`
  - 前一条：`6ad8a5a refs/remotes/origin/main@{2026-11-22 10:33:09 +0800}: update by push`
- `main` 最新 reflog：
  - `e88f2de main@{2026-11-23 04:48:44 +0800}: commit: docs(l10n): 归档第一章中文本地化覆盖基线`
  - 随后未见本轮相关的 `push` / `fetch` / `reset` / `merge` 记录。
- `git log --oneline --decorate -12` 显示 `e88f2de (HEAD -> main, origin/main, origin/HEAD)`。

据此可得：

1. 本地 `origin/main` 曾在 `2026-11-23 04:59:55 +0800` 从 `6ad8a5a` 更新到 `e88f2de`。
2. 本地 reflog 对该次引用更新的动作标签为 `update by push`。这是 Git 的本地记录文本，**不等同于本轮执行了 push，也不能据此归责具体工具或人员**。
3. 该时间点晚于 `e88f2de` 的本地提交（04:48:44），早于 L10N-26 与 L10N-26R 的执行时间；本轮及 L10N-26 均未执行 push/fetch/pull/ls-remote 等远程或引用写操作。
4. 具体发起来源无法从现有本地证据进一步确认：**REMOTE_TRACKING_CHANGE_ORIGIN_UNKNOWN**。
5. 之前相对 `origin/main` 领先的 9 个提交（`76b5e7c`、`c86a9f6`、`19d0771`、`c946a99`、`459f09d`、`759ddf2`、`d41e5bd`、`e1e1dd5`、`e88f2de`）仍可从当前 `main` 历史访问；`git log --oneline --decorate -12` 已显示其中 8 个本地化提交及基线提交，`git log --oneline HEAD` 亦核对到四个核心提交。

---

## 3. 远程服务器状态的验证边界

- 本轮未执行 `git fetch`、`git pull`、`git push`、`git ls-remote`、`git remote update`，也未访问远程服务器。
- 因此，本地 `refs/remotes/origin/main` 的 SHA 只能代表本地远程跟踪引用，**不能直接等同于 GitHub 服务器当前 HEAD**。
- 服务器真实状态标记：**REMOTE_SERVER_STATE_NOT_VERIFIED**。
- 不将 reflog 的 `update by push` 标签解释为服务器状态已被验证，也不将其归责于任何具体执行主体。

---

## 4. Unity Editor GUI 环境情况

沿用 L10N-26 已取得的一次性环境检查证据，本轮不重复探测：

- 未发现 Unity Editor 图形进程。
- 未发现对应的 Unity Game View 窗口。
- 当前会话没有正式可交互 GUI 操作通道。

CLI 可用、进程名可枚举、批处理可运行，均不等于 GUI 真可交互；没有 Game View 可读通道时，不能进行人工视觉验收。

---

## 5. 未执行视觉验收的原因

因上述环境门槛未满足，路径 A 不成立。未执行任何对白、UI、Codex、阿萤手册的真实屏幕检查。以下项目均未获得 `VISUAL_PASS`：

- 已接入对白的中文文本/字体/标点/说话人/长文本与推进残留。
- 章节目标、Toast、时间跳跃标题、Demo 结算界面、图鉴解锁前缀、键盘交互提示。
- 手柄、触屏设备：`DEVICE_NOT_AVAILABLE`（本环境无对应设备证据）。
- Codex 标题/正文、分类、换行/滚动/裁切、锁定与解锁状态、NPC 分组。
- 阿萤手册 f10–f13 解锁 Toast 与页面呈现、独立测试存档恢复后的界面状态。

视觉验收状态保持：**GUI_VISUAL_NOT_VERIFIED**。

---

## 6. 已有自动化测试记录及其局限

以下均为既有记录引用，本轮未重新运行：

| 证据 | 结果 |
|---|---|
| Unity 编译 | PASS |
| EditMode | 43/43 PASS |
| PlayMode | 37/37 PASS |
| 阿萤手册真实剧情 E2E | PASS |
| Console Error | 0 |

局限：DOM/Label/组件断言与批处理日志只能证明数据与逻辑层面的接入，**不能替代真实屏幕像素观感验收**；E2E PASS 不得写成 GUI VISUAL_PASS。

---

## 7. 后续人工 GUI 验收所需环境条件

需同时具备：

1. 可运行的 Unity Editor 图形进程，且已打开 `TomorrowsGods` 工程。
2. 正式可交互 GUI 操作通道，可聚焦 Editor、操作 Game View 并进入/退出 Play 模式。
3. 能够读取实际 Game View 画面（人工肉眼或可信屏幕画面证据），而非仅读取测试日志或 DOM。
4. 不覆盖真实用户存档；如需验证恢复路径，只能使用独立测试存档。
5. 如需覆盖手柄/触屏项，需提供对应设备；否则标记 `DEVICE_NOT_AVAILABLE`。

---

## 8. 当前剩余阻塞项

- `GUI_VISUAL_NOT_VERIFIED`：唯一视觉验收缺口，需人工 GUI 环境闭合。
- `REMOTE_TRACKING_CHANGE_ORIGIN_UNKNOWN`：本地跟踪引用更新发起来源未确认。
- `REMOTE_SERVER_STATE_NOT_VERIFIED`：GitHub 服务器真实 HEAD 未验证。
- 沿用第一章覆盖基线中的非视觉阻塞：`CANON_PENDING`、`RUNTIME_ONLY`、`NO_RUNTIME_ASSET`、`NO_CALLSITE`、`FEATURE_NOT_IMPLEMENTED`、`GLOBAL_KEY_POLICY_PENDING`、`SPEAKER_ID_PENDING`、`TRANSLATION_NOT_STARTED`。这些类别可能重叠，不相加。

---

## 9. 受保护文件 SHA256

| 文件 | SHA256 | 状态 |
|---|---|---|
| `tools/guard-public-memory-readonly.ps1` | `286f7bca7fa794c5ccc003e42f860a2d55a18097d66b22bcf26c6719fa7305d0` | 未变、未暂存、未提交 |
| `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md` | `3ea2abbc980213cbfb9dc1fee8029b78ab5f8c303204f0c508f6e84f819f70d1` | 未变、未暂存、未提交 |

---

**最终状态：L10N_GUI_ENV_BLOCKED_RECORDED**
