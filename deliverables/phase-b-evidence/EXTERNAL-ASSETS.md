# 外部资产索引（GitHub Draft Release）

- Release ID：453305649
- Tag：phase-b-evidence-20261121
- 状态：**Draft（未发布）**，目标提交 `2d40df28b4abd543d8673df6376e6421cbad3f46`
- 仓库：私有仓库；访问者需具备仓库权限。

> 注意：Draft Release **可修改、可删除、可覆盖资产**，**不是不可变存储**。本索引仅记录身份与恢复方法，不能替代原始证据的完整性校验。不得发布、覆盖或修改该 Release。

| 资产名（扁平，无路径分隔符） | Asset ID | 字节数 | 完整 SHA256 |
|---|---:|---:|---|
| `realrepo-scan-after-fix.json` | 773793545 | 42745949 | `d0c86bb34a5a9543a242c9a458c4c47fdda92fd7e601011b468b1114eacfe2f7` |
| `realrepo-scan-before-fix.json` | 773794579 | 14552550 | `73ef29269559ea5268a1aef54f78ee9b31e3a0d58ce4835804980271be171ed9` |
| `memfix-realrepo-scan.json` | 773795358 | 574730 | `f1f15eb866267246c12e1698ccf7101f42eb2ffb89b638710d8606025903f1b3` |
| `memfix-realrepo-p0fix.json` | 773795478 | 559743 | `46e9635051f8f3681d8459db8d6eb21dd6c5bdcbb7f8193db25edc458571e339` |
| `memfix-post-cleanup-scan.json` | 773795808 | 566919 | `d7aaf79a28ef0f3ddfbdee77d9202d3176bf6cdeba8034d4caa14e96091edc64` |
| `guard-public-memory-readonly.pre-c1c3-fix-backup.ps1` | 773795916 | 67976 | `b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc` |
| `c1c3-fix-implementation-report.original.md` | 773795994 | 18997 | `33c09e15c5455746f19638ef8384227d0e765fb17742d8ae77bfcf77f463e913` |

## 恢复方法

1. 具备仓库访问权的账号使用 GitHub API `GET /repos/{owner}/{repo}/releases/453305649/assets/{asset_id}`，请求头 `Accept: application/octet-stream` 下载原始字节。
2. 下载后逐份复算 SHA256，与上表比对；B-G2-R2A 报告记录了上传后的独立下载校验结果（7/7 一致）。
3. 不得把凭证写入脚本、URL、日志或报告；不得把 Release 资产提交到 Git。
