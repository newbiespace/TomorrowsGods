<!-- CRLF 声明：本文件统一使用 Windows 标准 CRLF（\r\n）换行符。 -->

# Unity 操作通道操作清单（unity-mcp 实时观察 → unity-cli 无头批处理）

| 字段 | 内容 |
| --- | --- |
| 版本 | v1.0 |
| 状态 | 执行清单（工具侧 runbook，非设计文档） |
| 最后更新 | 2026-11-17 |
| 适用环境 | 本机 Unity 6000.3.13f1（非标准安装）+ unity-mcp（CoplayDev, MIT, 8080）+ WorkBuddy / Qoder / Cursor 等多 AI 工具 |
| 关联 | `AGENTS.md` §3-4、`memory/MEMORY.md`、`memory/2026-11-17.md`、`tools/ci-local-gate.ps1`、`docs/60-执行/03-测试与QA规范.md` |

> 本清单只描述「用哪条通道、怎么调、踩过哪些坑」，不改变也不重新定义任何设计红线；红线以 `AGENTS.md` §2 与 §7 为准。
> 下列命令、端口、症状、耗时全部来自 2026-11-17 的实测，不是理论推断；原始记录见 `memory/2026-11-17.md` 与本目录 `Logs/`。

---

## 0. 一句话决策

| 你要做什么 | 用哪个通道 | 命令形态 | 实测依据 |
| --- | --- | --- | --- |
| 编译校验（A1）、冒烟、EditMode / PlayMode 回归、门禁 | **cli（batchmode）** | `Unity.exe -batchmode ...` | 本批 A1 exit 0 / 冒烟 PASS / 31-31 / 32-32 |
| 跑一次性取证探针、批量数据层验证 | **cli（`[UnityTest]` + `-testFilter`）** | `-runTests ... -testFilter Xxx` | 本批序章探针两次结果一致 |
| 实时看场景层级、手动进 Play 观察画面/手感、读 Console 实时日志 | **mcp（8080）** | 会话内工具调用 | `manage_scene` 历史实测读 LayerSandbox 28 根节点 |
| 只是想确认「现在能不能用」 | **先 mcp 探测，失败即转 cli** | 见 §2 | mcp 断线成本见 §5 |

**分工理由**：cli 是确定性、可重复、可写进脚本的无头通道，编译/测试/批量都靠它；mcp 是唯一能「看见正在运行的编辑器场景」的通道，手动 Play 与实时观察不可替代。两者互不隶属，**不要因为 mcp 连不上就把验证上报成阻塞**——先试 cli。

> ⚠️ 一个项目同一时刻只能有一个 Unity 实例持锁。cli 与 GUI 编辑器**不能并行跑同一个 projectPath**；详见 §5 坑 1。

---

## 1. 环境事实（先记住，省得每次误判）

| 项 | 事实 | 别踩的坑 |
| --- | --- | --- |
| 编辑器版本 | `6000.3.13f1 (8c4f11e4fb20)`，见 `ProjectSettings/ProjectVersion.txt` | 版本锁死，永不升级（`AGENTS.md` §3） |
| 编辑器路径 | `D:\Programs\Unity\UnityEditor\6000.3.13f1\Editor\Unity.exe`（**非标准安装**） | 门禁脚本的标准候选路径 `C:\Program Files\Unity\Hub\Editor` / `D:\Program Files\Unity\Hub\Editor` 都不命中，靠 Hub CLI 回退找到 |
| 路径发现命令 | `%LOCALAPPDATA%\Unity\bin\unity.exe editors list`（制表符分列，按 tab 切才能保住含空格路径） | 输出是表格不是 JSON；筛 `^\s*6000.3.13f1\s` 那一行再取含 `Unity.exe` 的列 |
| mcp 桥接 | `streamableHttp @ http://127.0.0.1:8080/mcp`（`~/.workbuddy/mcp.json` 的 `unityMCP`） | `localhost:8080` 同样生效；服务由编辑器内插件起，**没开编辑器本体就没有 8080** |
| mcp 前提 | Unity **编辑器本体**（`Unity.exe`）在跑 + 插件已加载 + 会话拿到 `mcp__unityMCP__*` 工具 | 只开 `Unity Hub.exe` 不算；2026-11-17 实测 5 个 Hub + Licensing Client ≠ 编辑器 |
| 项目锁 | `unity-project/Temp/UnityLockfile`，Unity 独占 | 锁文件存在即第二个实例启动即失败；进程退出后自动释放 |
| 输入系统 | `activeInputHandler: 1`（只用 Input System Package） | 禁止 `UnityEngine.Input`；Play 探针注入键鼠要 `InputTestFixture` 或纯逻辑层推进 |
| Domain Reload | 工程设置关闭 | 静态字段跨 Play 不自动清；探针/测试开头要 `ResetProgress()` / `InputLock.Unlock()` |

---

## 2. 探测顺序（每次开工先做，只读，不假设）

> 原则：**先 mcp 再 cli；两者都不可用才上报**。不要跳过探测直接说「环境不行」。

### 步骤 1 · 探 mcp（三步，任一失败即判定 mcp 不可用）

```powershell
# 1a. 编辑器本体进程（注意不是 Hub）
Get-CimInstance Win32_Process -Filter "name='Unity.exe'" | Select-Object ProcessId,CommandLine
# 期望：非空且含 -projectPath <本项目>；只有 Unity Hub.exe 不算

# 1b. 8080 是否监听
Get-NetTCPConnection -LocalPort 8080 -State Listen -ErrorAction SilentlyContinue
# 期望：非空

# 1c. 连通性
curl.exe -s -o NUL -w "%{http_code}" http://127.0.0.1:8080/mcp
# 期望：非 000（000 = 连接失败）
```
再看本会话工具列表里有没有 `mcp__unityMCP__*`。**服务活着但会话没加载工具 = 不可用**，等于没接上。

### 步骤 2 · 探 cli（两步）

```powershell
# 2a. 找编辑器路径（Hub CLI 回退，非标准安装也能找到）
$ver = (Select-String "D:\Work\GitHub\Tomorrow-s-Gods\unity-project\ProjectSettings\ProjectVersion.txt" -Pattern "m_EditorVersion: (\S+)").Matches[0].Groups[1].Value
& "$env:LOCALAPPDATA\Unity\bin\unity.exe" editors list | Where-Object { $_ -match "^$ver" }
# 2b. 无害调用：编译即校验（见 §3.1），exit 0 且日志无 error CS 即 cli 可用
```

### 步骤 3 · 判锁

```powershell
# 有 Editor 进程 / UnityLockfile 存在 → cli 会因项目锁失败，先按 §5 坑 1 处理
Test-Path "D:\Work\GitHub\Tomorrow-s-Gods\unity-project\Temp\UnityLockfile"
```

### 步骤 4 · 输出结论（一句话）

形如：`mcp=不可用（无 8080、无 Editor 进程）；cli=可用（batchmode exit 0）；锁=无冲突`。本批 2026-11-17 实测结论即此，详见 §7。

---

## 3. unity-cli 标准命令模板（全部本机实测确认）

> 路径变量：`$U = "D:\Programs\Unity\UnityEditor\6000.3.13f1\Editor\Unity.exe"`，`$P = "D:\Work\GitHub\Tomorrow-s-Gods\unity-project"`。
> 下列均为 **Windows 原生命令行**（PowerShell 里用 `& $U ...`，Bash 里用 `"/d/Programs/.../Unity.exe" ... -projectPath "D:/Work/..."`）。

### 3.1 编译校验（A1）

```powershell
& $U -batchmode -quit -nographics -projectPath $P -logFile "$P\Logs\a1.log"
# 判据：exit=0 且 grep "error CS" 无输出。授权模块噪声 Licensing::Module Error 与编译无关，忽略。
```

### 3.2 指定 executeMethod（一次性 Editor 逻辑 / 冒烟）

```powershell
& $U -batchmode -projectPath $P `
  -executeMethod "MRS.EditorTools.QualityAssurance.QaSmokeTest.RunBatchSmoke" `
  -quit -nographics -logFile "$P\Logs\smoke.log"
# -executeMethod 进进程即先完成编译，0 error 才会执行到方法体；RunBatchSmoke 自己写 Logs/QA_Smoke_*.md 后 EditorApplication.Exit。
# 实测：exit 0，报告 SUMMARY: PASS。
```
其他 `-executeMethod` 入口从 `MRS.EditorTools` 下 `[MenuItem]` / `public static void` 找；例如 CsvImporter、QaSmokeTest 等。

### 3.3 跑测试（EditMode / PlayMode；Play 探针也走这条）

```powershell
# EditMode（实测 31 例 1.6s）
& $U -batchmode -projectPath $P -runTests -testPlatform EditMode `
  -testResults "$P\Logs\edit.xml" -nographics -logFile "$P\Logs\edit.log"

# PlayMode 全量（实测 32 例）
& $U -batchmode -projectPath $P -runTests -testPlatform PlayMode `
  -testResults "$P\Logs\play.xml" -logFile "$P\Logs\play.log"

# 单测探针（-testFilter 精准跑某个类；本批序章探针两次都这么跑）
& $U -batchmode -nographics -projectPath $P -runTests -testPlatform PlayMode `
  -testFilter "PrologueProbeTempTests" `
  -testResults "$P\Logs\probe.xml" -logFile "$P\Logs\probe.log"
```
**红线**：`-runTests` **绝不能带 `-quit`** —— 原生 quit 会抢在测试回调前退出（表现：加载完即 Shut down、exit=1、零测试）。test-framework 1.6.0 的 TestStarter 自己负责退出码与结果 XML。
判据：读结果 XML 的 `test-run.total / failed`；`result="Passed"` 才算过。

### 3.4 门禁（三步：冒烟 → EditMode → PlayMode）

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& "D:\Work\GitHub\Tomorrow-s-Gods\tools\ci-local-gate.ps1" -UnityEditorExe $U
# 期望：G1+G3 冒烟 PASS → EditMode 31/31 → PlayMode 32/32 → SUMMARY: PASS
# 可单跑：-Only smoke|edit|play
```
Bash 侧如果直接 `powershell.exe -File` 会被跨 shell 安全策略拦，用 PowerShell 工具原生执行即可；执行策略拦截就加 `Set-ExecutionPolicy -Scope Process Bypass`（见 §5 坑 4）。

### 3.5 关键区分：谁会阻塞等待

| 调用方式 | 是否等到 Unity 真退出 | 适合 |
| --- | --- | --- |
| Bash 直接 `"/d/.../Unity.exe" -batchmode ...` | **是**（实测 exit 码可信） | 单条编译/测试/探针 |
| PowerShell `& $U -batchmode -quit ...`（`-quit` 型） | 基本是 | 编译、executeMethod |
| PowerShell `& $U -batchmode -runTests ...`（无 `-quit`） | **否**（见坑 4） | 门禁脚本内部；外层需另行确认进程真的结束 |

---

## 4. unity-mcp 使用要点

| 项 | 内容 |
| --- | --- |
| 桥接端口 | `8080`，`streamableHttp @ http://127.0.0.1:8080/mcp`；`~/.workbuddy/mcp.json` 与 Qoder `~/.qoder-cn/settings.json` 均按此配 |
| 启动前提 | Unity **编辑器本体**打开本项目 + `com.coplaydev.unity-mcp` 插件在编辑器内起服务 + 会话工具列表含 `mcp__unityMCP__*` |
| 典型用途 | `manage_scene` 读实时场景层级 / `read_console` 读实时日志 / `run_tests` / 手动 Play 观察画面与输入手感 |
| 断线重连 | 编辑器关闭再开、域重载、崩溃后 8080 会消失；重连成本见 §5 坑 3。重连后先 `manage_scene(get_active)` 探活 |
| 与 cli 互斥 | mcp 活着 = 编辑器本体在跑 = 项目被锁；此时**不要**用 cli 跑同项目（见坑 1） |

---

## 5. 已知坑（都是本批或历史踩过、有实测证据的）

### 坑 1 · 编辑器开着时 cli 项目锁冲突（本批 2026-11-17 实测）

- **症状**：第二个 Unity 实例启动即打印
  `It looks like another Unity instance is running with this project open. Multiple Unity instances cannot open the same project.`，exit=1，`UnityLockfile` 存在且被占用。
- **本批触发场景**：门禁 PlayMode 步的进程还没真正退出（PowerShell `&` 不等待，见坑 4），紧接着跑探针，直接撞锁。
- **解法**：`Get-CimInstance Win32_Process -Filter "name='Unity.exe'"` 找到持锁 PID，确认它是自己的测试进程后 `$p.WaitForExit(180000)` 等它退出；`Test-Path Temp/UnityLockfile` 为 false 再跑下一条。**绝不要删锁文件来"解锁"**——那会让两个实例同时写 Library，工程可能损坏。
- **设计约定**：cli 门禁/探针前先确认无 Editor 进程占用；mcp 使用时不跑 cli。

### 坑 2 · cli 看不到实时场景，Play 验证要靠探针

- cli batchmode 无图形上下文，不能"看着 Game 视图手动走一遍"。要验证剧情/流程，写一次性 `[UnityTest]` 放进 `Assets/_Project/Tests/PlayMode/`，用 `-testFilter` 跑，**跑完即删**（`AGENTS.md` 禁止删除资产，但自己新建的临时探针文件属于本次临时产物，删自己刚建的探针不违反禁令；删前用 `git status` 确认它是本批 untracked）。
- 探针里用公开 API 推进/取证（`DialogueRunner.Advance()` / `CurrentNode` / `WorldStateDirector.CurrentLayer` / 反射读私有 `s_stepId`），别依赖 UI 打字机时序。
- 需要真实键鼠手感（抖动、描边、点击）时才必须 mcp 手动 Play——那是 cli 探针证明不了的层（`DialogueInputPlayModeTests` 已用 `InputTestFixture` 覆盖自动层，人工观感仍需 mcp）。

### 坑 3 · mcp 断线后重连成本

- 编辑器一关 / 域重载 / 崩溃，8080 立刻消失，会话内工具变成不可用；重连要重新开编辑器本体、等插件起服务、确认会话拿到工具，再用 `manage_scene(get_active)` 探活。
- 多次实测（10-31 / 11-02 / 11-17）mcp 不是常驻可靠的，所以**任何验证都要有 cli 兜底**，不能把关键路径押在 mcp 上。

### 坑 4 · PowerShell `& Unity.exe` 对 `-runTests` 不阻塞，门禁"假 PASS"

- 门禁脚本用 `& $UnityEditorExe @common @ExtraArgs | Out-Null` 起 PlayMode 步（无 `-quit`），PowerShell 在进程真正结束前就返回，`$LASTEXITCODE` 可能是 0 —— 脚本报 `SUMMARY: PASS` 时，Unity 测试进程可能**还在跑并占着锁**。
- 判据：结果 XML 的 `test-run` 是否写全 + `Get-CimInstance ... Unity.exe` 是否还有进程。
- 处置：单条命令优先用 Bash 直调（会真等待）；跑门禁后如果要接着跑别的，先按坑 1 确认进程退出。

### 坑 5 · PlayMode 关闭 Domain Reload 的静态残留

- 工程关闭 Domain Reload，静态字段（`s_stepId` / `InputLock` / `WorldStateDirector` 事件）跨 Play 不自动清。测试/探针开头必须 `Chapter1Director.ResetProgress()` + `InputLock.Unlock()`，并把场景里的 `SaveSystem` GameObject 停掉，避免自动存档覆盖开发机真实 `save_auto.json`。

---

## 6. 切换时机（什么时候用哪条 / 都要）

| 场景 | 通道 | 理由 |
| --- | --- | --- |
| 每次改完 C# 立刻校验 | 只 cli | 编译是确定性无头操作，几秒出结果 |
| 跑门禁 / 批量回归 / CI | 只 cli | 要可脚本化、可重复、可进 GitHub Actions |
| 跑一次性流程/数据探针 | 只 cli | `-testFilter` 精准、结果 XML 可取证，跑完即删 |
| 看当前场景层级、读实时 Console、手动进 Play 看画面与输入手感 | 只 mcp | 只有它连着正在运行的编辑器 |
| 先编译再手动看效果 | **两者都要**：先 cli 编译到零 error，再 mcp 打开场景手动 Play | cli 保证产出能编译，mcp 保证人眼/手感验收；注意先退出 cli 进程释放锁 |
| mcp 连不上但要交付验证 | 转 cli，别上报阻塞 | 本清单 §7 就是这种场景补跑成功的实例 |

---

## 7. 验证案例：2026-11-17 序章三项补跑（证明优先级不是拍脑袋）

**背景**：上一批建了 `PrologueScene` + `PrologueExitController` + `ch0.asset` 交棒胶水，但因"编辑器未开、8080 无监听、会话无 mcp 工具"停在"环境阻塞"汇报。本批用户裁决"先用 cli 补完 A1 + 门禁 + Play，再写 runbook"。

### 7.1 探测结论（先 mcp 后 cli）

| 通道 | 实测 | 结论 |
| --- | --- | --- |
| mcp | 无 8080 监听；只有 5 个 `Unity Hub.exe` + Licensing Client、**无 `Unity.exe` 编辑器本体**；会话无 `mcp__unityMCP__*` 工具 | **不可用** |
| cli | Hub CLI 找到非标准路径 `D:\Programs\Unity\UnityEditor\6000.3.13f1\Editor\Unity.exe`；batchmode exit 0 | **可用** |
| 锁 | 初始无 `UnityLockfile`、无 Editor 进程 | **无冲突**（后来门禁残留进程短暂触发过，见坑 1） |

→ 按 §0/§2 决策：**全部转 cli**，不上报阻塞。

### 7.2 A1 编译（cli）

```
Unity.exe -batchmode -quit -nographics -projectPath <P> -logFile Logs/a1_compile_20261117.log
```
exit 0，`error CS` / `Compilation failed` 计数 0；`PrologueExitController.cs` 零 error。删探针后又跑一次 `a1_final`，同样 exit 0、零 error。本 agent 未改任何生产代码（但见 §7.4 注：期间 `DialogueRunner.cs` 被外部并发修改，两次编译都成功覆盖了它）。

### 7.3 门禁（cli）

```
powershell -File tools/ci-local-gate.ps1 -UnityEditorExe <U>
G1+G3 冒烟 PASS → EditMode 31/31 → PlayMode 32/32 → SUMMARY: PASS
```
32 条 PlayMode 无回归。

### 7.4 Play 验证 PrologueScene（cli 临时探针，已删）

一次性 `PrologueProbeTempTests.FullProbe` 放进 Tests/PlayMode，用 `-testFilter` 跑两次（第二次先排除了残留锁进程），**两次结果完全一致**：

```
dialogueEnd#1 step=prologue_shop    layer=Surface
dialogueEnd#2 step=prologue_reflectia layer=Reflectia
dialogueEnd#3 step=prologue_reflectia layer=Reflectia
nodes=p01→…→p29, p30→…→p49, p60→…→p79   （三幕各从入口走到 End）
endCount=3  finalStep=prologue_reflectia layer=Reflectia
setLayer pre=Surface → post=Reflectia        （幕③ setLayer 生效）
sceneAfterExit=LayerSandbox                  （出口按钮触发后切场景）
ch1Step=surface_chat  director=True          （第一章从 surface_chat 起）
```
结果 XML `result="Passed"`。跑完即删探针，`git status` 确认无残留；删后重编译仍零 error。

> ⚠️ **与上一批日志（08:32–08:40 段）"幕②卡住、endCount=2、`node=<null>`"的结论不同，根因是生产代码在期间被外部修复了，不是探针驱动问题**：
> - 文件 mtime 显示 `DialogueRunner.cs` 在 **09:03:02** 被修改（本 agent 全程未编辑它），改的正是上一批建议的 `End()` 重入 bug——把 `_onComplete` 的清空提前到回调之前（`var cb = _onComplete; _onComplete = null; cb?.Invoke(); OnDialogueEnded?.Invoke();`）。
> - 时间线：本批第一次 A1 编译在 09:01:37（仍是旧代码），两次探针在 09:06 / 09:08（已是修复后代码）。所以两次探针一致，是**同一份已修复代码**下的一致性，不是"未改代码也跑通"。
> - 这正是 cli 反复可跑的价值：它让"是否可复现"变得可核验，并暴露出代码在两次验证之间被改动的事实。**任何跨批次结果对比都要先看 mtime / git diff，再下结论。**
> - 本次未修改任何生产 C#；`DialogueRunner.cs` 的改动来自外部（用户本人或其他工具会话），本批只做验证与文档。

### 7.5 结论

| 遗留三项 | 本批结果 |
| --- | --- |
| A1 编译 | ✅ 补完（exit 0，零 error，两次） |
| 门禁 32 条 | ✅ 补完（PASS，无回归） |
| Play 三幕 / 切层 / 交棒 | ✅ 补完（探针两次一致，全过，探针已删） |

本批所有命令均实测过；没有"cli 做不了、只能 mcp"的操作被伪装成跑过——手动看画面/手感仍属 mcp 范畴，本批未声称完成。

---

## 8. 红线自检

- 本清单为工具侧操作文档，不修改 `README.md`、冻结基线或五条设计红线表述，仅引用；
- 本批（本 agent）未改 PrologueScene / PrologueExitController / 03 三态栏 / 第一章 / 任何 CSV，未改任何生产 C#；期间 `DialogueRunner.cs` 被外部于 09:03 并发修改（见 §7.4），非本批产物，已如实记录未冒领；
- 临时探针跑完即删，未删任何既有资产；
- 0 次生成调用；
- 全文 CRLF + UTF-8 无 BOM。
