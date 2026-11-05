<!-- CRLF 声明：本文件统一使用 Windows 标准 CRLF（\r\n）换行符。 -->

# ComfyUI 双模式出图操作清单（DML 试构图 → CPU 出成品草稿）

| 字段 | 内容 |
| --- | --- |
| 版本 | v1.0 |
| 状态 | 执行清单（工具侧 runbook，非设计文档） |
| 最后更新 | 2026-11-06 |
| 适用环境 | 本机 `D:\AI\ComfyUI` 0.3.75 / Python 3.12.14 / AMD Radeon 780M + torch-directml |
| 关联 | `docs/20-美术/03-Unity2D美术量产规范与AI提示词库.md`、`docs/00-项目规则规范.md`、`memory/2026-11-05.md`、`memory/2026-11-06.md` |
| 配套文件 | `tools/comfyui_txt2img_api_template.json` |

> 本清单只描述「怎么把图稳定跑出来」，不改变也不重新定义任何设计红线；红线以 `AGENTS.md` §2 与美术量产规范原文为准。
> 下列数值全部来自 2026-11-05 / 11-06 两天的实测，不是理论推断；实测原始记录见 `memory/2026-11-05.md`、`memory/2026-11-06.md`。

---

## 0. 一句话决策

| 你要做什么 | 用哪个模式 | 尺寸 / 步数 | 单张参考耗时 |
| --- | --- | --- | --- |
| 快速筛构图、试 prompt、批量出小样 | **DirectML**（`start_directml.bat`） | 384×384 / 12 步 | 约 23s |
| 定稿后要一张高分辨率草稿 | **CPU**（`start_cpu.bat`） | 512×768 或 768×768 / 12 步 | 约 3.5 / 5.8 分钟 |
| 20B 级大模型（qwen_image / z_image_turbo / ltx-2.3） | **本机都不要跑** | — | 物理内存不足，加载即 OOM |

**分工理由**：DML 快但堆脆弱，11-06 连 512² 都三轮全灭；CPU 慢约 5 倍但没有堆上限，768² 一次通过。用 DML 换速度，用 CPU 换确定性。

> ⚠️ 两个实例不能共用 8188，切换必须停服重启，不要试图同时开两个。

---

## 1. 环境事实（先记住，省得每次误判）

| 项 | 事实 | 别踩的坑 |
| --- | --- | --- |
| 后端 | `--directml`（torch-directml，设备名 `privateuseone`），**不是 CPU-only，也不是 CUDA** | `torch 2.4.1+cpu` 只是 wheel 构建标签，DirectML 由 `torch-directml` 单独提供 |
| 显存读数 | `vram_total = vram_free = 1073741824`（1 GB） | 上游 `comfy/model_management.py` 因 `torch_directml.gpu_memory()` 全返 0 而硬编码的占位值，**不代表只有 1 GB 显存** |
| CPU 模式读数 | `Total VRAM 24363 MB, total RAM 24363 MB`、`Set vram state to: DISABLED` | 这里上报的是系统内存，不是显存；CPU 侧没有 DML 堆上限 |
| 模型路径 | `D:\AI\ComfyUI\models` 是 **Junction**，指向 `F:\ComfyUI\models` | `extra_model_paths.yaml` **不存在也不需要创建**；health 里 `check extra_model_paths.yaml` 是针对空目录的通用提示，照着建 YAML 属于误修 |
| 模型库 | 12 个模型：checkpoints 2 / diffusion_models 2 / loras 3 / vae 2 / text_encoders 3，另有 vae_approx 8 | 仅 `controlnet` 为空（只有 0 字节占位文件）；VAE / LoRA 已齐，不用再补 |
| 启动脚本 | `start_directml.bat` = `--directml --highvram`；`start_cpu.bat` = `--cpu` | 两者都 `--listen 127.0.0.1 --port 8188`；`start_directml.bat` 自带端口占用检查 |
| 基准模型 | `DreamShaper_8_pruned.safetensors`（SD1.5，2.13 GB） | 11-06 已与 `models.bak` 副本核对 SHA256 一致、全量顺序读取无错，文件完整性无需再验 |

**为什么必须用 `--highvram`**：上游对 DML 把可用显存硬编码成 1 GB，`--lowvram` 会据此把模型逐层卸载，而 DML 的逐层流式路径在 native 层直接 `0xc0000005` 崩。详见 `memory/2026-11-05.md`。

---

## 2. 安全参数（实测边界，2026-11-06）

统一条件：DreamShaper_8 / euler + normal / 12 步 / cfg 7 / seed 20261105 / 同 prompt，全部走**显式 API 工作流**。

| 模式 | 尺寸 | 结果 | 耗时 | 出处 |
| --- | --- | --- | --- | --- |
| DML | 384×384（0.147MP） | ✅ 成功，目视合格 | 23.06s | 11-06 |
| DML | 512×512 | ❌ 三轮全灭：两次 `0xc0000005` 硬崩 + 一次 DML heap OOM 伪装 | — | 11-06 |
| DML | 512×768（0.39MP） | ✅ 成功（单次） | 41.47s | 11-05 |
| DML | 640×640 | ⚠️ 不确定：一次 step 6 OOM，一次干净进程跑完 | 30.20s | 11-05 |
| DML | 768×768 | ❌ 不可靠：step 0 / 3 OOM，一次 step 9/12 静默带走进程 | — | 11-05 |
| **CPU** | **512×768** | ✅ 成功，14.98 s/it | **211.33s** | 11-06 |
| **CPU** | **768×768** | ✅ 成功，27.40 s/it | **347.47s** | 11-06 |

### 由此定下的规矩

1. **DML 只保底 384×384**。不要因为 11-05 某次 512×768 通过就照抄 —— 11-05 日志原话是「失败不是确定性的分辨率上限，而是 DML 堆的碎片/顺序敏感，任何『某尺寸能跑』的单次结论都不可信」。
2. **需要 ≥512 边长就切 CPU**，别为 512² 反复重启硬扛。11-06 特意用干净进程 + 11-05 完全同参数复测 512²，仍然崩。
3. **每次只投一个任务**，DML 侧尤其重要：一次 OOM 会污染整个进程，后续任务全部返回垃圾错误。
4. CPU 侧轮询超时给足：512×768 约 3.5 分钟、768² 约 5.8 分钟，**建议 ≥420s**（模型已缓存时更快）。
5. 别用 `generate_image` 高层接口做基准：默认值不透明，11-06 第一次实测就触发 DML 硬崩。用显式 API 工作流，参数全部可见、可复现。

---

## 3. 标准流程

### 阶段 A · DML 快速筛构图

1. 确认服务在用且是 DML：
   ```powershell
   (Invoke-WebRequest 'http://127.0.0.1:8188/system_stats' -UseBasicParsing).Content | ConvertFrom-Json | Select-Object -ExpandProperty devices
   ```
   期望 `name = privateuseone`。若返回 `cpu`，说明当前是 CPU 实例，按阶段 B 反向切回。
2. 用 `tools/comfyui_txt2img_api_template.json` 提交 384×384 任务（见 §4）。
3. 轮询 `/history/{prompt_id}`，取 `outputs` 里的文件名，到 `D:\AI\ComfyUI\output\` 目视挑图。
4. 挑中的构图记下 **seed + prompt + 尺寸**，作为阶段 C 的输入。

### 阶段 B · 切到 CPU 模式

1. **精确停服**（只杀 ComfyUI 的父子进程，不误伤其他 python）：
   ```powershell
   Get-CimInstance Win32_Process | Where-Object { $_.Name -like 'python*' -and $_.CommandLine -like '*main.py*--port 8188*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
   Start-Sleep -Milliseconds 1500
   Get-NetTCPConnection -LocalPort 8188 -State Listen -ErrorAction SilentlyContinue   # 应无输出
   ```
2. 启动 CPU 实例：双击 `D:\AI\ComfyUI\start_cpu.bat`，或命令行
   `cd /d D:\AI\ComfyUI && .\venv\Scripts\python.exe main.py --cpu --listen 127.0.0.1 --port 8188`。
3. 验证就绪（等 10–60s）：`/system_stats` 返回 200、`devices[0].name = cpu`、启动日志出现 `Set vram state to: DISABLED`。

### 阶段 C · CPU 出高分辨率成品草稿

1. 把模板里 `4.inputs.width / height` 改成 `512 / 768` 或 `768 / 768`，**seed / prompt 保持阶段 A 选中的值**，提交。
2. 轮询 `/history/{prompt_id}`，超时 ≥420s；成功后 `status.status_str = success`。
3. 目视验收：构图、色调、无纯黑纯白高对比、无可读文字、无损坏伪影（见 §6）。

### 阶段 D · 恢复 DML（收尾必做）

1. 用阶段 B 第 1 步同样的方法精确停 CPU 进程、确认端口释放。
2. 双击 `start_directml.bat`（或命令行 `main.py --directml --highvram --listen 127.0.0.1 --port 8188`）。
3. 验证 `/system_stats` = 200、`privateuseone`、日志 `Set vram state to: HIGH_VRAM`、`/queue` 为 0 running / 0 pending。

> **推荐由你本人双击 .bat 来启停**。AI 会话里用后台任务拉起的实例父进程不是常驻进程，会话结束可能被回收；`.bat` 起来的窗口才是稳定实例。

---

## 4. 提交任务（显式 API 工作流）

配套 `tools/comfyui_txt2img_api_template.json` 是 7 节点的 API 格式图（CheckpointLoaderSimple → 双 CLIPTextEncode → EmptyLatentImage → KSampler → VAEDecode → SaveImage），**默认 384×384 / 12 步 / seed 20261105**，改尺寸只动节点 `4`。

```powershell
$wf    = Get-Content -Raw 'D:\Work\GitHub\Tomorrow-s-Gods\tools\comfyui_txt2img_api_template.json' | ConvertFrom-Json
# 例：切到 CPU 成品档
$wf.'4'.inputs.width  = 512
$wf.'4'.inputs.height = 768
$body = @{ prompt = $wf } | ConvertTo-Json -Depth 12
$r = Invoke-RestMethod -Uri 'http://127.0.0.1:8188/prompt' -Method Post -ContentType 'application/json' -Body $body
$r.prompt_id        # 拿这个 id 去轮询

# 轮询（CPU 档把 240 改成 420 以上）
$id = $r.prompt_id; $deadline = (Get-Date).AddSeconds(420)
while ((Get-Date) -lt $deadline) {
  try { $h = Invoke-RestMethod "http://127.0.0.1:8188/history/$id" -TimeoutSec 5
        if ($h.PSObject.Properties.Name -contains $id) { $h.$id | ConvertTo-Json -Depth 6; break } } catch {}
  Start-Sleep -Seconds 3
}
```

要点：

- ComfyUI 的 `/prompt` 需要包一层 `{"prompt": <工作流>}`，不能直接把 7 节点图 POST 上去。
- `enqueue_workflow` 这类 MCP 工具提交的是已包装好的图，种子按原值使用、不会重新随机，适合复现。
- `filename_prefix` 建议带日期与模式（如 `concept_1106_dml_384` / `concept_1106_cpu_768`），便于在 `output/` 里区分草稿档位。

---

## 5. 故障判读速查（都是踩过的坑）

| 现象 | 真正原因 | 处置 |
| --- | --- | --- |
| `UnicodeDecodeError: 'utf-8' codec can't decode byte 0x..` | **DML OOM 的伪装**：native 分配失败的字节被当错误文本解码，栈会落在 `F.linear` / `attention.py` 这类无辜位置 | 回去找同一时刻的 `DML allocator out of memory!` 行；**重启进程**，不要继续投任务 |
| `dml_heap_allocator.cc:120 DML allocator out of memory!` | DML 堆耗尽（碎片 / 顺序敏感） | 降尺寸到 384²，或切 CPU；重启后再试 |
| `torch_directml_native.cp312-win_amd64.pyd` / 异常码 `0xc0000005` / 端口 8188 消失 | DML native 层硬崩（Windows 事件日志 Id 1000 与 WER 报告可查） | 重启服务；该尺寸不要再在 DML 上试 |
| 一次 OOM 后，连极小索引都报奇怪错误 | **一次 OOM 污染整个进程**，进程不可恢复 | 必须重启；「0.02 秒失败」不是尺寸问题 |
| `OSError: [Errno 10048] ... bind 8188` | 旧实例仍占端口（常是已 OOM 但窗口未关的僵尸进程） | `start_directml.bat` 会打印占用 PID 并退出；精确停服后重开 |
| `loaded completely; 95367431640625005117571072.00 MB usable` | DML 显存上报为 0 后 ComfyUI 算出的垃圾值 | 忽略，不是真占用 |
| `controlnet: EMPTY / check extra_model_paths.yaml` | 只是 `models/controlnet` 里有个 0 字节占位文件 | **不要建 YAML**，模型库已通过 Junction 正确加载 |
| CPU 档轮询一直拿不到 history | 任务还在跑（768² 约 350s），不是失败 | 延长超时；顺手看启动日志的 `s/it` 进度条 |

---

## 6. 交付与合规（每次出图都要过）

- **AI 只出草稿**：最终资产必须人工重绘 + 统一上色，保证风格一致并满足 Steam AI 披露口径（见 `memory/MEMORY.md`「关键约束」与 `docs/20-美术/03-Unity2D美术量产规范与AI提示词库.md` 定位段）。
- **无字底图**：任何含可读文字的美术贴图一律不留字，文字由运行时 UI Localization 叠加；模板的 negative prompt 已含 `text, watermark`，出图后仍需目视确认（见该规范开头红线）。
- **色板底线**：不出现纯黑 `#000000` / 纯白 `#FFFFFF`，最深暗部用带色的黑（见该规范 §2.3 硬规则）；模板 negative prompt 已含 `high contrast, pure black, pure white`。
- **设计红线**：遵循 `AGENTS.md` §2 五条（含不出现真实人物姓名、宗教布道及纯黑纯白高对比画面），本清单不另行定义。
- **文件落点**：草稿留在 `D:\AI\ComfyUI\output\`，**不入库**；`concept-art/` 的概念图原图同样不入库、不直接入包。
- **格式**：本清单与后续修订必须 CRLF + UTF-8 无 BOM（`docs/00-项目规则规范.md`）。

---

## 7. 遗留与维护

| 项 | 状态 / 建议 |
| --- | --- |
| `torchaudio` | 启动报错已消失，但 `requirements_local.txt` 仍未加回依赖，**重建 venv 会复发**（11-04/11-05 既有遗留） |
| `transformers>=4.50.3` 无上界 | 装到 5.17.0，启动日志有一条禁用 PyTorch 的警告；SD1.5 不依赖它，当前无功能影响，别贸然降级 |
| `F:` 盘 | `DriveType=2 / Removable` + exFAT，123 GB 总量、**仅剩约 17 GB**，模型实占 87.54 GB。Junction 依赖盘符与挂载，拔盘 / 换盘符会让模型库瞬间消失且 ComfyUI 静默退回空库 —— 属单点风险，建议后续迁到固定内置盘 |
| 20B 级模型 | `ltx-2.3-22b-distilled-fp8` 28.2 GB、`qwen_image_fp8_e4m3fn` 19.5 GB、`z_image_turbo_bf16` 11.7 GB、`gemma_3_12B_it_fp4` 9.0 GB；本机总内存 23.79 GB，**不建议测**，与「分辨率堆上限」是两回事 |
| ControlNet | 仍为空；水彩概念图方向非必需，且 F: 余量有限，不必为它补料 |
| 诊断日志 | `D:\AI\ComfyUI\comfyui_*_1106*.log` 保留作证据；清理请人工执行 |
| 服务归属 | 若实例是 AI 会话后台任务拉起的，会话结束可能被回收；收尾请按阶段 D 由本人双击 `.bat` 重建 |

**维护约定**：每次新增实测数据后，把「模式 / 尺寸 / 结果 / 耗时 / 出处」回填 §2 表格，并在 `memory/YYYY-MM-DD.md` 追加原始记录；不要只改本表而删掉历史行 —— DML 的「某尺寸能跑」单次结论本来就不可靠，多行并列才是有价值的证据。

---

## 8. 红线自检

- 本清单为工具侧操作文档，不修改 `README.md`、冻结基线或五条设计红线的表述，仅引用；
- 不碰 Unity 工程、不改模型配置、不删资产、不 push；
- 出图内容为虚构场景，草稿不入库；
- 全文 CRLF + UTF-8 无 BOM。
