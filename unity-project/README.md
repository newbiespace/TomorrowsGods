# Unity 脚手架 · MRS

《明日神明》Unity 6.3 LTS 项目的起步代码。**不是完整框架，是让你第 3 天就能验证核心假设的那部分。**

---

## 怎么用（三步）

### 1. 复制进你的 Unity 工程

把整个 `Assets/_Project/` 目录复制到你的 Unity 工程根目录下（合并，不要覆盖 `Assets/` 本身）。

```
你的工程/
├── Assets/
│   └── _Project/          ← 复制这个进去
│       ├── Scripts/
│       ├── Art/Shaders/
│       ├── Data/
│       └── Editor/
└── ProjectSettings/
```

Unity 首次导入会编译脚本，`Console` 里应该**零报错**。

### 2. 建一个测试场景，验证同图异层（这就是 Day 3 的任务）

1. 新建 2D 场景 `TestStreet`
2. 建一个空物体，加 `WorldStateDirector` 组件
3. 建几个 Sprite（比如两个方块当建筑），挂 `SkinAnchor`：
   - `anchorId` 填 `test_block1`
   - `surfaceSprite` 填现实贴图
   - `reflectiaSprite` 填映界贴图
4. 按 Play，菜单 **MRS → 世界层 → 进入映界**（快捷键 `Ctrl+Shift+R`）

**如果画面在 0.8 秒内平滑变化，说明这个项目的核心技术假设成立。**

### 3. 试一下内容检查工具

菜单 **MRS → 内容检查 → 锚点检查**（`Ctrl+Shift+V`）

故意删掉某个 `SkinAnchor` 的映界贴图，再跑一次检查，Console 会报出「漏做」。这个工具在内容变多后会非常有用。

---

## 目录说明

| 路径 | 内容 | 程序集 |
|---|---|---|
| `Scripts/MRS.Core/` | 世界层、存档、对话运行时 | `MRS.Core` |
| `Scripts/MRS.Data/` | ScriptableObject 数据类型 | `MRS.Data` |
| `Scripts/MRS.EditorTools/` | 编辑器工具（**不进包体**） | `MRS.EditorTools`（仅 Editor 平台） |
| `Art/Shaders/SkinAnchor.shader` | 表现层替换着色器 | — |
| `Data/CSV/` | 内容表格（用 Excel/WPS 编辑） | — |
| `Data/SO/` | CSV 导入生成的资产（运行时生成） | — |

**为什么分三个程序集**：`MRS.EditorTools` 用 asmdef 限定为 Editor 平台，这样编辑器代码不会被打进正式包体，也不会在构建时抛异常。这是 Unity 项目最容易踩的坑之一。

---

## 核心类速查

| 类 | 作用 | 关键点 |
|---|---|---|
| `WorldStateDirector` | 世界层单一状态源 | 全局唯一。`Blend` 是 0→1 的混合值，过渡中是中间值 |
| `SkinAnchor` | 同图异层的基本单元 | 一套碰撞体，两套贴图，GPU 交叉淡入 |
| `ParallaxLayer` | 视差层 | 视差系数随世界层变化，映界更"挤" |
| `InputLock` | 输入锁定 | 过渡期间锁，避免对话打断演出 |
| `LayerTransitionDirector` | 过渡演出（薄雾 + 时序） | 薄雾用来遮住贴图跳变 |
| `SaveSystem` | 存档 | JSON + Schema 版本 + 迁移器链 |
| `DialogueRunner` | 对话运行时 | 选项条件用 `维度:符号:值` 简写 |
| `NpcRecord` | NPC 数据 | **强制三层梦想 + 遗憾 + 秘密** |
| `AnchorValidator` | 漏做内容检查 | 内容变多后最值钱的一个工具 |
| `BuildScript` | 打包 | 菜单或命令行调用 |

---

## ⚠️ 三个必须知道的坑

### 1. 关闭 Domain Reload 的代价

项目设置里勾了 `Disable Domain Reload`（迭代提速 30%-50%），代价是**静态字段在退出 Play 后不重置**。

所有系统都用 `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]` 做了清理。新增静态状态时**必须照做**，否则会出现"第二次运行游戏状态还是映界"这类幽灵 Bug。

### 2. 存档 schema 变更必须 +1

改 `SaveData` 任何字段后，把 `CURRENT_SCHEMA_VERSION` 加 1，并在 `SaveSystem.RegisterMigrator` 里补迁移动作。

不做的话，老玩家加载时字段会静默丢失。

### 3. SkinAnchor 需要用配套着色器

挂 `SkinAnchor` 的 SpriteRenderer，材质要选 **MRS/SkinAnchor**。用默认 Sprite 材质的话，交叉淡入和呼吸都不生效（不会报错，但没效果）。

---

## 接下来做什么（按优先级）

1. **先用这套代码验证同图异层**（半天）—— 这是全项目风险最集中的一处
2. **导入 NPC 数据试一下**：菜单 `MRS → 工具 → 从 CSV 导入 NPC 数据`，然后改 CSV 看是否重新生成资产
3. **加一个薄雾 CanvasGroup**，接到 `LayerTransitionDirector` 上，切换时就不会有跳变
4. **写 GraphView 对话编辑器**（这个适合交给智能体）

美术规范、完整技术方案见上级目录的 `16-Unity技术栈方案-个人AI开发版.md`。
