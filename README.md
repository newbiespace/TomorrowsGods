# 明日神明 / Tomorrow's Gods

> 一款关于梦想、成长、遗憾与希望的「现实 × 梦境」双界生活冒险 RPG。
> 如果今天看不到神明，也许明天就能遇见。

## 🛠 项目技术栈
- **引擎**：Unity 6.3 LTS (6000.3.x) - **锁死不升级**
- **渲染**：URP 2D Renderer (2.5D 表现层替换技术)
- **语言**：C# / .NET Standard 2.1
- **协同**：Git + Git LFS + 多 AI 工具协作 (unity-mcp)

## 🚀 快速开始 (本地开发)

1. 克隆仓库：
   ```bash
   git clone https://github.com/newbiespace/TomorrowsGods.git


## 📂 目录说明

~~~
TomorrowsGods/ (仓库根目录)
├── .github/                     # GitHub 配置
│   ├── ISSUE_TEMPLATE/          # 任务下发模板（可复用 19 号文档格式）
│   └── PULL_REQUEST_TEMPLATE.md # AI 工具提 PR 的强制检查项
├── docs/                        # ⚠️ 核心：所有设计、设定、规范文档（不打包进游戏）
│   ├── 00-19_*.md               # 把你现有的 19 份文档全放在这里
│   ├── Canon/                   # 设定圣经（02, 03, 04, 09）
│   ├── Art/                     # 美术基准与提示词（10, 17, 概念图）
│   └── Tasks/                   # 任务规格书（如 19 号 T-01 任务）
├── concept-art/                  # 概念图原图（AI 生成基准，不直接入包）
├── unity-project/                # ⚠️ Unity 工程根目录（用 Unity Hub 打开这里）
│   ├── Assets/
│   │   ├── _Project/            # 核心工作区（只放我们自己的东西）
│   │   │   ├── Art/             # 美术资产（Characters, Environment, UI, VFX）
│   │   │   ├── Audio/           # 音频资产
│   │   │   ├── Data/            # 数据配置（ScriptableObject）
│   │   │   │   ├── CSV/         # 策划填写的原始表格（npc.csv 等）
│   │   │   │   └── SO/          # 由 CSV 生成的 SO 资产
│   │   │   ├── Prefabs/         # 预制体
│   │   │   ├── Scenes/          # 场景（Surface / Reflectia / Fragments）
│   │   │   ├── Scripts/         # 代码（按程序集拆分，见下文）
│   │   │   └── Settings/        # URP 设置、输入系统设置
│   │   └── Plugins/             # 第三方插件、SDK（如 Steamworks.NET）
│   ├── Packages/                # 锁死的 manifest.json（提交进 Git）
│   └── ProjectSettings/         # 项目设置（提交进 Git）
├── tools/                       # 外部工具脚本（如批量处理图片的 Python 脚本）
├── .gitignore                   # Unity 专用忽略规则（必须极其严格）
├── .gitattributes               # Git LFS 规则（针对 psd, png, wav, fbx）
└── README.md                    # 仓库门面
~~~

💡 目录设计说明与功用：
1. docs/ 放在根目录而非 Unity 内：避免 Unity 导入 .md 文件时产生无用的 .meta，也方便你在不打开 Unity 的情况下，直接让任意 AI 工具（WorkBuddy / Qoder / Cursor 等）通过 Git 读取文档。
2. unity-project/Assets/_Project/Scripts/ 的程序集拆分：严格遵循文档 16 的架构：
- MRS.Core/：底层核心（世界栈、存档、事件总线）。
- MRS.Data/：数据类型（NPC、对话节点）。
- MRS.EditorTools/：仅限编辑器使用的工具（如对话图编辑器、锚点检查器），必须在 asmdef 中勾选 Editor 平台，绝不能打包进游戏。
3. Data/CSV 与 Data/SO 分离：这是个人开发提效的关键。你在 CSV 改文字，一键生成 SO 资产，代码完全不碰，彻底解耦。

💡 核心目录说明
- docs/：项目宪法。包含世界观、玩法系统、支柱验收清单（09）及 AI 提示词库（17）。写代码前必读。
- unity-project/Assets/_Project/：唯一的开发工作区。
   - Scripts/MRS.Core/：核心逻辑（存档、世界层切换）。
   - Scripts/MRS.EditorTools/：仅编辑器运行的工具（防打包）。
   - Data/CSV/：策划表格。修改表格后，通过菜单 MRS/工具/从 CSV 导入 生成 SO。

- concept-art/：AI 生成的美术基准图。严禁直接将原图拖入游戏。