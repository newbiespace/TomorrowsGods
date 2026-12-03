# 脱敏说明（TG-RESIDUE-CLOSE-01）

## 原则
沿用 `deliverables/tgdev-history-evidence-public/REDACTION.md` 与 `phase-b-evidence` 先例：仅替换本机路径与网络/机器标识，不改测试结论、统计数字、断言结果、失败原因、时间戳或关键 SHA。原始证据保持只读不变。

## 占位符
- `<USER_PROFILE>`：Windows 用户目录及日志中的用户名标识。
- `<TEST_ROOT>`：TG-ACCEPT-01 隔离测试根。
- `<RESIDUE_ROOT>`：DEV05 单文件残留根。
- `<REPO_ROOT>`：正式仓库本机路径。
- `<UNITY_EDITOR_ROOT>`：本机 Unity Editor 安装根。
- `<ISOLATED_PERSISTENT_ROOT>`：验收 Player 独立 persistentDataPath。
- `<INTERNAL_IP>`：内网 IP。
- `<MACHINE_ID>`：Unity 许可机器码。
- `<CHANNEL>`：Unity 许可通道名中的用户标识。
- `<ID>`：Unity Editor 连接标识中的主机/机器名。

## 命中计数（归档前扫描 11 份独有文件）
- EDITOR_IDENTITY：3
- INTERNAL_IP：3
- ISOLATED_PERSISTENT_ROOT：6
- LICENSE_CHANNEL：35
- MACHINE_ID：5
- REPO_ROOT：1
- RESIDUE_ROOT：69
- TEST_ROOT：36
- UNITY_EDITOR_ROOT：834
- USER_NAME：1
- USER_PROFILE：7

## 验证
归档副本已独立扫描，不含上述类别的原始本机路径、内网 IP、机器码、许可通道用户标识、用户名字段或主机机器名。占位符文本本身不计为残留。脱敏前后仅上述类别字节发生变化，其余字节原样保留。
