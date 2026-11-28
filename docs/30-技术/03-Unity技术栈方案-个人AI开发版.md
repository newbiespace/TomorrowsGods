# 《明日神明》Unity 技术栈方案（个人 + AI 工具开发版）

| 项目字段 | 内容 |
|---|---|
| 文档版本 | **v1.0** |
| 状态 | **执行基准** — 取代 `06` 中的引擎与架构部分 |
| 作者角色 | 技术总监 / 主程（本人） |
| 最后更新 | 2026-10-04 |
| 引擎 | **Unity 6.3 LTS**（6000.3.x） |
| 渲染 | **URP 2D Renderer**（2.5D 表现，非 3D NPR） |
| 前提 | 1 名独立开发者 + 多 AI 工具协作 |
| 关联 | 06-技术实现方案（架构思路）/ 13-技术原型方案 / 14-个人+AI开发方案 / 15-最小可交付作品 |

> **本文档是所有技术决策的最终依据。** 凡 `06` / `11` / `13` / `14` / `15` 中与本文冲突的表述，以本文为准。

---

## 0. 一页纸结论

| 领域 | 结论 | 依据 |
|---|---|---|
| **引擎** | **Unity 6.3 LTS** | 熟悉度是个人开发最贵的资产；6.0 LTS 本月停止支持，必须锁 6.3 |
| **版本** | 6.3 LTS，**全程不升级** | 升级引擎是个人项目最常见的技术性自杀 |
| **授权** | **Unity Personal，¥0** | 年收入 < 20 万美元免费；2024 年运行时费用已永久取消 |
| **表现** | URP **2D Renderer**（2.5D） | 3D NPR 对个人开发是自杀，2.5D 是唯一可行解 |
| **语言** | C# / .NET Standard 2.1 | 强类型 + 即时编译，是AI 工具协作的最大红利 |
| **同图异层** | 排序组 + 贴图切换 + 2D 光照 + 交叉淡入 | 不用顶点变形，成本降 10 倍，观感成立 |
| **对话系统** | 自研 **GraphView** 节点图 | Unity 内置 GraphView 命名空间，AI 工具擅长写 |
| **数据** | **ScriptableObject** + CSV 导入 | 策划/作者不改代码即可配置 |
| **AI 工具接入** | **unity-mcp（MIT）+ 官方 MCP** | AI 工具可直接操作编辑器、跑测试、构建 |
| **平台** | Windows (Steam) + Steam Deck | Switch 取消；云游戏/移动端不承诺 |
| **迭代提速** | **关闭 Domain Reload + Scene Reload** | 单这一项能把迭代周期缩短 30%–50% |

---

## 1. 为什么回到 Unity：三条压倒性的理由

上一版方案曾因"零授权成本"转向 Godot。现在这个理由已经不成立，而且换引擎的代价被严重低估了。

### 1.1 授权成本差异已归零（事实核查）

| 项目 | Unity | Godot |
|---|---|---|
| 授权 | **Personal 版对年收入 < 20 万美元免费** | MIT 免费 |
| 运行时费用（2023 版） | **2024-09-12 永久取消，从未生效** | 无 |
| 本项目预估收入 | 首作，保守估计 < 100 万人民币（约 14 万美元） | — |
| 实际授权成本 | **¥0** | ¥0 |

> **结论：Godot 唯一的成本优势已经归零。** 用"零成本"换掉你全部的 Unity 经验，是一笔亏本买卖。

补充：Unity Pro 为 **$2,310/席位/年**（2026-01-12 涨 5%）。只有年收入超 20 万美元才需要，个人自用完全免费。

### 1.2 熟悉度是个人开发最贵的资产（决策性理由）

| 维度 | 换到 Godot 的代价 | 留在 Unity 的收益 |
|---|---|---|
| 学习曲线 | 1–3 个月才敢碰渲染与场景 | 0 |
| 疑难排查 | 遇到引擎 bug 只能读源码 / 等社区 | 你已有完整排错直觉 |
| 插件生态 | 需重新评估每一个 | 已知哪个能用、哪个是坑 |
| 工具链 | 重建（图集、构建、CI、调试器） | 现成 |
| **净成本** | **等效损失 2–3 个月开发时间** | — |

按个人开发 18–22 个月的工期算，**2–3 个月 = 总工期的 15%**。用 15% 的工期换引擎特性上的边际差异（2D 手绘场景下的差异极小），不划算。

### 1.3 强类型 + 编译期反馈：AI 工具协作的关键红利（最重要）

这一点上一轮被我低估了，现在它是**最硬的技术理由**：

| 特性 | Unity (C#) | Godot (GDScript) |
|---|---|---|
| 错误暴露时机 | **写完代码 2 秒内编译报错**，Console 精确到行号 | 多数错误运行时才暴露 |
| AI 工具能否自检 | **能**——AI 工具读 Console 就能看到自己写错了 | 难，需手动复现 |
| 类型信息 | 完整（IDE / AI 都能读 `.csproj` 与 asmdef） | 弱 |
| 迭代反馈 | 改一个数字 → 立刻 Play | 同样快，但错误更隐蔽 |

**在"AI 工具大量写代码"的模式下，编译期可验证性直接决定了AI 工具的可用性。** 一个能立刻看到自己错误的AI 工具，和一个需要你手动复现才能发现错误的AI 工具，效率差距是 2–3 倍。

这一条把 Unity 从"熟悉度偏好"提升为"架构必然选择"。

### 1.4 一个反转性优势：Unity 已有成熟的AI 工具接入

这是本轮新查到的、上一轮完全没考虑的事实：

| 方案 | 状态 | 能力 | 费用 |
|---|---|---|---|
| **unity-mcp**（CoplayDev，社区） | **v10.x，2026-06 发布，MIT** | **47 个工具入口**：场景层级、GameObject 增删改、C# 脚本读写、资产管理、跑测试、性能分析、构建 | **免费** |
| **Unity 官方 MCP Server** | Beta | 场景管理、脚本编辑、Console 读取、构建配置 | 需 Unity AI 试用/订阅 |
| Godot 对等方案 | 无成熟对等物 | — | — |

**对"个人 + AI 工具开发"这个前提，unity-mcp 是决定性的。** 它让AI 工具能真正"看见"Unity 工程状态，而不只是读几个文本文件——因为 Unity 项目的大量状态活在编辑器里（场景层级、Prefab、序列化资产），AI 工具如果只改文本文件，会漏掉一大半工作。

> **最终决策：Unity 6.3 LTS + URP 2D Renderer + C# + unity-mcp。**
> 上一版的 Godot 决策作废，理由是它在成本、协作两个关键维度上都不再最优。

---

## 2. 版本锁定与环境配置

### 2.1 版本（这条是硬纪律）

| 项 | 选择 | 说明 |
|---|---|---|
| 编辑器 | **Unity 6.3 LTS（6000.3.x）** | 支持至 2027-12 |
| ❌ 不用 | Unity 6.0 LTS | **支持 2026-10 结束 = 本月到期** |
| ❌ 不追 | 6.4 / 6.5 等 Update 版 | 新功能不值升级风险 |
| ❌ 不等 | Unity 7 | 无日期，且 CoreCLR 迁移未完成 |
| 包版本 | Package Manager 全部锁 `major.minor` | 在 `Packages/manifest.json` 提交锁死文件 |

**纪律：从项目第一天到发布，引擎版本一动不动。** 6.3 LTS 支持到 2027 年 12 月，覆盖整个项目周期。

> 参考：Unity 6.6 起「Fast Enter Play Mode」会成为默认，6.7 才有 SCGI 实时光照。**本项目不要为了这些等**，2027 年前不会需要。

### 2.2 项目设置（新建项目时一次配对，之后不再动）

| 设置项 | 值 | 原因 |
|---|---|---|
| Template | **2D (URP)** | 直接得到 URP + 2D Renderer 配置 |
| Asset Serialization | **Force Text** | 场景/Prefab 变文本，Git 才能 diff 与合并 |
| Version Control Mode | **Visible Meta Files** | `.meta` 必须入库 |
| Enter Play Mode Settings | **☑ Disable Domain Reload ☑ Disable Scene Reload** | **迭代提速最大单项** |
| Scripting Backend | **Mono**（PC）/ IL2CPP（若最终需要） | Mono 编译快，PC 平台足够 |
| API Compatibility | **.NET Standard 2.1** | 兼容性最好 |
| Color Space | **Linear** | 光照正确 |
| Physics 2D | Layer Collision Matrix 明确配置 | 避免心结体误碰玩家 |
| Target Frame Rate | **60**（PC）/ 60（Deck） | |

**⚠️ 关闭 Domain Reload 的副作用（必须知道）**：静态字段不会在 Play 时重置，事件订阅会累积。解决办法是给每个系统写 `ResetStatics()`，或在场景加载时显式清理。**在项目开始时就建立这个规范**，否则后期排查幽灵 bug 会消耗大量时间。

### 2.3 目录结构（为AI 工具协作设计）

```
Assets/
├── _Project/                  # 所有自己的代码与配置（唯一需要版本控制的）
│   ├── Scripts/
│   │   ├── MRS.Core/          # 核心：存档、事件、状态机
│   │   ├── MRS.World/         # 现实/映界/碎片 三层世界栈
│   │   ├── MRS.Dialogue/      # 对话运行时
│   │   ├── MRS.Battle/        # 共鸣对决
│   │   ├── MRS.Characters/    # NPC 与心结
│   │   ├── MRS.UI/            # UI
│   │   └── MRS.EditorTools/   # 编辑器工具（不进包体）
│   ├── Data/                  # ScriptableObject 资产
│   ├── Art/                   # 美术资产
│   ├── Audio/
│   └── Scenes/
├── Plugins/
├── Packages/manifest.json     # 锁版本
└── ProjectSettings/
```

**关键设计：`MRS.EditorTools` 必须用 Editor asmdef 隔离。** 否则AI 工具生成的编辑器代码会被打进正式包体，或者在构建时抛异常。

---

## 3. 同图异层在 Unity 的实现（核心技术风险）

这是全项目风险最集中的一处。方案：**不做顶点变形，做"表现层替换"**。

### 3.1 架构选型

| 方案 | 做法 | 成本 | 观感 | 结论 |
|---|---|---|---|---|
| **A. 表现层替换（推荐）** | 同场景同碰撞，切换 Sprite 集 + 2D 光照 + 色调 + 局部 UV 呼吸 | 低 | 成立 | ✅ **采用** |
| B. 真实顶点变形 | 自定义 Shader 做 mesh 变形 | 高 | 好 | ❌ 超预算 |
| C. 双场景双份美术 | 现实/映界各一套场景 | 中 | 好 | ❌ 状态同步易崩 |

**为什么放弃顶点变形**：2.5D 下变形需要对 mesh 细分或骨骼蒙皮，视觉收益（呼吸感）远小于成本（骨骼资产、动画状态、LOD、性能、调试）。而"贴图变了 + 光变了 + 呼吸了一下"已经足够让玩家明确感到"这里变了"。

### 3.2 场景结构

```
Scene: OldStreet
└── Root [WorldStateDirector]        ← 单一状态源，驱动全局切换
    └── SortingGroup "World"          ← 统一管理渲染顺序
        ├── BG_Sky                    ← 排序 -100
        ├── Layer_Far                 ← 排序 -50，视差 0.2
        ├── Layer_Mid                 ← 视差 0.5
        ├── Layer_Ground              ← 视差 0.8
        ├── Layer_Near                ← 视差 1.2
        ├── Anchors/                  ← 所有可变形/可替换物件
        │   ├── Shop_A [SkinAnchor]
        │   ├── Tree_C [SkinAnchor]
        │   └── Lamp_01 [SkinAnchor]
        ├── Actor                     ← 玩家与 NPC
        └── FG_Overlay                ← 前景，视差 1.6
```

**视差层用正交摄像机的位移驱动**，系数插值在现实（正常）↔ 映界（压缩 30%）之间过渡。

### 3.3 核心数据结构

```csharp
// 示意代码，非最终实现
// 一个"地点锚点"：现实与映界的同一处
public class SkinAnchor : MonoBehaviour {
    [Header("身份")]
    public string anchorId;              // "oldstreet_shopA"，全局唯一
    public AnchorKind kind;               // 建筑/植物/道具/光源

    [Header("两套表现（由 WorldStateDirector 切换）")]
    public Sprite surfaceSprite;          // 现实
    public Sprite reflectiaSprite;        // 映界
    public Material surfaceMat;
    public Material reflectiaMat;

    [Header("可选项")]
    public GameObject surfaceExtra;       // 现实专属附加物（如晾衣杆）
    public GameObject reflectiaExtra;     // 映界专属附加物（如发光文字）

    [Header("呼吸动画（廉价形变）")]
    public bool breatheEnabled = true;
    public float breatheAmplitude = 0.012f;  // UV 正弦波纹幅度，极小
    public float breatheSpeed = 0.35f;      // Hz，"呼吸"不是"抖动"
}

public enum WorldLayer { Surface, Reflectia }

public class WorldStateDirector : MonoBehaviour {
    public static WorldLayer Current { get; private set; }
    public static event Action<WorldLayer> OnLayerChanged;

    float blend = 0f;   // 0 = 现实，1 = 映界
    public float Blend => blend;

    [RuntimeInitializeOnLoadMethod]
    static void Init() {
        // 启动时清干净，防止关闭 Domain Reload 后的静态残留
        Current = WorldLayer.Surface;
        blend = 0f;
    }

    public void SetLayer(WorldLayer target, float duration = 0.8f) {
        // 单一状态源 + 一次性 Apply，禁止异步分批写入
        Current = target;
        OnLayerChanged?.Invoke(target);
    }
}
```

### 3.4 切换时序（0.8 秒）

| 时间 | 动作 |
|---|---|
| t=0.00 | 输入锁定 + 自动存档 |
| t=0.00 | 淡入一层薄雾（Sprite 白 0.15 alpha），遮住贴图跳变 |
| t=0.05–0.45 | 交叉淡入：所有 `SkinAnchor` 的 surface/reflectia Sprite alpha 互换 |
| t=0.10–0.60 | 光照插值：Directional Light 色温/强度 → Point Light 琥珀色 |
| t=0.20–0.70 | 色调过渡：URP 后处理 Color Adjustments（饱和度↓、色相偏青紫） |
| t=0.20–0.80 | 视差系数插值 + 微光粒子淡入 |
| t=0.45–0.80 | 呼吸 UV 动画淡入（amplitude 0 → 目标值） |
| t=0.80 | 薄雾淡出，解锁输入 |

> **所有过渡必须在 0.8 秒内完成，且不掉帧。** 超过 1.5 秒玩家会不耐烦，瞬切会显得廉价。

### 3.5 水彩后处理（URP 2D Renderer）

只需要 **3 个 Pass**，不要做更多：

| Pass | 作用 | 实现 |
|---|---|---|
| Paper Grain | 纸纹叠加，锁定"手绘感" | 全屏 Overlay Blend，`_PaperTex` + 低强度 |
| Color Bleed | 水彩晕染 | 轻 Bloom + 色相偏移，强度极低 |
| Vignette + Warm | 暗角与暖调 | URP 内置 Volume 组件即可 |

**风格一致性靠这三层，不靠 Prompt。** 每一层都要能单独调强度，方便按场景微调。

---

## 4. 碎片世界与"缩小穿越"

### 4.1 不做真实缩放

真实缩放会带来：物理缩放异常、动画比例失真、碰撞失效、LOD 突变。收益远小于成本。

**采用镜头穿越 + 场景交接**（正交相机下通过 `orthographicSize` 做推近感）：

```
t=0.00  锁定输入 + 自动存档，镜头对准入口（储蓄罐投影边缘）
t=0.00–0.40  orthographicSize 由 8.0 收缩至 4.0（推近感）
t=0.20–0.60  画面轻微过曝 + 纸纹增强，模拟"钻进去"的摩擦感
t=0.50–0.80  淡出 → 加载碎片场景
t=0.80–1.40  淡入碎片世界，orthographicSize 继续收缩至 3.2
t=1.40–2.00  orthographicSize 回弹至 6.0，交还控制权
```

**三条关键技巧**：
1. 淡出淡入期间**保持整体色调整体**，让两段画面看起来是同一段连续镜头。
2. 碎片世界第一帧的构图与退出时特写的构图**对齐**（视觉缝合）。
3. 全程锁定输入，按键只能"跳过"，不能改变流程。

反向（离开碎片世界）压到 1.2 秒，最后 0.3 秒加一次景深虚化，营造"被拉远"的感觉。

### 4.2 碎片世界的 4 区模板（复用而非逐个手做）

12 个碎片世界不可能个个精做。定义 4 种空间模板，美术与逻辑按模板填空：

| 模板 | 空间感 | 典型碎片 | 复用要点 |
|---|---|---|---|
| **T1 盒中城** | 弧形壁面 + 上方开口 | 储蓄罐、纸盒 | 壁面用一张环绕贴图 |
| **T2 水中世界** | 折射 + 悬浮物 | 水滴、鱼缸 | 折射后处理 + 漂浮粒子 |
| **T3 掌心尺度** | 超大指纹/叶脉 | 树叶、核桃 | 复用一套"巨大纹理 + 微小角色" |
| **T4 无重力室内** | 任意朝向 | 旧书页、镜框 | 摄像机可旋转 |

> **这是本项目最重要的成本杠杆。** 4 套模板 + 换贴图 + 换光照 ≈ 12 个碎片世界的工作量从 12 倍降到约 4.5 倍。

---

## 5. 数据驱动：ScriptableObject + CSV

### 5.1 核心原则

> **内容配置必须做到"不改代码即可调整"。** 一个人开发时，改一个数字去重新编译 C# 是纯浪费。

### 5.2 数据表结构

| SO 类型 | 关键字段 | 用途 |
|---|---|---|
| `NpcDefinition` | id / 姓名 / 年龄态列表 / 日程 / 心结 / 梦想三层 / 对话入口 | NPC 全部数据 |
| `ChapterDefinition` | id / 标题 / 触发条件 / 场景 / 目标 / 结算 | 章节 |
| `DialogueGraph` | 节点列表（见第 6 节） | 对话 |
| `CodexEntry` | id / 分类 / 标题 / 正文 / 解锁条件 | 梦想图鉴 / 科普手账 |
| `BattleConfig` | 心结类型 / 阶段 / 弱点 / 台词池 | 共鸣对决 |
| `FragmentDefinition` | id / 模板类型 / 尺寸 / 光照 / 目标 | 碎片世界 |
| `LayerSkin` | 锚点 id / 现实 sprite / 映界 sprite / 呼吸参数 | 同图异层表 |

### 5.3 CSV → SO 一键导入（AI 工具写）

**这是AI 工具最擅长的工作之一。** 设计一张 CSV，用 Excel/WPS 编辑内容，工具一键生成 SO：

```
Assets/_Project/Data/CSV/npc.csv
Assets/_Project/Data/SO/Npc/NpcRecord_<npcId>.asset
```

NPC 正式资产统一放在独立 `Assets/_Project/Data/SO/Npc/` 子目录，文件名使用完整 `npcId` 后缀（如 `NpcRecord_npc_xiaoman.asset`，不得省略 `npc_` 前缀）；`CsvImporter` 菜单默认导入路径按此执行，覆盖既有资产需另行授权。

工具要点：字段类型映射、空值容错、变更后增量刷新、导入日志（明确报出"第 42 行字段缺失"）。

> **为什么这条链路值这么多**：你改一行 NPC 设定，从"打开 Unity 改 Inspector 序列化字段"变成"改 Excel 保存"。一天下来省下的时间在个人项目里是两三周。

---

## 6. 对话系统：自研 GraphView 节点图

### 6.1 为什么自研

| 方案 | 成本 | 适配度 |
|---|---|---|
| **自研 GraphView（推荐）** | 3–5 天做核心，之后边际成本近零 | 完全契合机制（三分支 / 条件 / 变量 / 日记生成） |
| Dialogue System for Unity | 付费 + 要学它的约定 | 通用，对"非暴力对话"约束不足 |
| Ink | 免费 | 纯文本向，演出控制弱 |

**Unity 内置 `UnityEditor.Experimental.GraphView`**，不需要任何第三方包，AI 也非常擅长写这类代码。

### 6.2 节点类型（最小集 · v2 修正版 2026-10-04）

> ⚠️ **本表已按 `60-执行/04-任务规格-T01-GraphView对话编辑器.md` 第 0 节裁决修正。**
> 原表列的 7 种独立节点类**未采用**，理由见下方「为什么用内嵌选项」。运行时数据层已按此表实现（见 `DialogueRunner.cs`），**实现与文档现已一致**。

| 节点能力 | 实际实现方式 | 所在 |
|---|---|---|
| 台词 | `DialogueNode`（`speaker` + `text` + `portraitId`） | 数据层已存在 |
| 分支 | `DialogueNode.choices[]`（内嵌，含 `nextNodeId`） | 数据层已存在 |
| 条件 | `DialogueChoice.condition` 字符串表达式（`courage:ge:20`） | 数据层已存在 |
| 变量赋值 | `DialogueChoice.diaryNote`（写入日记） | 简化实现 |
| 收集 | `Collect`（`nodeId` 前缀 `collect_`） | **本期不做**，留到第 2 章前 |
| 结束 | 节点无输出连线 = 结束 | 隐式 |
| 跳转 | 跨文件 `Jump` 节点 | **本期不做**，第 2 章补 |

**为什么用「内嵌选项」而不是 7 个独立节点类**

| 维度 | 说明 |
|---|---|
| 已投入成本 | 第 1 章剧本已在用 `DialogueChoice.condition` 写三分支，改成独立节点类会让现有数据全部失效 |
| 实际使用率 | 5 章规模下 `SetVar` / `Collect` / `Jump` 频率极低（集中在章节结尾），独立成类要付 7 套视图 + 7 套序列化 + 7 处运行时分支的维护成本 |
| 补起来很便宜 | 等第 2 章确认需要跨文件跳转时，再加一个 `Jump` 节点类——**那时补的成本远低于现在预留 6 个空类** |

**条件表达式语法**（编辑器只需做格式提示，不做语义校验）

```
维度:符号:值
维度 ∈ { courage, tenderness, knowledge, protection, childlike }
符号 ∈ { lt, le, gt, ge, eq, ne }
例：courage:ge:20     （勇气 ≥ 20 时该选项出现）
    tenderness:lt:5       （温柔 < 5 时该选项出现）
为空                  （始终可选）
```

### 6.3 日记生成机制（支柱 Ⅲ 的机械表达）

对话系统在 `End` 节点把当日选择写入日记流：日期 + 一句话 + 当时的心境。通关后按日序合成"你的一生"。**这条不需要额外系统，只需要 `End` 节点多写一个字段。**

---

## 7. AI 工具集成：unity-mcp（本次最大增量）

### 7.1 配置步骤

```
1. Unity → Package Manager → Add package from git URL
   https://github.com/CoplayDev/unity-mcp.git?path=/MCPForUnity#v10.0.0
   （用 tag 锁版本，不要用 #main）

2. Window → MCP for Unity → Configure All Detected Clients
   自动写入你的 MCP 客户端配置

3. 验证：让AI 工具执行
   "读取 Unity Console 的消息，汇总所有警告和错误"

4. 官方 MCP（可选）：Edit → Project Settings → AI → Unity MCP
   需 Unity 6 (6000.0)+ AI Assistant 包 + Unity Cloud 连接
```

> **先做第 3 步。** 如果AI 工具读不到 Console，说明桥没通，后面所有协作都不可靠。

### 7.2 能交出去与不能交出去的

| 工作 | 交给AI 工具 | 理由 |
|---|---|---|
| CSV→SO 导入工具 | ✅ | 规则明确、可测试 |
| 图集/批量导入/重命名工具 | ✅ | 重复劳动 |
| GraphView 对话编辑器 | ✅ | 结构性代码，AI 强项 |
| Editor 校验工具（漏做内容检查） | ✅ | 规则可枚举 |
| PlayMode/EditMode 自动化测试 | ✅ | 可验证 |
| 样板 MonoBehaviour（存档、状态机） | ✅ | 有明确输入输出 |
| 批量重命名场景/预制体 | ✅ | 交给AI 工具后走 PR 流程 |
| **主题判断、情感节拍** | ❌ | 决定游戏是不是同一个游戏 |
| **台词最终润色** | ❌ | AI 会把"有留白的口语"改成"通顺的书面语"，那会杀死对白 |
| **美术统一上色、手感调优** | ❌ | 风格漂移是 AI 美术的头号杀手 |
| **范围决策、动机维持** | ❌ | 一个人开发时的真正瓶颈 |

### 7.3 协作三件套（沿用并强化）

**① 任务切片规格（6 项模板）**：背景 / 输入 / 输出 / 约束 / 验收标准 / **不做什么**。

**② 每任务后强制自检**：
> "本次改动可能违反以下设计支柱，请逐条说明是否触碰：①每一个平凡生命都值得拥有故事 ②现实与梦境互相映照 ③一花一叶皆可成冒险 ④成长来自理解而非数值 ⑤始终保留一束希望"

**③ Git 纪律**：
- 每个AI 工具任务 = 一个分支 = 一次 PR
- 任务前 `git tag backup/YYYY-MM-DD`（Unity 项目崩了能回退）
- AI 工具**只在分支上工作**，不进主干

### 7.4 硬性安全规则

> **⚠️ unity-mcp 让AI 工具可以直接改你的场景、预制体、资产——包括删掉你三周的工作。**

| 规则 | 说明 |
|---|---|
| AI 工具禁止删除资产 | 需要删除时由你手动执行 |
| 每次任务前打 tag | 崩溃可回退 |
| 新场景先建副本再让AI 工具动 | 不在正式场景上试 |
| 所有改动走分支 | 便于 review 与回滚 |
| AI 工具产出的 C# 必过编译 | 零容忍 |

---

## 8. 性能预算

| 指标 | PC（中配） | Steam Deck | 说明 |
|---|---|---|---|
| 帧率 | 60 / 120 | **60 稳定** | |
| Draw Call | < 300 | < 250 | 靠 Sprite Atlas 合批 |
| 内存 | < 2 GB | < 1.2 GB | |
| 包体 | < 1.5 GB | 同 | |
| 首场景加载 | < 8 s | < 12 s | |
| 层间切换 | < 0.8 s 不掉帧 | < 1.0 s | **硬指标** |

**2.5D 项目的性能瓶颈不是三角形数量，是 Draw Call 和 Overdraw。** 优化重点：Sprite Atlas 合批、减少半透明全屏层、UI 尽量单张图集。

---

## 9. 构建与发行

| 环节 | 方案 |
|---|---|
| 本地构建 | 编辑器内 `Build Settings` + 自写 `BuildScript.Build()` |
| 命令行构建 | `Unity -batchmode -quit -executeMethod BuildScript.Build` |
| CI | **不建议**（个人项目接 GitHub Actions 跑 Unity 需处理授权激活，收益低于成本） |
| 版本控制 | **Git + Git LFS**（`*.psd` `*.png` `*.wav` `*.fbx` 走 LFS） |
| 忽略文件 | 必须忽略 `Library/ Temp/ obj/ Logs/ Build/ *.csproj *.sln` |
| Steam 集成 | SteamPipe 上传；Steamworks.NET |
| 成就/云存档 | Steamworks（Deck 免费） |

**`Packages/manifest.json` 必须提交 Git**，它是"版本锁定"这条纪律的物理保障。

---

## 10. 风险与对策

| 风险 | 等级 | 触发信号 | 对策 |
|---|---|---|---|
| **引擎升级冲动** | **高** | 看到"Unity 6.5 新特性"就想升 | 锁 6.3 LTS 到发布；任何升级必须先在分支跑通全流程 |
| 关闭 Domain Reload 引发幽灵 bug | 高 | Play 后状态残留、事件重复触发 | 早期就建 `ResetStatics()` 规范 |
| AI 工具误改资产/删场景 | **高** | MCP 报错、场景异常 | Git 分支 + tag + 禁止删除 + 副本试错 |
| 2.5D 观感不足 | 中 | 内测反馈"不像游戏像 PPT" | 优先加**前景遮挡与光影**（比加细节便宜） |
| 碎片世界重复感 | 中 | 12 个世界体验雷同 | 严格 4 模板约束 + 每世界一个独特"规则" |
| Steam Deck 帧率不稳 | 中 | 60 帧跌破 | 关后处理与粒子；降 Sprite 分辨率 |
| 2D 光照在低端设备开销 | 中 | Draw Call 飙升 | 减少 Light2D 数量，优先烘焙 |
| 范围蔓延 | **高** | 开始加第 6 章、第 3 个系统 | 认 `60-执行/02-最小可交付作品-第1章`文档的 5 个判定点，到点就砍 |
| Unity 生态政策变动 | 低 | —— | Personal 已免费且运行时费用已取消，风险极低 |

---

## 11. 第一周：7 天脚手架（Unity 版）

**目标：第 3 天就验证同图异层原型。** 这比再多看十份文档都值。

| 天 | 任务 | 完成标志 |
|---|---|---|
| **Day 1** | Unity Hub 装 **6.3 LTS** → 建 2D (URP) 项目 → 配好 2.2 节全部项目设置 → 角色能走动 | 角色能走动，Console 无报错 |
| **Day 2** | 6 层视差（随便找图） + 排序组 + 正交相机视差系数驱动 | 移动时层次感明显 |
| **Day 3** | **写 `SkinAnchor` + `WorldStateDirector`，一个按钮触发图层替换 + 交叉淡入 + 2D 光照切换** | **同图异层原型（约 1 小时可验证）** |
| Day 4 | 装 unity-mcp，配置客户端，验证AI 工具能读 Console | AI 工具成功汇总警告 |
| Day 5 | `SkinDefinition` ScriptableObject + CSV 导入工具（让AI 工具写） | 改 CSV 能生成 SO |
| Day 6 | `BuildScript`（命令行出包）+ Git 仓库初始化 + `.gitignore` + 首次 tag | 能出可运行的 exe |
| Day 7 | **休息 + 记录一周** | 写下"下周要做什么" |

**Day 3 那 1 小时，就决定了这个项目能不能立住。** 优先做它，不要按顺序来。

---

## 12. 与既有文档的关系

| 文档 | 处理方式 |
|---|---|
| `06-技术实现方案` | 引擎与架构部分**以本文为准**；系统设计思路（数据流、存档结构、因果系统）继续有效 |
| `13-技术原型方案` | 顶点变形方案**作废**，改用第 3 节；4 周计划调整为 2 周（技术栈更成熟，风险已降） |
| `14-个人+AI开发方案` | 第 3 章 Godot 选型**作废**，以本文为准；其余（范围砍除、协作纪律、管线五步）继续有效 |
| `15-最小可交付作品` | 引擎改为 Unity 6.3；第一周计划以本文第 11 节为准 |
| `05` `10` 美术文档 | 方向有效；管线描述改为 Unity 2D 资产流程 |

---

## 13. 三条不可动摇的技术纪律

1. **版本锁死，永不升级引擎。** 6.3 LTS 撑到 2027-12，够用。
2. **同图异层不做顶点变形。** 表现层替换已经足够，成本差 10 倍。
3. **AI 工具只在分支上工作，且必须过编译。** 它的价值建立在可靠之上。

> 技术栈只是形式。这三条纪律才是让一个人能做完 5 章的东西。
