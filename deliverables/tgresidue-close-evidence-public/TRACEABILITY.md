# 来源追溯（TG-RESIDUE-CLOSE-01）

| 归档相对路径 | 原始来源（脱敏后） | 处理 |
|---|---|---|
| `TG-ACCEPT-01/sources/TGAccept01Build.cs` | `<TEST_ROOT>/Project/unity-project/Assets/_Project/Scripts/MRS.EditorTools/Editor/TGAccept01Build.cs` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/sources/TGAccept01IdentityProbe.cs` | `<TEST_ROOT>/Project/unity-project/Assets/_Project/Scripts/TGAccept01Runtime/TGAccept01IdentityProbe.cs` | identical |
| `TG-ACCEPT-01/logs/build_tgaccept01_v1.log` | `<TEST_ROOT>/Logs/build_tgaccept01_v1.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/logs/build_tgaccept01_v2.log` | `<TEST_ROOT>/Logs/build_tgaccept01_v2.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/logs/build_tgaccept01_v3.log` | `<TEST_ROOT>/Logs/build_tgaccept01_v3.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/logs/build_tgaccept01_v4.log` | `<TEST_ROOT>/Logs/build_tgaccept01_v4.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/logs/build_tgaccept01_v5.log` | `<TEST_ROOT>/Logs/build_tgaccept01_v5.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/manual/人工验收清单与结果模板.md` | `<TEST_ROOT>/Manual/人工验收清单与结果模板.md` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/manual/操作说明与身份确认.md` | `<TEST_ROOT>/Manual/操作说明与身份确认.md` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/results/TG_ACCEPT_01_BLOCKED.md` | `<TEST_ROOT>/Results/TG_ACCEPT_01_BLOCKED.md` | redacted（仅本机标识/路径） |
| `DEV05-RESIDUE/logs/a1_dev05_retry.log` | `<RESIDUE_ROOT>/unity-project/Logs/a1_dev05_retry.log` | redacted（仅本机标识/路径） |
| `TG-ACCEPT-01/provenance/*` | 由正式 main 与 `<TEST_ROOT>` 现场只读计算生成 | 新建元数据 |
| `DEV05-RESIDUE/README.md` | 由 `<RESIDUE_ROOT>` 现场只读核验生成 | 新建元数据 |

## 审计依据
- `TG-RESIDUE-AUDIT-01`：确认正式项目外仅剩上述两个明确残留目录。
- `TG-RESIDUE-CLOSE-01`：授权在证据持久化后对两个精确路径做安全回收。

## DEV05 唯一性核验
- 原始日志 SHA256：`7c456052f11782d553b9be9ad91b3c6a1537febabea9a74e496ec9545e19d4bb`
- 与 `tgdev-history-evidence-public/` 中任何文件均非字节相同；公共原始归档中虽有相似编译失败日志，但内容不同，不能替代本日志。

## 仓库治理
- 分支：`TG-RESIDUE-CLOSE-01-Evidence`（短生命周期）
- 正式仓库 main 基线：`8f7adc0856936b2945a8b5dd130f45ce84f91ce4`
