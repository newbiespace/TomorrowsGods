# 历史 worktree 逐项分类

## TG-DEV-18 worktree: D:\GitHub\TG-TGDEV18-AudioDatabase (38 项)

| 分类 | 项目 | 依据 |
|---|---|---|
| A 已入 main | `unity-project/Assets/AddressableAssetsData.meta` | main 中存在同路径版本；worktree 差异仅为 Unity 重新生成 GUID。 |
| B Unity 可再生 | `Assets/AddHashToBundleNameTaskTestsTestData.meta`, `Assets/GenerateLocationListsTaskTestsTestData.meta`, `Assets/Temp.meta`, `Assets/TempGen.meta`, `Assets/TestScenes.meta`, `Assets/TempGen/` | 均为 Unity/Addressables 测试生成的 folder meta 与测试夹具，非项目独有源码。 |
| C 测试探针/结果 | `Assets/_Project/Scripts/MRS.EditorTools/Editor/TGDev18EditModeRunner.cs` + `.meta` | worktree-only EditMode runner，源码已归档至 `TG-DEV-18/worktree-sources/`。 |
| B Unity 可再生 | `unity-project/Library_embedded_1796088796/` | Unity Library 缓存副本。 |
| B Unity 可再生 | 23 个 `Packages/com.unity.*_embedded_backup_1796088796/` | 逐项与正式工程 `Library/PackageCache` 官方包比对：21 个逐字节一致；`com.unity.2d.sprite` 仅 6 个 `.meta` 因 Unity 版本序列化升级不同；`com.unity.searcher` 仅多一个 0 字节 Unity 同步临时文件。均可由 UPM 重新生成。 |
| B 可再生备份 | `Packages/manifest.json.embedded-1796088796`, `packages-lock.json.embedded-1796088796`, `manifest.json.worktree-backup-1796086049`, `packages-lock.json.worktree-backup-1796086049` | 前两者为包嵌入操作生成的清单快照；后两者与当前/main 文件一致或为旧快照。 |
| B Unity 可再生 | `ProjectSettings/ScriptableBuildPipeline.json` | Scriptable Build Pipeline 包生成的默认设置，无自定义值。 |

结论：唯一需要保留的独有成果是 TGDev18EditModeRunner.cs（+.meta），已归档并校验；其余为 A/B 类。

## TG-DEV-23 detached worktree: <TEST_ROOT>\Project\unity-project (4 项)

| 分类 | 项目 | 依据 |
|---|---|---|
| B 环境差异 | `unity-project/Packages/manifest.json` | 仅删除 `com.coplaydev.unity-mcp`，用于隔离 UPM 卡顿；差异已归档至 `TG-DEV-23/worktree-diffs/`。 |
| B 环境差异 | `unity-project/Packages/packages-lock.json` | 同上，仅移除 MCP 包的 17 行锁定记录；差异已归档。 |
| C 测试探针 | `Assets/_Project/Scripts/MRS.Core/Dev/TGDev23PresentationProbe.cs` | 独有 isolated-only 呈现探针，已归档至 `TG-DEV-23/worktree-sources/`。 |
| C 构建脚本 | `Assets/_Project/Scripts/MRS.EditorTools/Editor/TGDev23Build.cs` | 独有 isolated-only 构建脚本，已归档至 `TG-DEV-23/worktree-sources/`。 |

结论：无 D/E 类独有成果；C 类已归档并校验，可按正常流程移除 worktree。
