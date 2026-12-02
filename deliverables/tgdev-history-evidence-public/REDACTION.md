# 脱敏说明（TG-DEV 历史测试证据）

## 原则
沿用项目 `deliverables/phase-b-evidence/REDACTION.md` 先例：仅替换本机路径与网络标识，不改测试结论、统计数字、断言结果、失败原因或关键 SHA。原始归档保持只读不变。

## 占位符
- `<USER_PROFILE>`：Windows 用户目录（`C:\Users\...`）
- `<TEST_ROOT>`：本机隔离测试根（`D:\TGDev*`）
- `<REPO_ROOT>`：正式仓库本机路径
- `<ISOLATED_PERSISTENT_ROOT>`：隔离测试存档 persistent 根
- `<PLAYER_SAVE_ROOT>`：真实玩家存档路径文本（含产品名）
- `<INTERNAL_IP>`：内网 IP（172.16.x.x）
- `WindowsEditor(<ID>)`：Unity Editor 连接标识中的主机/机器名

## 统计
- 脱敏文件数：104
- 二进制原样保留：2
- 未修改（无敏感模式）：63

## 验证
脱敏副本已独立扫描：不含 Windows 用户目录、隔离测试根路径、正式仓库本机路径、真实玩家存档路径文本、内网 IP 或主机机器名残留。为避免本文件自身引入本机路径，此处仅写类别名，不写出被替换的原始字符串。
