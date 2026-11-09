# 《明日神明》Steam 上架与发行 Checklist

| 项目字段 | 内容 |
|---|---|
| 文档编号 | **STEAM-01** |
| 文档版本 | **v0.1** |
| 状态 | 草案（发行前逐条勾选） |
| 作者角色 | 制作人 / 技术总监 |
| 最后更新 | 2026-10-28 |
| 适用引擎 | Unity 6.3 LTS + URP 2D Renderer（Windows 构建，Steam Deck 走 Proton / 可选 Linux 构建） |
| 关联文档 | 00-提案/01-市场与商业分析（定价 ¥48/¥78、愿望单目标、Next Fest、48h hotfix、退款率 <8%、好评 ≥90%）/ 20-美术/03（§9 AI 披露）/ 80-体验设计/02-音频与本地化规范（§6 AI 披露口径）/ 80-体验设计/01-UI与交互规范（手柄 / 色觉友好）/ 90-技术规范/02-性能与画质档位规范（待建，Deck 60fps 指标） |

> **本文件定位**：项目此前**没有发行/上架操作文档**。`00-提案/01` 给出了市场规模与 KPI，但没有任何"怎么把游戏推上 Steam"的可执行清单。
> 本文把合规、配置、物料、首发流程拆成**可勾选的检查项**，供发行前逐条验收。所有 Steam 资产尺寸/格式以 **Steamworks 后台当前要求为准**（官方会更新，文末已标注核对动作）。

---

## 0. 发行定位与前置硬条件

| 项 | 结论 | 备注 |
|---|---|---|
| 目标平台 | **单一平台**：PC（Steam）+ Steam Deck | `40-开发/03` 已取消 Switch；不碰主机 |
| 定价 | **¥48（标准）/ ¥78（含原声带+电子设定集豪华版）** | 见 `00-提案/01 §定价` |
| Steam Direct | 一次性 **$100** 注册费，创建 App 后获得 **AppID** | 必须法人/个人主体资质 |
| 国区商业化 | **必须取得版号** | `00-提案/01 §11`：版号是国区硬门槛；**提前 6–12 个月**启动，不可与上线同步 |
| 语言 | 首发 zh-CN，同步 en / ja | 日区是商业重点（ja 质量不可妥协） |

> ⚠️ **版号是本项目最大时间风险**：若国区发售依赖版号，则"过审"必须排在"按愿望单节奏上线"之前；建议首发先走**海外（en/ja）**，国区等版号就绪后二次上线（或全球同步但国区锁区至过审）。

---

## 1. Steamworks 配置 Checklist

### 1.1 基础配置
- [ ] 完成 Steam Direct 注册，缴纳 $100，创建应用获得 **AppID**（记录到 `docs/...` 发行台账）。
- [ ] 配置 **Store Presence**：类型 = 游戏；发行商 / 开发者名称；支持语言勾选 zh-CN / English / Japanese。
- [ ] 填写 **成人内容调查（SDK）**：本作为治愈无暴力，**评级倾向 ESRB E / PEGI 3**（最终以评级机构为准）。
- [ ] 填写 **AI 生成内容披露**（见 §2.3）。

### 1.2 云存档（Steam Cloud）
- [ ] 在 Steamworks「Steam Cloud」启用，配置 Auto-Cloud 路径 **或** 接入 `ISteamRemoteStorage`。
- [ ] ⚠️ **已知缺口**：当前 `SaveSystem.cs` 仅写 `Application.persistentDataPath` 本地 JSON，**未接 Steam Cloud**。上线前必须补"存档↔Steam Remote Storage 同步"，否则玩家重装 / 换机丢档，直接拉低好评。
- [ ] 同步时机复用现有 `AutoSave`（120s 间隔）+ 退出时保存；接入后做一次**跨设备读档验证**（关联 `90-技术规范/02` 的 schemaVersion 迁移链）。

### 1.3 成就（Achievements）
- [ ] 在 Steamworks「Stats & Achievements」定义成就，**全部对齐五维/共鸣叙事，禁止战斗/惩罚类**。
  - 建议（示例，待玩法 finalize）：`ACH_FIRST_RESONANCE`（首次完成共鸣对决）、`ACH_DIMENSION_FULL`（任一维度成长至满）、`ACH_ALL_KNOTS`（全心结和解）、`ACH_DIARY_COMPLETE`（通关合成"你的一生"）。
- [ ] 成就图标按 Steam 要求（64×64，透明 PNG）；风格复用 `ui_*` 水彩图标（`20-美术/03-Unity2D美术量产规范与AI提示词库` §4.3），禁止纯黑描边。

### 1.4 构建与分支（Depots & Branches）
- [ ] 配置 **Depot**（Windows 64-bit；若提供 Linux 构建则加 depot）。
- [ ] 配置 **Branch**：`default`（发布）/ `beta`（试玩、Next Fest、内部 QA），beta 设密码。
- [ ] 设置 **Launch Option**：可执行 `TomorrowsGods.exe`，无启动参数；无第三方启动器（Deck 兼容性要求）。

---

## 2. 合规性

### 2.1 版号与区域
- [ ] **国区版号**申请提交并进入流程（提前 6–12 个月）；记录受理号与预计过审窗口。
- [ ] 若全球首发含国区，确认版号在最晚上线日前到位；否则国区锁区。
- [ ] 海外定价按区定价（en/ja 区参考 `$` / `¥` 等值换算），避免区价差套利。

### 2.2 年龄与内容评级
- [ ] 完成 **ESRB / PEGI / 其他地区** 自评问卷（无暴力、无惩罚失败、无宗教布道 → 低龄友好）。
- [ ] 游戏内无真实人物姓名、无宗教内容（红线 Ⅴ），评级材料如实填写。

### 2.3 AI 内容披露（口径）
> 对齐 `20-美术/03 §9` 与 `80-体验设计/02 §6`：玩家实际看到的 AI 生成内容须披露；后台效率工具豁免。

- [ ] 在 Steamworks「AI Content Disclosure」据实勾选。本项目**推荐口径**：
  > "AI-assisted tools are used only in pre-production drafts (concept art sketches, music demos) that are **not shipped**. All final in-game artwork is hand-painted/color-unified by humans, and music is human-composed/licensed. No AI-generated content appears in the released game."
- [ ] 若任一 AI 生成资产/音乐**最终进游戏**，必须改为"是"并说明范围（不可隐瞒，违反 Valve 政策有下架风险）。
- [ ] **（2026-11-10 补充口径：覆盖商店页营销素材）** 上方英文口径只约束「随游戏发布的美术」，**未覆盖商店页营销素材**。按 `40-开发/03 §4.6`（「商店页营销素材使用 AI → 需要披露」「商店页主视觉 → 人工基于概念图重制、需谨慎评估」），本项目准确表述为：
  > "AI-assisted tools are used only for internal pre-production drafts that are neither shipped in-game nor published as-is. Store-page marketing assets (capsules, Library assets, logo, screenshots) that start from an AI draft must be hand-painted / significantly reworked by humans and pass the no-text-watermark and hand-color-unification checks in `20-美术/03:315`. If any final marketing asset still bears visible AI-generated characteristics, it must be declared in Steamworks AI Content Disclosure."
  >
  > 中文等价：**商店素材中若使用 AI 辅助生成的草稿，终稿须经人工手绘重绘或显著修改；若终稿仍保留明显 AI 生成痕迹，须在商店页按 Steam AI 披露要求如实申报。**
  >
  > 依据与三方案取证见 `07-商店素材缺口与最小发布集.md` §2.4。本条只补口径，不改动上方英文原文、不代填后台。

---

## 3. Steam Deck 兼容性检查（Verified 导向）

> 设计已天然贴合 Deck：手柄/键鼠/触屏三套映射（UI 规范 §0 原则 4）、色觉友好、无失败惩罚。逐项核对 Valve 四类标准：

### 3.1 输入（Input）
- [ ] **默认手柄可全程游玩**：确认对话选项、手账四屏、设置均可手柄操作（Y 呼出手账、B 返回/跳过）。
- [ ] 不做"必须鼠标/键盘"的隐藏操作；陀螺仪/触摸板非必需。
- [ ] 手柄映射文档内置（设置页可查）。

### 3.2 显示（Display）
- [ ] 默认分辨率/比例下**文本清晰可读**（映界高对比模式可选，UI 规范 §4/§5）。
- [ ] **无启动器 / 无外部依赖应用**（直接进游戏）。
- [ ] 字幕/对话字体在 7" 屏不偏小（参考 Deck 阅读节奏，UI 规范 §0）。

### 3.3 图形（Graphics）
- [ ] 默认图形配置即在 Deck 上**稳定 60fps**（指标见待建 `90-技术规范/02-性能与画质档位规范`；中配档位对齐）。
- [ ] 不需玩家改第三方/控制器配置即可正常显示。
- [ ] 后处理（纸纹/水彩晕染/暗角/2D 光照）在 Deck 有 Fallback 档（关联待建性能文档）。

### 3.4 系统（System）
- [ ] Windows 构建经 **Proton** 验证可启动、存档、退出无崩溃；或提供原生 **Linux 构建**（更稳的 Verified）。
- [ ] 无兼容性警告弹窗；不意外拉起浏览器/外部进程。

---

## 4. 商店页物料清单

> ⚠️ 尺寸以 **Steamworks 后台当前要求**为准（官方会调整），提交前务必复核官方文档。下表为 **Steamworks《Graphical Assets》官方现行值（2024-08 尺寸更新）**，逐项取证见 `07-商店素材缺口与最小发布集.md` §1。
> **（2026-11-10 修正：按 Steam 官方现行规格更新，旧尺寸已不被接受；历史原文保留以存溯源）** 旧表整体移入 §4.1.2，仅作溯源；名称 / 尺寸对应关系见 §4.1.1 表下注。

### 4.1 图像资产

#### 4.1.1 官方现行规格（Required / Optional）

| 资产类型 | 官方现行尺寸 (px) | 判定 | 数量/说明 |
|---|---|---|---|
| Header Capsule（页头胶囊） | **920 × 430** | Required | 1 张；与 Library Header Capsule 同尺寸，可同图复用 |
| Small Capsule（小胶囊） | **462 × 174** | Required | 1 张；≈2.66:1 超扁，必须单独构图 |
| Main Capsule（主胶囊） | **1232 × 706** | Required | 1 张；商店页主视觉（旧表误记为 Library Capsule 616×353） |
| Vertical Capsule（竖版胶囊） | **748 × 896** | Required | 1 张；竖构图，角色向 |
| Library Capsule（库封面，竖版） | **600 × 900** | Required | 1 张 PNG；旧表「Portrait Capsule」实为此项 |
| Library Hero | **3840 × 1240** | Required | 1 张 .png；中心 860×380 安全区不可裁，禁含文字；旧表误记为「Page Background / Hero」 |
| Library Logo | **1280 宽 或 720 高**，透明 .png | Required | 1 张纯 LOGO 字标；旧表「Small Capsule / Logo 320×150」并非官方资产位 |
| Library Header Capsule | **920 × 430** | Required | 1 张 PNG；可复用 Header Capsule |
| App Icon | **184 × 184**，.jpg | Required | 1 张；由 LOGO 派生 |
| Shortcut Icon | **256 × 256**，.ico / .png | Required | 1 张；由 LOGO 派生 |
| 截图 Screenshots | **最低 1920 × 1080，16:9** | Required | **至少 5 张**，至多 20 张；**必须真实游戏画面**，禁概念图 / 预渲染图 / 奖项 / 营销文案；含现实/映界对比、对话、手账、共鸣演出 |
| Event Cover（活动封面） | **800 × 450** | Required（条件） | 1 张；仅发公告 / 活动时需要，不计入首发静态集 |
| Page Background（页背景） | 1438 × 810 | Optional | 1 张；低调不抢文字 |
| Event Header | 1920 × 622 | Optional | 1 张；旧表「Community / Library Hero 1920×620」近似此已废弃项 |
| Bundle Images / Artwork Overrides | 无官方固定位 | Optional | 仅建 Bundle / 限时换图时需要 |
| 成就图标 | 64 × 64 | 非商店页资产 | 按 §1.3 成就数，随成就实装 |

> **名称 / 尺寸对应关系（旧 → 新）**：`Library Capsule 616×353` → **Main Capsule 1232×706**（616×353 为 2024-08 前旧显示尺寸，官方已停止接受）；`Portrait Capsule 600×900` → **Library Capsule 600×900**（尺寸正确、名称归位）；`Page Background / Hero 3840×1240` → **Library Hero 3840×1240**，Page Background 另为 Optional 1438×810；`Community / Library Hero 1920×620` → **Event Header 1920×622（Optional）**；`Small Capsule / Logo 320×150` → **Small Capsule 462×174** + 独立的 **Library Logo**；截图下限 `1280×720` → **1920×1080**。`Header Capsule 920×430` 尺寸正确，保持不变并补 Library Header Capsule。
> **首发最小图像集**：10 类 Required 单图 + 5 张截图 = 15 个文件位 / 约 7 组独立构图，见 `07` §4.2。

#### 4.1.2 历史原文（2026-11-10 修正前，已废弃，仅存溯源）

| 资产类型 | 推荐尺寸 (px) | 数量/说明 |
|---|---|---|
| Library Capsule（库封面） | **616 × 353** | 1 张，主视觉 |
| Header Capsule（头图） | **920 × 430** | 1 张 |
| Portrait Capsule（竖版库图） | **600 × 900** | 1 张（库列表展示） |
| Page Background / Hero（商店页头图） | **3840 × 1240**（最大） | 1 张，水彩大图 |
| Community / Library Hero | **1920 × 620** | 1 张 |
| Small Capsule / Logo | **320 × 150** | 透明 PNG 优先 |
| 截图 Screenshots | 最小 **1280 × 720**，推荐 1920×1080 / 2560×1440，最大 3840×2160 | **至少 5 张**，至多 20 张；含现实/映界对比、对话、手账、共鸣演出 |
| 成就图标 | **64 × 64** | 按 §1.3 成就数 |

> 风格红线：全部水彩绘本风、低饱和、禁纯黑纯白（`20-美术/03-Unity2D美术量产规范与AI提示词库` §2.3）；现实/映界双态截图最能体现"同图异层"卖点。

### 4.2 预告片（Trailer）

| 项 | 规格 |
|---|---|
| 格式 | **MP4（H.264）** |
| 比例 / 分辨率 | **16:9，1920×1080**（最低 1280×720，最高 3840×2160） |
| 时长 | 精选预告 60–120s；可附 30s 短版 |
| 必须有 | **Featured Trailer**（商店页主预告）—— **项目自定发行标准（高于 Steam 最低要求；Steam 官方 Required 清单不含预告片）**；项目内仍按必填执行，不得跳过 |
| 内容 | 现实/映界切换、对话演出、共鸣高潮、手账/图鉴一瞥；**配乐即情感引擎**，用原创曲 |
| 字幕 | en/ja 版配对应语种字幕或纯视觉叙事 |

> **口径裁决（2026-11-10）**：Valve 规则层面预告片**不是上架硬必需** —— Steamworks《Graphical Assets》的 Required 清单全为静态图像（4 store capsule + 截图 + 2 icon + 4 library asset + 条件 Event Cover），《Coming Soon》用词为 "ideally a gameplay trailer"。本章「必须有」是**本项目自定的更严发行标准**：执行者不应误以为不交预告片会被 Steam 驳回，也不应据此跳过项目内要求。取证见 `07` §1.3；若维持项目必填，MVP 需追加预告片，且它同样被 `07` §3 的实机画面阻塞卡住。

---

## 5. 首发流程（SteamPipe 推送）

> SteamPipe = Steam 内容分发管线，通过 **ContentBuilder + steamcmd** 上传构建。

### 5.1 工具准备
- [ ] 下载 **Steamworks SDK**，取 `tools/ContentBuilder/`（含 `builder/`、`scripts/`）。
- [ ] 准备 `app_build_{AppID}.vdf` 与 `depot_build_{DepotID}.vdf`（指向本地构建输出目录）。
- [ ] 准备 steamcmd 登录凭据（发布账号）。

### 5.2 上传与发布步骤
1. [ ] Unity 出 **Windows x64** 构建（IL2CPP 或 Mono；建议 IL2CPP 体积/启动更优），自测无 Console 报错（关联待建 `60-执行/02-测试与QA规范`）。
2. [ ] 本地把构建产物放入 ContentBuilder 的 `content/` 对应 depot 目录。
3. [ ] 编辑 `app_build_{AppID}.vdf`：`setlive` 先指向 **`beta`** 分支（内部验收），`desc` 写版本号。
4. [ ] 运行 `steamcmd +login <user> +run_app_build <path>/app_build_{AppID}.vdf +quit` 上传。
5. [ ] Steamworks 后台切到 `beta` 分支，内部 / Next Fest 试玩验收（含 Deck Proton 实测）。
6. [ ] 验收通过后将 `setlive` 改为 **`default`** 重新提交，或后台直接把构建设为默认分支。
7. [ ] 发布前最后确认：商店页全部资产就位、定价生效、区可用性正确（国区按 §2.1 锁区与否）。

### 5.3 上线后运营（来自 `00-提案/01` KPI）
- [ ] **首个 hotfix 48 小时内**发布（修复首发集中问题）。
- [ ] 监控 **好评率 ≥ 90%**、**退款率 < 8%**；退款异常时优先排查存档/Deck 兼容性。
- [ ] 上线后 90 天：本地化补丁、免费小章节 / 图鉴扩展、筹划 DLC（原声带 / 电子设定集）。
- [ ] 愿望单复盘：Next Fest 目标 5 万、首发前 12–18 万（中性 15 万）。

---

## 6. 发布前总检表（合并）

- [ ] AppID 已获取，Steam Direct $100 已缴
- [ ] 国区版号已受理 / 或国区已锁区排期
- [ ] 商店页文案 + 全部图像/视频资产就位（§4 尺寸核对官方最新）
- [ ] 云存档已接入 Steam Remote Storage 并跨设备验证
- [ ] 成就定义 + 图标就位
- [ ] AI 披露据实填写
- [ ] Deck 兼容性四类全过（含 Proton/Linux 实测 60fps）
- [ ] 三语种（zh-CN/en/ja）文本完整无缺失（关联 AUD-LOC-01 缺失翻译拦截）
- [ ] SteamPipe 上传脚本跑通，beta 验收通过，default 发布
- [ ] 48h hotfix 预案就绪

---

## 7. 待定项与待建文档关系

| # | 问题 | 建议 |
|---|---|---|
| 1 | 是否提供原生 Linux 构建以稳拿 Deck Verified？ | 倾向：先 Windows+Proton 验证；若 Verified 受阻再补 Linux |
| 2 | 国区版号与全球首发节奏如何错开 | 倾向：海外先发，国区过审后二次上线 |
| 3 | 云存档接 Auto-Cloud 还是显式 Remote Storage | 倾向：显式 `ISteamRemoteStorage`，可控且与现有 SaveSystem 解耦 |

**与缺失清单其余文档的关系**：本文的 Deck 60fps 指标、后处理 Fallback、云存档跨版本兼容，依赖待建：
- **测试与 QA 规范**（`60-执行/02`，Consolse 零报错、跨版本存档、Deck 实测脚本）
- **性能与画质档位规范**（`90-技术规范/02`，Deck 60fps 红线与 Fallback 细则）

---

> **红线自检**：本文未违反任何一条红线——成就与商店素材均围绕治愈/共鸣叙事设计（无战斗/惩罚数值）、明确要求无真实人物姓名与宗教内容（§2.2）、AI 披露口径与项目既定合规一致、未引入任何"天选之子"或失败惩罚机制。
