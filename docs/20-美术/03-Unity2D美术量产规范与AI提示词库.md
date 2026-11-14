<!-- CRLF 声明：本文件统一使用 Windows 标准 CRLF（\r\n）换行符。 -->

> ## 【绝对红线 · 无字底图】
>
> 任何包含可读文字的美术贴图（招牌、路牌、海报、书名、符纸、菜单）**一律必须是「无字底图」**：文字本身不进入贴图，运行时由 UI Localization（`TextMeshPro` / `LocalizedString`）按锚点叠加。
>
> - 贴图内嵌文字 = 每加一个 Locale 重画一张图，量产崩溃，且违反「美术字剥离」纪律与多语言全链路底线（见 `90-技术规范/03-扩展性架构审计与Mod底线.md` §2）。
> - Mod 作者无法修改图内文字，扩展性归零。
> - 美术产出两张资产：① 无字底图（Addressables 按 address 引用）；② 文字锚点表（锚点 id + 默认字号 + 安全区）。
>
> **此红线不可协商。** 任何含内嵌文字的美术资产，在验收前必须改为无字底图 + 运行时文字叠加。

# 《明日神明》Unity 2D 美术量产规范与 AI 提示词库

| 项目字段 | 内容 |
|---|---|
| 文档版本 | **v1.0** |
| 状态 | 执行规范 |
| 最后更新 | 2026-10-04 |
| 适用引擎 | Unity 6.3 LTS + URP 2D Renderer |
| 关联 | 10-美术概念与风格基准 / 16-Unity技术栈方案 |

> **本文档的定位**：概念图只定方向，**正式资产必须手绘重绘**。
> 本文解决的是「手绘完之后怎么进 Unity、怎么保证 150 张图看起来像同一个游戏」。

---

## 1. 三层视觉分区（进 Unity 前先分清）

| 层 | 内容 | 贴图规格 | 数量级 |
|---|---|---|---|
| **背景层（B）** | 天空、远景、中景、山/水 | 2048×1024，压缩 RGB565 | 12 场景 × 3–4 张 |
| **视差层（P）** | 可移动的中近景物件 | 2048×1024，RGBA | 12 场景 × 4–6 张 |
| **物件层（O）** | 建筑、道具、角色、敌人（挂 `SkinAnchor`） | 512–1024，RGBA | 约 120 个 |

**为什么必须分开**：背景与视差层不参与同图异层切换，物件层必须挂 `SkinAnchor` 且**每个都有两套贴图**。混在一起会导致切换时整张图闪变。

---

## 2. 锁定色板

### 2.1 现实层（白日）

| 用途 | 色值 | 说明 |
|---|---|---|
| 天光 | `#CFE3EA` | 湿润的南方天空，不是纯蓝 |
| 远景墙 | `#B8C4BE` | 灰绿，退到背景里 |
| 中景主体 | `#D9CDB8` | 暖米黄，视觉落点 |
| 近景暗部 | `#8A7F6E` | 暖灰褐，**禁止纯黑** |
| 植被 | `#7E9A6E` | 苔绿，不鲜艳 |
| 招牌/点缀 | `#C0704A` | 褪色橘红，唯一的高饱和色 |
| 路面 | `#B4AFA6` | 湿石板灰 |

### 2.2 映界层（夜）

| 用途 | 色值 | 说明 |
|---|---|---|
| 底色 | `#1B2438` | 深靛，**不是黑** |
| 环境光 | `#2E4055` | 冷青灰 |
| 辉光 | `#E8A85C` | 暖琥珀，**唯一光源色** |
| 文字/符号 | `#F2D9A0` | 飘浮的亮字 |
| 透明星点 | `#C9DDE8` | 路面下的星 |

### 2.3 碎片世界（容器内）

| 用途 | 色值 |
|---|---|
| 纸面 | `#DCCFB8` |
| 纸暗部 | `#B9A88C` |
| 金属/容器 | `#8C8579` |
| 微光 | `#F0C070` |

> **一条硬规则**：任何时候都不允许出现纯黑 `#000000` 和纯白 `#FFFFFF`。
> 这是水彩感的底线。哪怕最深的暗部也用 `#1B1B20` 这种带色的黑。

---

## 3. 风格锁定的技术手段

| 手段 | 做法 | 为什么有效 |
|---|---|---|
| **参考图锁定** | 固定用 01/04 两张图作为 image-to-image 的参考 | 每次生成的笔触起点一致 |
| **三段式提示词** | 所有提示词以同一段"风格前缀"开头（见第 6 节） | 语义锚定 |
| **统一上色（人工）** | AI 出草稿 → 你统一铺暗部色与高光色 | 一次性锁死色板 |
| **后处理统一** | 全场景共用 `PaperGrain` + `Vignette` 强度 | 后期是最强的风格统一层 |
| **法线贴图不做** | 纯 2D，不烘焙法线 | 省一大步工序，且水彩不需要 |

### 3.1 统一上色 SOP（约 1–2 小时/场景）

1. AI 草稿 → 分层重绘（`结构清理`）
2. **铺暗部**：所有阴影统一用 `#8A7F6E`（现实）/ `#1B2438`（映界），不允许自定义
3. **铺亮部**：统一提亮到 `#E8DCC8` 附近
4. **点缀色**：只有一处允许用 `#C0704A`，用于引导视线
5. **描边**：不用描边，靠色块区分（唯一例外是角色，用 `#5A4F44` 细描边）

> 第 2 步是风格锁定的关键。**只要你把暗部色锁死，10 个场景就会像 10 个游戏出自同一个人。**

---

## 4. Unity 2D 导入规范

### 4.1 贴图设置（每个资产都要对）

| 项 | 值 |
|---|---|
| `Sprite Mode` | 2D and UI |
| `Pixels Per Unit` | **100**（全项目统一，不要改） |
| `Filter Mode` | **Bilinear**（2.5D 场景用；有像素风的图才用 Point） |
| `Compression` | **Normal**（DXT5 / ASTC 6x6） |
| `Wrap Mode` | Clamp（背景层若需平铺才改 Repeat） |
| `Mip Maps` | 开启（缩放场景会抖） |

### 4.2 图层与排序

```
Sorting Layer 顺序（必须在 Project Settings 里配好，不要用 Order in Layer 硬调）：
  10_BG_Sky
  20_BG_Far
  30_BG_Mid
  40_World      ← SkinAnchor 物件层
  50_Actor      ← 角色
  60_FX
  70_FG_Near
  80_UI_Overlay ← 薄雾
  90_UI
```

每个视差层的根物体挂 `ParallaxLayer`，并放进对应的 Sorting Layer。

### 4.3 命名规则

| 类型 | 格式 | 例 |
|---|---|---|
| 现实贴图 | `env_{area}_{obj}_S` | `env_oldstreet_shopA_S` |
| 映界贴图 | `env_{area}_{obj}_R` | `env_oldstreet_shopA_R` |
| 角色 | `chr_{name}_{pose}` | `chr_xiaoman_idle` |
| 心结体 | `knot_{type}_{state}` | `knot_obsession_calm` |
| 图标 | `ui_{category}_{name}` | `ui_codex_courage` |

**核心约定**：`_S` 后缀 = Surface（现实），`_R` 后缀 = Reflectia（映界）。
配套的 `SkinAnchor.anchorId` 用 **`{area}_{obj}`**（如 `oldstreet_shopA`），**不带 `env_` 前缀、不带 `_S/_R` 后缀**。

> ⚠️ **2026-10-28 修正**：本节原写作 `env_{area}_{obj}`，与代码 `SkinAnchor.cs` tooltip 实测（`{area}_{obj}`）冲突。按「代码是运行时终极权威」（`90-技术规范/01` §0），**以 `{area}_{obj}` 为准**，本条已更正。

### 4.4 Sprite Atlas 规则

| 规则 | 原因 |
|---|---|
| **每场景一个 Atlas** | 跨场景引用会导致加载时序问题 |
| 背景/视差层与物件层**分开打包** | 切换世界层时只重载物件层 |
| Padding 4px，Enable Rotation ✅ | 减少 Draw Call |
| 物件层 Atlas 上限 **2048** | Steam Deck 显存考虑 |

> **UI 不走本节规则**：UI 图集（Padding 8 / Rotation 关 / 全局一张）与九宫格切图阈值，见 **`20-美术/04-UI美术切图与九宫格规范.md`**。

> **换皮接入实测经验（2026-11-14 立面接入后固化）**：scale 换算公式、SpriteRenderer 遮罩同步、Atlas 级 MipMaps 手动开启三条，见 **`07` §9.9**；后续每个 SkinAnchor 换皮接入前先过一遍。

---

## 5. 60% 资产复用策略（本项目最重要的成本杠杆）

> 概念图 01 与 02 的构图完全一致 —— 这就是复用的形式。

| 层 | 复用方式 | 额外美术成本 |
|---|---|---|
| 天空 | **共用一张**，只换色调与粒子 | 0 |
| 远景 | 共用，只做色相偏移 | 0 |
| 中景 | 共用轮廓，改贴图 | 30% |
| 近景/前景 | **现实/映界各一张** | 100% |
| 物件（建筑/道具） | 每件两套贴图 | 100% |
| 角色 | 一套贴图，靠光照+色调区分 | 0 |
| 心结体 | 4 种基础型 + 换色 | 0 |

**结论：整体约 60% 资产零额外成本。** 这就是为什么不做 3D。

**角色是 0 成本的关键**——第 06 张心象图已经证明：同一张角色贴图，靠 2D 光照 + 色调 + 边缘溶解就能变成心象形态。

---

## 6. AI 提示词库

> **用法**：先复制「风格前缀」，再拼接「内容描述」。
> 生成后**必须**人工统一上色（3.1 节），AI 直出图不入库。

### 6.1 风格前缀（三选一，对应三层）

**A. 现实层**
```
Hand-painted 2D game concept art, watercolor and gouache texture with visible
paper grain and soft wet edges. Warm diffused daylight, humid hazy air, long
soft shadows. Muted palette of cream, moss green, faded terracotta, warm grey
and soft blue. Painterly children's-book illustration, generous soft edges, no
harsh black outlines, no pure black. Cozy slice-of-life atmosphere. No text,
no watermark.
```

**B. 映界层**
```
Hand-painted 2D game concept art, watercolor and gouache texture with visible
paper grain. No sunlight — all light comes from scattered floating orbs of
soft amber glow. Cool teal and indigo palette with warm amber accents, dreamy,
wistful, mysterious yet gentle and completely safe, absolutely no horror. Soft
diffused glow, painterly children's-book illustration, no harsh black outlines.
No text, no watermark.
```

**C. 碎片世界**
```
Hand-painted 2D game concept art, watercolor and gouache texture with visible
paper grain. Tiny microscopic world with powerful miniature scale cues: a
single paper fiber looks like a huge cliff, floating dust specks drift like
snow, a discarded matchstick lies like a fallen log. Warm amber and soft cream
palette with cool blue shadows. Magical, tender, nostalgic. No text, no watermark.
```

**D. UI 层**  🆕 *草案待确认（2026-11-14）*
```
Hand-painted 2D game UI icon, watercolor and gouache texture on visible paper
grain, soft wet edges, no harsh black outlines, no pure black, no pure white.
Muted low-saturation palette of cream, moss green, warm grey and faded terracotta.
Simple bold readable silhouette at small size, single centered subject, plain warm
cream paper background, even soft light, no cast shadow. Icon for a game menu.
No text, no watermark, no letters, no numbers.
```
> **状态**：草案，**待用户确认后定版**。UI 层此前无独立风格前缀，导致 UI 图只能套用 A/B/C 三条
> 概念图前缀 —— 概念图前缀带「场景 / 大气 / 视差」语义，与图标所需的「单主体 / 小尺寸可读 /
> 均匀光 / 无投影」相冲突。
>
> **UI 层专用注意事项**（本节前缀不适用 §8 检查清单的第 3、6、7 条，详见 `06` 文档 §6.3）：
> - 第 3 条「生成尺寸 ≥ 1536×1024」→ UI 图改为**终稿 128×128**（源稿 512×512）；
> - 第 6 条「命名符合 §4.3」→ UI 图走 §4.3「图标」行 `ui_{category}_{name}`，**不带 `_S/_R`**；
> - 第 7 条「物件类资产已切成透明背景」→ UI 图需抠成**透明背景 + RGBA**；
> - 另需 `Extrude Edges ≥ 4` 与 `Padding 8`（见 `04-UI美术切图与九宫格规范.md`）。

### 6.2 关键内容模板

**场景（背景层）**
```
{Style Prefix A}

{Area description}. {Time of day}. {3-5 个具体物件}.
Wide establishing shot, eye-level, painterly background art for a healing
narrative game. No people, no text.
```

**物件（挂 SkinAnchor 的单品）**
```
{Style Prefix A}

A single {object}, isolated on a plain warm cream paper background, three-quarter
view, soft diffuse light, no cast shadow. Painterly illustration for a 2D game
asset. No text.
```
> 生成后需**重绘出边缘干净的透明背景版本**。

**角色立绘**
```
{Style Prefix A}

A {age} {description}, full body, front three-quarter view, simple neutral
pose, isolated on a plain warm cream paper background with no scenery.
{Expression description}. Ordinary person, not a mascot.
Consistent character design reference art. No text, no watermark.
```

**心结体**（最重要的模板，必须显式排除恐怖）
```
{Style Prefix A}

A being made of {material}, with {light source}. Its form is {form
description}. It suggests {emotion}. It is {mood}, not menacing.
Crucially: it must NOT look like a monster, a demon, a beast, or anything
threatening. It must read as a concentrated emotion given form.
Painterly children's-book illustration, soft edges, no harsh outlines. No text.
```

**角色心象（映界形态）**
```
{Style Prefix B}

The SAME {character description} as the reference, but as a dream-reflection
form: edges slightly translucent and softly dissolving into drifting paper
motes, fabric softened into folded pale cloth, faint warm amber light glowing
from inside the chest. Calm and slightly translucent, not scary, not
ghostly-horror — gentle and wistful. No text, no watermark.
```
> **必须以角色立绘为参考图（image-to-image）**，否则认不出是同一个人。

### 6.3 负面提示词（每次都带）

```
monster, demon, beast, horror, scary, evil, dark atmosphere, threatening,
photorealistic, 3d render, anime style, cel shading, thick black outline,
pure black, pure white, text, watermark, logo, signature, deformed hands,
extra fingers
```

---

## 7. 产能测算与时间分配（个人版）

| 阶段 | 资产量 | 单位耗时 | 合计 | AI 可分担 |
|---|---|---|---|---|
| 背景层（现实） | 12 场景 × 3 张 | 1.5 h | 54 h | 草稿 40% |
| 视差层 | 12 场景 × 4 张 | 0.8 h | 38 h | 草稿 40% |
| 物件层（现实） | 约 120 个 | 0.3 h | 36 h | 草稿 30% |
| 物件层（映界） | 约 120 个 | 0.3 h | 36 h | 草稿 40% |
| 角色 | 20 个 × 3 姿态 | 0.8 h | 48 h | 草稿 30% |
| 心结体 | 4 型 × 4 状态 | 1.0 h | 16 h | 草稿 40% |
| UI + 图标 | 约 60 个 | 0.2 h | 12 h | 草稿 30% |
| **合计** | — | — | **约 240 h** | — |

> **240 小时 ≈ 6 个月每周 8 小时。** 这是纯美术工时，不含游戏逻辑。
>
> **控制手段**：物件层是最容易失控的部分。超过 120 个就必须砍章节，
> 不能靠加班 —— 加班会让画风崩，最后返工更贵。

### 7.1 减产顺序（到点必砍）

1. UI 图标改用手绘简化版
2. 角色姿态从 3 个减到 2 个
3. 心结体状态从 4 个减到 2 个
4. 视差层从 6 层减到 4 层
5. **物件层减数量 = 砍章节**（不可协商）

---

## 8. 开工前检查清单

导入任何一张图之前，逐条确认：

- [ ] 用的是对应层级的风格前缀（A/B/C）
- [ ] 带了 6.3 的负面提示词
- [ ] 生成尺寸 ≥ 1536×1024（后续要缩放）
- [ ] **已经人工统一上色**（暗部色锁死）
- [ ] 边缘干净、无 AI 残留噪点、无文字水印
- [ ] 命名符合 4.3 规则（现实 `_S` / 映界 `_R`）
- [ ] 物件类资产已切成透明背景
- [ ] 贴图设置符合 4.1（尤其 PPU=100 与 Bilinear）

> **第 5 条和第 6 条最容易漏。** AI 图里的文字和错误命名会导致
> 后期批量处理全部错位。

---

## 9. 与 Steam AI 披露的关系

**规则**（2026-01-16 起）：玩家实际看到的 AI 生成内容必须披露；后台效率工具豁免。

> **⚠️ 2026-11-14 口径反转（用户裁决：走「AI 终稿」路线）**：用户不会手绘，终稿改由
> WorkBuddy 生成 + 后处理产出，本节与 `70-发行与运营/01-Steam上架与发行Checklist.md` §2.3
> 的「不披露」口径**同步作废**，按下表执行。原「人工重绘 + 统一上色」管线的记录保留在 git
> 历史，不再作为现行口径。

本项目的口径（2026-11-14 起）：

| 内容 | 是否 AI 生成 | 是否需要披露 |
|---|---|---|
| 概念图（`20-美术/概念图/` 目录） | 是 | **不披露**（不进游戏） |
| 贴图草稿 | 是 | 中间产物，不进游戏 |
| **最终入库贴图** | **是（AI 生成 + AI 精修）** | **按 Steam 要求披露** |
| 代码 | AI 辅助 | 豁免（效率工具） |

### 9.1 AI 终稿管线（2026-11-14 全链路样张验证通过）

```
生成草稿（ImageGen txt2img / img2img，input_fidelity=high）
  → erase 去水印（buddy-image-processing；实测分辨率与色彩类型不变）
  → img2img 色板逼近（仅色调指令级，无 hex 级控制——风格一致性弱环节，已知风险）
  → matting 抠透明（输出 RGBA；有孔洞+晕边伪影）
  → 本地脚本修边（孔洞均值填充 + alpha 收边 1px + 软化；纯本地零消耗）
  → 本地缩放（LANCZOS 至终稿尺寸：立面 512×768~768×1152 / 徽标 128×128）
  → §8 检查（UI 层用 §6.3 适配版）+ 像素扫描（纯黑/纯白/水印残留）
```

首张全链路样张：`ui_codex_courage`（128×128 RGBA，2026-11-14，落 `D:\AI\ArtDrafts\2026-11-14\final\`，不入库）。
操作顺序注意：**img2img 会重新叠加管线水印**，故对场景类资产（水印落在主体区域内）应按
「img2img → erase → matting」排序；徽标类水印落在背景上，matting 即可顺带去除。

> **色感达标时跳过 img2img（2026-11-14 立面 `oldstreet_shopA_S` 实测固化）**：
> 草稿色感已接近 §2 锁定色板时，**省略「img2img 色板逼近」一步直接进 matting**——
> 实测好处：① 省 1 次 ImageGen 调用；② 免除二次 erase（img2img 会再叠水印）；
> ③ 消除 img2img 带来的色漂风险（原草稿色彩即终稿色彩）。判断标准：逐区域比对
> §2.1/§2.2 色板，主要色相、饱和度无明显偏差即视为达标；拿不准时宁可不跳（色板
> 逼近有补救机会，色漂了只能重出）。

### 9.2 关联待改（登记，未动）

- `40-开发/03` §4.6「商店页营销素材使用 AI → 需要披露」——口径需与 §9 反转后对齐；
- `80-体验设计/02` §6 AI 披露口径——同上；
- `70-发行与运营/01` §2.3 已随本批改（见该文件）。

> **M1 #4 前提变化（待另行裁决，不代裁）**：AI 终稿路线下，M1 Gate #4「手绘规范手册」
> 需重新定义为「AI 生成参数 + 后处理 SOP」（笔刷/色板/线稿/材质四要素 → 提示词模板/
> 色板指令/负面词/后处理参数四要素），是否如此调整由用户裁定。

---

## 10. image-to-image 成对生产链路（_S/_R 标准做法）

> **2026-11-14 验证固化**（用户裁决）。第一条链路：便利店立面 `oldstreet_shopA`，样张见 `07` §1 交接卡。

### 10.1 已验证的结论

WorkBuddy ImageGen 的 image-to-image（`input_fidelity=high`）**能保持 `_S`/`_R` 构图一致**。以 `_S` 定版为输入、提示词只改光照与色板（现实层 A 前缀 → 映界层 B 前缀），实测以下要素全部逐项对齐：山形屋顶、红锈雨棚、雨棚下空白挂牌、玻璃门与门窗位置、门前盆栽、背景树篱。`03` §5「同构图、只切换光照与色板」的 60% 复用策略由此获得可复现的落地手段。

### 10.2 标准做法（后续所有 SkinAnchor 物件适用）

适用于全部换皮锚点物件（`oldstreet_shrine` / `oldstreet_booth` / `oldstreet_tree` 等）：

1. 先出 **`_S`（现实层）定版草稿**——构图在此步锁定；
2. 再以 `_S` 为 image-to-image 输入（`input_fidelity=high`）出 **`_R`（映界层）**——只改光照与色板，不改构图描述；
3. 两张草稿一起交手绘重绘，手绘阶段维持同构图（`_R` 在 `_S` 终稿上叠改光照色板）。

### 10.3 工具链位次调整

- 本机 ComfyUI 的 img2img 工作流模板从「必需」**降级为「可选」**——`06` 附录 B 中对应缺口项按此口径处理；
- WorkBuddy ImageGen 为当前默认出图通道；DML/CPU 双档 runbook 保留作备用能力。

### 10.4 水印口径（2026-11-14 实测）

ImageGen 会在成图**右下角强制叠加**「AI生成 / WORKBUDDY」水印；`footnote` 空白值验证无效，提示词与参数均无法去除。处置口径：**草稿接受水印**（草稿本就允许带 AI 痕迹），**手绘重绘时右下角区域整体覆盖**，终稿不含任何水印像素，不影响 §9 的披露口径与 §8 第 5 条检查。


## 11. 背景层（B/P 层）AI 生产可行性评估（2026-11-14 实测，未出正式图）

针对 §1 规定的背景/视差层 **2048×1024** 规格，对 WorkBuddy 工具链做了查证与一次 enhance 实测：

### 11.1 实测结论

| 查证项 | 结果 |
|---|---|
| ImageGen 支持尺寸 | **2048×1024 已实测支持（2026-11-14 方案 A 探测：原生直出、无报错无缩边）**；官方示例虽只列到 1536×1024，但参数为自由字符串，更大尺寸（如 4096 宽）未验证 |
| **enhance 超分** | **不超分**——1024×1536 进、1024×1536 出，仅锐化/去噪（拉普拉斯方差 880→1759，结构差异 MAD 4.64/255）。「enhance 拉到 2048」路线不成立 |
| 物件层管线复用性 | erase→matting→修边→缩放链路对背景层**不适用**（背景不抠透明），仅保留 §8 检查 |

### 11.2 三个方案对比

| | A：直接 2048×1024 | **B：1536×1024 出图 → 裁 2:1 → 放大 1.33×（推荐倾向）** | C：接受 1536 宽，Unity 里缩放 |
|---|---|---|---|
| 可行性 | 低/未证——2048 不在支持列表，需 1 次探测调用验证（可能被拒或静默缩边） | **高**——1536×1024 在示例内；1536×768 裁切后 LANCZOS 放大到 2048×1024 | **最高**——零处理 |
| 画质 | 最优（原生分辨率） | 远/中景层无感；近景前景层轻微软化（水彩风宽容度高） | 全层统一轻微软化（相机下每世界单位像素少 25%） |
| 调用成本 | 每层 1 次 + 探测 1 次 | 每层 1 次，本地缩放 0 额外 | 每层 1 次 |
| 工时 | 低 | 低（每层加 ~2 分钟本地处理） | 最低 |
| 风险 | 探测失败浪费 1 调用 | 前景层发软可感知时需回退 A/C | 大屏近景偏糊 |

### 11.3 推荐倾向（不下结论）

**方案 A 探测已成功（2026-11-14）**，三方案格局更新为：**A（2048×1024 直出，无放大损失）成为首选**；B 降级为 A 失败时的备用；C 仅在调用预算极紧时使用。探测样张：`D:/AI/ArtDrafts/2026-11-14/bgtest_2048x1024_probe.png`（内容即天空+远山，可作 LayerSandbox Sky 层候选素材）。

**总判断：背景层「能做出可接受的效果」，不必换工具 / 外购 / 保持灰盒。** 首批只需 LayerSandbox 一套（约 3-4 张背景 + 1-2 张视差），未启动。

### 11.4 工程首落地实测（2026-11-14，Sky + FarHills 已接入 LayerSandbox 并验收）

- **方案 A 正式成立**：FarHills 2048×1024 原生直出，1 次调用；Sky 直接复用探测样张（0 调用）。本批共 **1 次生成调用**。
- **`background: transparent` 参数无效**：ImageGen 传 transparent 仍返回 RGB 不透明图。远山类透明背景**不要指望直出 alpha**，可靠做法是"纯白背景生成 → 白底亮度键抠图（`alpha = 1-min(r,g,b)/255` 后按山体实色 alpha 归一化 + unpremultiply）"——雾化渐变会转成半透明 alpha，恰合远景柔边需求，无需 AI matting。
- **背景层不需要 _R 映界版**：视差层挂 `BlendTint` 染色即可（昼色用 white，真图自带颜色；夜色保留原深蓝紫参数）。本批省 2 次调用。
- **"生成构图 + 本地裁剪"定尺法**：生成图内山体占比不可精确控制（要求 30% 实得 ~38%），接入宽度/山高冲突时**裁掉无效区**（Sky 裁底部树林条、FarHills 裁上部透明区）而非硬缩放——同时解决构图、宽度覆盖与画面底部露杂三个问题。
- **水印**：两图右下角同位水印，克隆左邻纹理修补即可；羽化 mask 在贴到图像右/底边界处必须强制不回退，否则角落残留。
- **视差接入公式**（灰盒 PPU=32、1×1 单位方块 → 换真图 PPU=100）：`scale = 目标世界宽 ÷ (图宽px/100)`；纵向位置按"图内山脊像素位置 → 世界 y"反推。覆盖宽度需求 = `2×(视野半宽 14.22 + 相机最大位移×(1-factor))`，LayerSandbox 相机可达 ±40（Ground collider [-40,40]）。
- **ParallaxLayer 符号 bug** 已修（见 `07` §9.13）：接入背景层后 Play 必现，灰盒期不可测。

### 11.5 MidTown/NearTown 落地补充（2026-11-14）

- **建筑带抠图不用白底亮度键**（浅色墙面会误判半透明），改用**连通域背景判定**：纯白(min≥250)且与图像边界连通的区域才置透明，BFS 洪泛实现（项目环境无 scipy/cv2）；建筑内部白色（拱廊、白墙）无损保留。
- **"带高被宽度反锁"公式**：单张 2048px 图覆盖世界宽 W 时，带内世界高 h = W·Hc/2048（Hc=裁后带像素高）。若屋顶瓦面区占比过大（如 NearTown 546px 带、屋顶占 31%），在 s=3.925 下屋顶就占 7+ 世界单位——**纵向分段压扁**（屋顶区 LANCZOS 压到 50-60%，墙面原样）可在不动宽度/轮廓的前提下把画面让给细节区。
- **带底沉到视野外**（y<-8）：切面永不可见，画面内自动只显示屋顶线以下，省去精确裁底。
- **等效 PPU 概念**：2048px 图接 W 世界宽 → 等效 PPU = 2048/W。MidTown 35 / NearTown 26，对应上屏放大 1.3~1.7×（45 px/单位屏密下）。近景层要更锐需出更宽图或拆双 sprite，暂未需要。
- **交互式编辑器不稳时**：全部接入/校验/截图可走 batchmode 一次性脚本（importer→场景→保存→数值校验→`Camera.Render` 出 PNG→`EditorApplication.Exit(0/1)`），本轮实测可靠。编辑模式渲染截图记得给**所有视差层**按公式施加位移，否则极端机位会误报露底。

### 11.6 Props/Foreground 落地补充：镜像平铺与收尾清单（2026-11-14）

- **视差层宽度-清晰度矛盾的标准解**：需求宽 W=2×(14.22+40×factor) 会随 factor 增大失控（Props 96、FG 120），单图接入等效 PPU 掉到 17-21。**N 瓦片镜像平铺**：`瓦片世界宽 = W/N`、`scale = W/(N×20.48)`、`等效 PPU = 2048×N/W`，瓦片间 flipX 交替 + y 抖动（±0.2-0.3）+ 内容左右边缘 alpha 淡出（300px）消接缝。N 的下限由"等效 PPU ≥ 40"反推（45px/单位屏密下 1.1× 放大）。
- **多瓦片挂法**：瓦片做成层的**兄弟 GameObject**（同 parent、同 ParallaxLayer 参数、同 BlendTint 颜色、各自 sortingOrder），不要做子物体——BlendTint 只染 `GetComponent<SpriteRenderer>()`，子物体夜色会失染；兄弟物体方案零代码改动。
- **离散物件层（Props 类）生成要点**：提示词强制"共同基线在画布底边、左右 140px 净空、互不重叠"；接入前按列投影分段做**逐物件尺寸仲裁**（AI 对物体绝对尺寸无概念，路灯画到 7.8 世界单位），缩放以基线锚定。基线用 `renderer.bounds` 对照 Ground 顶验证。
- **稀疏前景层（FG 类）竖向映射**：tile 世界高 = 1024×scale/100，可见窗只有 16 单位，内容必须落位在可见行段；树冠带 + 底部遮挡带 + 中部全透的三段构图可行，树冠淡出边缘在浅色天空背景上不可见，不必追求抠图完美。
- **验收纪律**：编辑模式截图的目测坐标不可靠（渲染缩放+取景偏移，本轮连续 3 次误判），**先取 renderer.bounds 数值真值，再按换算坐标裁片目检**；覆盖校验用公式算，不靠看图。
- **编辑器异常**：见 07 §9.15 登记（交互编辑器 4 次静默退出，batchmode 可靠，接入工作默认走 batchmode）。

### 10.5 _R 遮罩复用与浅色物体抠图（2026-11-14 pigsty 落地补充）

- **浅色物体（白猪/白猫/浅色墙面）不能对 _R 独立抠图**：白底洪水填充会把物体本体一起泄漏掉（pigsty _R 的粉猪变透明洞）。**标准做法：_R 的 alpha 直接取 _S 终稿的 alpha**——SkinAnchor 着色器的 `_MainTex` 遮罩本来就来自 `_S`，两版遮罩本就应当同源；_R 只需提供遮罩内的 RGB 笔触。
- **_R 内"内容被移走"的区域**（如塌栏露出的纸底）：不要用邻域填充硬补（只会推出浅糊色），改用 **_S 颜色 × 夜色线性映射**（`r*0.40+8, g*0.50+16, b*0.58+30` 起步，按图层色相微调）填充，读作"该物在夜里的残影"，与周边 _R 笔触色调一致。
- **IoU 口径补充**：_R 草稿里的游离元素（悬浮光珠、飘散叶）会拉低全画布 IoU，但它们在 _S 遮罩外**游戏内不可见**——验收报两个数：全画布 IoU + `_S 遮罩内覆盖率`（后者才是有效口径，门槛 0.95 适用后者）。
- **白底生成图的水印意外之喜**：白水印叠白底不可见，物体类素材（白底出图）无需修补水印；只有铺满型素材（天空/背景层）才需要克隆修补。
