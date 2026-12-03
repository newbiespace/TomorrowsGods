# TG-ACCEPT-01 测试准备阻断记录

状态：TG_ACCEPT_01_BLOCKED

## 基线
- 正式仓库：<REPO_ROOT>
- main / origin/main：8f7adc0856936b2945a8b5dd130f45ce84f91ce4
- 未修改生产代码，未创建分支/PR，stash 与两个受保护 Addressables 文件未变
- PreEntryCancellationRuntimeVerified = false 保持

## 已完成准备
- 仓库外隔离工作区：<TEST_ROOT>
- 隔离身份：TGACCEPT01Manual / AcceptancePlayer
- 预期 persistentDataPath：<ISOLATED_PERSISTENT_ROOT>
- 构建脚本与运行时身份探针仅存在于隔离工作区
- 人工验收操作说明、检查表与结果模板：<TEST_ROOT>/Manual/

## 构建尝试与阻断
1. v1：复制正式工程私有 Library 后构建，17 分钟后 Unity 在 SourceAssetDB (LMDB) 崩溃；产物未生成。
   - 日志：Logs/build_tgaccept01_v1.log
2. v2/v3/v4：移除陈旧 LMDB/锁文件后，Unity 在 AssetDatabase 初始化前报
   "Project folder or disk is read only" 并退出；v4 脱离沙箱执行结果相同，排除沙箱因素。
   - 日志：Logs/build_tgaccept01_v2.log ~ v4.log
3. v5：改用 Unity 在隔离工程内重建的全新私有 Library，越过只读错误后停在
   "Application.AssetDatabase Initial Refresh Start" 超过 30 分钟，CPU 基本空闲，判定冷导入卡死。
   - 日志：Logs/build_tgaccept01_v5.log
   - 已停止该后台进程，当前无 Unity.exe 残留。

## 结论
- 当前环境无法产出现实可用的独立 Windows Player；Build/Windows 下没有 exe。
- 不伪造可执行文件或身份，不将仓库内旧 Demo 构建（DefaultCompany/UnityProject，commit 370708f）冒充验收 Player。
- 所有视觉与输入项保持 NOT_TESTED，等待用户实际桌面测试结果或授权新的构建路径。

## 隔离工作区保留与回收
- 占用约 2.482 GB / 39997 文件；D 盘剩余约 19 GB。
- 保留目的：保存构建脚本、身份探针、日志与人工验收模板，便于后续一次授权构建或审计。
- 安全回收条件：确认不再需要复现上述 Unity 阻断、且不需要 Logs/Diagnostics 作为证据后，可整体删除 <TEST_ROOT>；不得触碰正式仓库与真实玩家存档。
