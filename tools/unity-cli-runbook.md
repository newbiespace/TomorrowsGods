# Unity CLI / batchmode runbook

> 工具侧 runbook（不打包进游戏）。本仓库所有 `.md` 必须 CRLF。
> 2026-11-17 建立，起因：MCP 未连通时改走 CLI，误触 `ConfigureDemoScenes` 导致 Build Settings 被重写。
> MCP / CLI 通道优先级与切换时机见 `tools/unity-channel-runbook.md`；本文件只管 CLI 命令与副作用恢复。

## 1. 编辑器路径

Unity 6.3 LTS 锁死 `6000.3.13f1`。本机为非标准安装，MCP/标准路径探测不到时用 Hub CLI 查：

```powershell
& "$env:LOCALAPPDATA\Unity\bin\unity.exe" editors list
```

本批实测路径：

```text
D:\Programs\Unity\UnityEditor\6000.3.13f1\Editor\Unity.exe
```

门禁脚本可直接指定：

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& 'D:\Work\GitHub\Tomorrow-s-Gods\tools\ci-local-gate.ps1' `
  -UnityEditorExe 'D:\Programs\Unity\UnityEditor\6000.3.13f1\Editor\Unity.exe' `
  -ProjectPath 'D:\Work\GitHub\Tomorrow-s-Gods\unity-project'
```

## 2. ⚠️ `ConfigureDemoScenes` 副作用（必读）

`MRS.EditorTools.BuildScript.ConfigureDemoScenes` **不是只读的构建检查**。它按 `DemoSceneNames` 白名单整体重写 `ProjectSettings/EditorBuildSettings.asset`：

- 白名单内场景置 `enabled: 1`；
- **全库其余场景一律置 `enabled: 0`**（包括 `PrologueScene`、`DialogueTest`、`Sandbox` 等非 Demo 场景）；
- 可能插入 `InitTestScene...` 临时条目；
- 即便只是想「用 executeMethod 探一下 batchmode 能不能启动」，也会留下真实 diff。

本批曾因此把刚加好的 PrologueScene 变成 `enabled: 0`，并关掉 DialogueTest / Sandbox。

### 恢复步骤

1. 先看 diff，确认只动过 Build Settings：

```bash
git diff -- unity-project/ProjectSettings/EditorBuildSettings.asset
```

2. 从 HEAD 恢复，再只重放本任务需要的场景条目（例：PrologueScene 三条）：

```bash
git checkout HEAD -- unity-project/ProjectSettings/EditorBuildSettings.asset
```

3. 重新插入本任务需要的条目后，再次 `git diff` 自检，期望 diff 只有新增的 3 行：

```yaml
- enabled: 1
  path: Assets/_Project/Scenes/PrologueScene.unity
  guid: a4b9c27bb95c4c62ac06b67a1dc44f15
```

4. **不要用 `ConfigureDemoScenes` 做 CLI 连通性探测**。要探通用 `-executeMethod MRS.EditorTools.QualityAssurance.QaSmokeTest.RunBatchSmoke` 或直接 `-quit` 编译；两者不改 Build Settings。

## 3. batchmode 常用命令

编译（零 error / warning 为准）：

```bash
Unity.exe -batchmode -projectPath <proj> -logFile <log> -quit -nographics
```

跑指定 PlayMode 测试（**不要加 `-quit`**，测试框架自己退出）：

```bash
Unity.exe -batchmode -projectPath <proj> -logFile <log> \
  -runTests -testPlatform PlayMode -testResults <xml> -testFilter <FullName>
```

## 4. 两个踩坑点

- **PowerShell 直接 `& Unity.exe` 不等待 GUI 进程**：首跑日志只到 `Compiling Scripts` 就返回、`$LASTEXITCODE` 为空。改用 Bash 直调（会等待）或在 PowerShell 用 `Start-Process -Wait`。门禁脚本经 PowerShell 调用时偶发首轮 exit=1（日志只有 `return code 1`、无 CS 错误），重试一次即过；若日志有 `error CS` 则按真实编译错误处理。
- **同时只能开一个 Unity 实例**：若日志出现 `It looks like another Unity instance is running with this project open`，先查 `Get-Process Unity`，等其退出再跑，不要强杀别人的编辑器。
