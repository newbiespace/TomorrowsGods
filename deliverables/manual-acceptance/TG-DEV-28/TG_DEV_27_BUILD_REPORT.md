# TG-DEV-27 构建与自检报告（隔离工作区，非生产仓库）

## 状态
`TG_DEV_27_PLAYER_READY_FOR_MANUAL_ACCEPTANCE`

## 1. 当前 main SHA
`f9c83eb07cc84da46c0f82b9fceae8681b6b1498`（HEAD = origin/main，分支 main）

## 2. 开工门禁（全部通过）
- HEAD = origin/main = f9c83eb...；git status 仅含既有未跟踪项；1 个 worktree；stash@{0} 未动。
- `CODEBUDDY_DISABLE_AUTO_MEMORY=1`，私人记忆持久化已禁用；本轮未创建任何私人记忆或工作日志。
- 两个受保护 Addressables 文件哈希与基准一致：
  - ProfileDataSourceSettings.asset = f8de3d32...360fdfb
  - ProfileDataSourceSettings.asset.meta = 21c5f180...c12f30
- TG-ART 门禁 `PreEntryCancellationRuntimeVerified = false` 未改。
- 无 Unity/Bee/IL2CPP 残留进程；D 盘可用 59 GB（≥30 GB）。

## 3. 唯一隔离工作区
`D:\TGWorkspace\AcceptancePlayer`（开工前不存在，本轮新建）
- 源码：`git archive HEAD unity-project` 导出的 679 个受控文件，无 Library/Temp/缓存/LMDB。
- 独立身份：`TGDev27Accept / ManualAcceptance`；独立 Library（工作区自身冷导入生成）；独立输出与存档。

## 4. 健康预检（全部通过）
日志：`D:\TGWorkspace\AcceptancePlayer\Logs\health_probe.log`（7480 行，exit 0）
- Licensing is initialized (9.75s)；Package Manager 0.8s 连接。
- `Application.AssetDatabase Initial Refresh End`（第 7333 行）——冷导入真正完成。
- `TG27_HEALTH_PROBE_ENTER / COMPLETE scenes=4/4`；四个场景全部加载；`error CS` = 0。
- 退出码 0，Unity 干净退出。

## 5. 构建（执行 1 次）
日志：`D:\TGWorkspace\AcceptancePlayer\Logs\build_player.log`（exit 0）
- `TG27_BUILD_RESULT=Succeeded errors=0 warnings=0 size=178124953`
- `TG27_BUILD_PHASE=COMPLETE`；`error CS` = 0。
- build_identity：`D:\TGWorkspace\AcceptancePlayer\Results\build_identity.json`

## 6. Player exe 与实际身份
- `D:\TGWorkspace\AcceptancePlayer\Build\Windows\TGDev27Player.exe`（667648 字节）
- 数据目录 `TGDev27Player_Data/` 存在；`app.info` = `TGDev27Accept` / `ManualAcceptance`（非 DefaultCompany/UnityProject）。
- build_identity 中 expectedMainSha = 当前 main；company/product = 隔离身份；gate 常量 false。

## 7. Player 启动与 MainMenu 验证
- 启动探测（`-batchmode -nographics`，40s 超时）：exit 124（进程持续存活未崩溃）；引擎 6000.3.13f1 初始化、Mono Loaded All Assemblies、data.unity3d 载入、Input System Initialized、无异常/崩溃。
- 注意：该探测为 Null GfxDevice 非图形模式，**未验证实际画面**；MainMenu 真实渲染与初始化由人工验收 V01–V03 覆盖。
- 真实桌面键鼠/IME 未验证（会话无真实桌面），不冒充。

## 8. 隔离存档边界
- SaveSystem 使用 `Application.persistentDataPath`。
- 启动探测后创建 `LocalLow\TGDev27Accept\ManualAcceptance\`（空），真实存档 `LocalLow\newbiespace\明日神明` mtime 仍为 2026-11-28，未触碰。

## 9. 人工验收交付路径
- `manual\操作说明与身份确认.md`
- `manual\人工验收清单与结果模板.md`
- 检查表：V01–V12、I01–I13；当前全部 `NOT_TESTED`。

## 10. V01–V12 / I01–I13 当前状态
全部 `NOT_TESTED`（本轮未进行任何真实桌面视觉或键鼠/IME 操作）。

## 11. 生成目录容量与回收条件
- 隔离工作区含：源码 679 文件、Library（约 2.9 万文件）、Build（约 178 MB Player）、Logs（健康预检 + 构建 + 启动探测）。
- Player 尚需人工验收，**本轮不删除任何运行文件**。
- 人工验收完成且用户确认后，可整体回收 `D:\TGWorkspace\AcceptancePlayer`（唯一固定工作区）。不操作回收站，不绕过批量删除保护。

## 12. 受保护文件与 Git 状态
- 未修改生产代码；未创建分支/worktree/PR；未动 stash、AGENTS.md、受保护 Addressables、TG-ART 常量。
- 未进入正式 Editor Play Mode；未读真实玩家存档；未改全局代理；未创建 AI 私人持久化记忆。

## 13. 关键日志与证据
- 健康预检：`Logs\health_probe.log`
- 构建：`Logs\build_player.log`
- 启动探测：`Logs\player_smoke.log`
- 构建身份：`Results\build_identity.json`
