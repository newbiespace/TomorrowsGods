# 排除清单（TG-RESIDUE-CLOSE-01）

以下目录/内容未进入本公共归档，原因是可从正式仓库或 Unity 私有缓存再生，或不属于独有证据：

- `<TEST_ROOT>/Project/unity-project/Library/`：冷导入残留私有缓存。
- `<TEST_ROOT>/Diagnostics/Library.stale/`：构建诊断保留的陈旧 Library。
- `<TEST_ROOT>/Project/unity-project/Temp/`：Unity 临时文件。
- `<TEST_ROOT>/Build/Windows/`：空目录，未生成任何 Player。
- `<TEST_ROOT>/Project/unity-project/Assets/`、`Packages/`、`ProjectSettings/` 的复制品：除 2 份独有脚本外，均来自正式工作树，可按源码版本信息重建。
- `<RESIDUE_ROOT>` 下除唯一日志以外的目录结构：无独有文件。
- 真实玩家存档：未读取、未扫描、未复制。
- `tgdev-history-evidence-public/`：TG-MAINT-02 已封存证据，未覆盖、未修改。

## 未归档但有价值的诊断材料
5 份构建日志已完整归档；它们记录了 LMDB 崩溃、项目只读错误与冷导入卡死。缓存目录本身仅用于复现这些错误，归档后不再具备独有信息价值。
