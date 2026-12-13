# TG-DEV-28 人工验收材料（迁移归档）

**任务**：TG-MAINT-03｜项目外路径写入硬治理与历史残留目录清理
**迁移时间**：2026-12-13
**源位置**：`D:\TGWorkspace\AcceptancePlayer\`（仓库外隔离工作区，`AUTHORIZATION_UNVERIFIED`）
**去向**：材料 → 本目录（随仓库提交）；Player 与运行依赖 → `unity-project/Builds/ManualAcceptance/TG-DEV-28/`（本地产物，已被 gitignore）

---

## 1. 为什么保留这批材料

TG-DEV-28 修复了姓名输入的逐字/IME/退格缺陷（PR #22，合并提交 `4f3aa52`），但 **I03 / I04 / I05 的真实 OS 输入验收与 I10 姓名确认、保存验收仍未完成**。
因此该轮构建的 Player 与验收说明具有唯一性，不能在验收闭环前丢弃。

## 2. 构建身份核验（本轮实测）

`build_identity_tg28.json` 声明的 4 个 `assetHashes` 与**当前 main 逐字节一致**：

| 文件 | 声明哈希（前 12 位） | 当前 main 实测 | 结论 |
|---|---|---|---|
| `MRS.Core/UI/PlayerCustomizationUI.cs` | `bc08e83c571f` | `bc08e83c571f…` | 一致 |
| `MRS.Core/Save/PlayerCustomization.cs` | `6e3e7e684543` | `6e3e7e684543…` | 一致 |
| `Tests/Core/PlayerCustomizationEditModeTests.cs` | `6834b4d51649` | `6834b4d51649…` | 一致 |
| `Scenes/MainMenu.unity` | `33ecf397dc6e` | `33ecf397dc6e…` | 一致 |

结论：`TGDev28Player.exe` 确实构建自含 TG-DEV-28 修复的 main 内容，**构建身份可信**。

## 3. 隔离副本与正式 main 的源码比对（防"独有成果丢失"）

对 `AcceptancePlayer/unity-project/Assets` 与正式仓库 `unity-project/Assets` 做了**逐文件 SHA-256 全量比对**：

| 比对项 | 数量 | 结论 |
|---|---|---|
| 隔离副本文件数 / 仓库文件数 | 662 / 715 | — |
| 仅隔离副本存在 | 8 | 全部为构建期产物，已按下方处理 |
| 仅仓库存在 | 61 | 仓库更新（`Screenshots/` 截图、`InitTestScene*` 等测试残留），非独有成果 |
| 同名但哈希不同 | 119 | **117 个仅换行符差异**（副本 CRLF / 仓库 LF，归一化后内容完全相同） |
| 真实内容差异 | 2 | 均为 **git 未跟踪**的 Unity 自动生成 `.meta`（仅 GUID 不同），非独有源码 |

仅隔离副本存在的 8 个文件：

| 文件 | 处理 |
|---|---|
| `MRS.EditorTools/Editor/TGDev27Build.cs`（+meta） | 已归档至 `build-scripts/` |
| `MRS.EditorTools/Editor/TGDev28Build.cs`（+meta） | 已归档至 `build-scripts/` |
| `MRS.EditorTools/Editor/TGDev27HealthProbe.cs`（+meta） | 已归档至 `build-scripts/` |
| `Assets/AddressableAssetsData/link.xml`（+meta） | 已归档至 `build-scripts/`（构建期生成） |

**结论：隔离副本内没有正式仓库缺失的游戏源码或美术/数据资产。** `Library/`（34,835 文件 / 2,367.4 MB）为可再生的 Unity 导入缓存，不迁移。

## 4. 本目录内容（10 文件）

| 文件 | 说明 |
|---|---|
| `TG_DEV_28_REPORT.md` | TG-DEV-28 原始报告（原文照录，未改动） |
| `TG_DEV_27_BUILD_REPORT.md` | TG-DEV-27 原始构建报告（原文照录，未改动） |
| `build_identity_tg28.json` | TG-DEV-28 构建身份（schema `tg28.build.v1`） |
| `build_identity.json` | TG-DEV-27 构建身份（对照基线） |
| `操作说明与身份确认.md` | 验收操作说明（**仅修正路径**，并补充 §9 路径授权提醒） |
| `人工验收清单与结果模板.md` | 验收清单与结果模板（**仅修正路径**） |
| `build-scripts/TGDev28Build.cs` | TG-DEV-28 构建驱动脚本（证据，不可直接执行） |
| `build-scripts/TGDev27Build.cs` | TG-DEV-27 构建驱动脚本（证据，不可直接执行） |
| `build-scripts/TGDev27HealthProbe.cs` | 存活探测脚本（证据，不可直接执行） |
| `build-scripts/link.xml` | Addressables 构建期生成的 link.xml（证据） |
| `MIGRATION_MANIFEST.sha256` | 本目录 10 个文件的 SHA-256（`sha256sum -c` 可校验） |

## 5. 未迁移内容与理由

| 内容 | 体积 | 未迁移理由 |
|---|---|---|
| `unity-project/Library/` | 2,367.4 MB / 34,835 文件 | Unity 导入缓存，可由源码重新生成 |
| `unity-project/`（Assets/Packages/ProjectSettings 其余部分） | 48.0 MB / 662 文件 | 与正式 main 无独有源码（见 §3） |
| `Logs/`（5 个构建与探测日志） | 2.3 MB | 含仓库外绝对路径文本，仅保留在本地 `unity-project/Builds/ManualAcceptance/TG-DEV-28/Logs/`，不提交入库 |
| `Build/Windows/`（两版 Player 及运行依赖） | 290.6 MB / 340 文件 | 运行产物，已迁入 `unity-project/Builds/`（gitignore），本地 `MANIFEST.sha256` 覆盖 351 条 |

## 6. 迁移方式与验证

采用**先复制、后哈希验证、再清理源目录**的顺序，未覆盖任何已有文件（目标目录原本不存在）：

- 复制文件数：351（`Build` + `Logs` + `manual` + `Results`）
- 逐文件 SHA-256 比对：**351/351 一致，0 不一致，0 缺失**
- 本地校验清单：`unity-project/Builds/ManualAcceptance/TG-DEV-28/MANIFEST.sha256`

## 7. 运行验收的前置条件

启动 `TGDev28Player.exe` 会写入 `C:\Users\H\AppData\LocalLow\TGDev27Accept\ManualAcceptance\`（仓库根之外）。
按 `AGENTS.md` §9.3，该写入需要维护者**逐次、逐路径**明确授权，AI 工具不得自行放行。详见 `操作说明与身份确认.md` §1 的授权提醒。

## 8. 源目录清理结果

迁移校验通过后，按 `AGENTS.md` §9.6 用**回收站**（`Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin`）清理源目录，未使用通配符、未永久删除、未清空回收站、未直接操作 `$RECYCLE.BIN`：

| 项 | 结果 |
|---|---|
| 清理对象 | `D:\TGWorkspace\AcceptancePlayer`（精确路径） |
| 清理前 | 35,879 文件 / 2,708.5 MB |
| 清理方式 | 移入回收站（耗时 494.7 s） |
| 清理后 | 路径不存在；空父目录 `D:\TGWorkspace` 亦不存在 |
| D 盘可用空间变化 | 86,716,014,592 → 86,711,263,232 字节（−4.5 MB，即回收站索引开销） |

**结论：从原路径移除 2,708.5 MB，但未产生等量可用空间**——数据进入回收站，仍占用同一磁盘卷。释放需维护者自行清空回收站（本轮不授权）。

## 9. 状态

`TG_DEV_28_ACCEPTANCE_MATERIALS_MIGRATED` —— 材料已保全在授权仓库内；**人工验收本身仍未完成**（I03/I04/I05/I10 仍为 `NOT_TESTED`）。
