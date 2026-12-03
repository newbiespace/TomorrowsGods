# DEV05 残留证据说明

`<RESIDUE_ROOT>` 只剩一份历史 Unity 编译失败日志，不含 ProjectVersion.txt、Packages/manifest.json 或 Assets/_Project，不是可运行 Unity 工程。

- 原始 SHA256：`7c456052f11782d553b9be9ad91b3c6a1537febabea9a74e496ec9545e19d4bb`
- 内容结论：InputSystem 命名空间/类型缺失导致脚本编译失败，Unity 以返回码 1 退出。
- 与公共 TG-DEV 归档中的相似日志并非同一文件，不能互相替代；因此本日志单独归档后再回收原路径。
