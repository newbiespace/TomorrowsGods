# 05 · Steam 商店页文案 — 英文版（en v0.1）

| 字段 | 内容 |
|---|---|
| 文档编号 | **STEAM-05**（`docs/00-文档地图.md` 70 段已补登，见 §6） |
| 版本 / 状态 | **v0.1 英文草案**，待 review；只产 en，ja 另批；不含任何发布动作 |
| 日期 | 2026-11-10 |
| 性质 | **对外可发布英文文案 + 翻译原则与自检**；不生成图片、不填 Steamworks 后台、不定价 |
| 依据（本批只读） | `03-Steam商店页文案框架.md` 中文 v0.1（§1 / §2.1–2.3 / §3 4 条 / §4）与其 §5.2 三条改写原则；`AGENTS.md` §0 / §2 / §7；`00-提案/00` `:21-26`（官方英文名 / 副标题 / 一句话定义）；`20-美术/01` `:53`（三层世界英文术语）；`70-发行与运营/01` `:26`（首发 zh-CN 同步 en / ja） |
| 与 03 号的关系 | **另立独立文件**，不追加为 03 的 §9；03 仍是中文定调与内部工作稿的唯一出处，本文不改动 03 一个字。选择理由见 §6 |
| 边界 | 零代码、零资产、零场景、零生成器、零测试改动；未改 `AGENTS.md`、未改 03 号、未改文档地图、未改核心设计文档 |

> **一句话定位**（`AGENTS.md:6`）：一款关于梦想、遗憾与希望的「现实 × 梦境」双界生活冒险 RPG。

---

## 0. 翻译原则与映射（先读）

> 本节是**长驻约束**，适用后续 ja 版与各批次译文修订。承接 03 号 §5.2 三条改写原则：① 长描述可用将来时 / 情感化，Features 只能用现在时 / 已实现事实；② 每条保留的 Features 必须有 `【已落盘】` 证据；③ 不出现具体数值，除非已定稿。

### 0.1 四条翻译原则

1. **短描述优先保情感钩子，字数超限时删修饰、不删核心意象。** 核心意象锁定为：游戏名、双界（现实 × 梦境）、类型（生活冒险 RPG）、青禾镇、不是拯救世界、蹲下来听、九岁女孩、纸板屋、没敢问出口的那句话。
2. **长描述不逐字直译**，按英文商店页习惯重组句式与标点，但**信息量与中文版一一对应**，不增不减场景、意象与情绪落点。
3. **Features 严格直译，不改写、不加不减。** 标题与展开句逐句对应中文 §3；中文 §3 各条下的 `> 游戏内证据【已落盘】` 括注属内部工作稿（03 §6 明确「不建议随商店页发布」），**不进入英文对外文案**。
4. **不出现中文版「七个章节步骤」这类第一章配置事实之外的数值。** 释义：允许保留中文原有的**人物设定数值**（九岁）与**第一章配置事实**（七个章节步骤）；`38 个节点` 等工程证据数值已于 2026-11-10 移入 §5.3 内部登记区，不再进入对外文案。**不写任何内容规模数值**（全作章数、总时长、结局数、售价、平台数）。数值白名单与核查见 §5.3。

### 0.2 时态映射（中文 → 英文）

| 区块 | 中文语气 | 英文映射 | 禁止 |
|---|---|---|---|
| §1 短描述 | 陈述 + 转折（不是…而是…） | 一般现在时 + 破折号否定转折 | will / can、任何功能词 |
| §2.1 世界观 | 设定陈述（不是…是…；不会…只会…） | 一般现在时 + 否定 | 布道式措辞、神迹肯定句 |
| §2.2 玩法循环 | **将来时 + 情感化**（会…／会给…／会悄悄…） | **will / can / 纯描写** | 具体机制动词、系统名、"feature / support / include" |
| §2.3 情感主题 | 故事现在时 + 情感化落点 | 一般现在时（叙事规律） | 机制名「共鸣对决」、结局数 |
| §3 Features | **现在时 / 已实现事实** | **一般现在时**（含被动 / 系表） | will / can / would、承诺式动词、营销形容词 |

### 0.3 术语与专名对照（不自造）

| 中文 | 英文（本文采用） | 依据 / 备注 |
|---|---|---|
| 《明日神明》 | *Tomorrow's Gods* | `00-提案/00:22` 官方英文名，**不另译** |
| 碎片世界物语 | *Fragments of Tomorrow* | `00-提案/00:23` 官方副标题，本文短描述未使用 |
| 青禾镇 | Qinghe | 音译，不臆造意译名 |
| 小满 | Xiaoman | 音译；人物虚构，符合红线 5 |
| 现实 / 映界 / 碎片世界 | the everyday world / the reflected world / the fragment world | 描述性直译；项目内部美术术语为 Surface / Reflectia / Fragment（`20-美术/01:53`），**对外文案不塞内部代码词** |
| 纸屋 / 小猪 | a house of paper / a little pig | `50-剧本/01` 小满段落 |
| 神明 | Gods | 世界观设定，且英文同样明写「不显灵、不赐福」，非宗教布道（03 §5.1 已判通过） |
| 时间跳跃 | a leap of time | 沿用中文既有诗意表述，不写成 "time-skip system" |

### 0.4 红线口径继承

沿用 03 号 §0 定稿，**两条分别自检、互不替代**：**红线 5** = AGENTS 五条红线中的「不出现真实人物姓名 / 宗教布道 / 纯黑纯白高对比」；**W5** = 发行专项检查项「不夸大、不承诺未实现内容」。本文 §5 两条并列自检，且不改写 `AGENTS.md` 原文。

---

## 1. Short Description（Steam 页头，≤300 字符）

> Tomorrow's Gods is a life-adventure RPG of two worlds, the everyday and the dream. In Qinghe, you're not here to save the world — you're here to crouch down and listen to a nine-year-old girl finish the story of her cardboard house, and the question she never dared to ask.

- **实测 273 字符**（含空格与标点，Unicode 码点计），**在 Steam 300 字符限制内**，余量 27 字符。
- 未逐字直译：中文的「在青禾镇，你要做的不是…而是…」重组为英文商店页惯用的 `you're not here to … — you're here to …`；「那间纸板屋」与「一直没敢问出口的那句话」并列收尾，保住情感钩子。
- 核心意象 9 项全部保留（游戏名 / 双界 / 类型 / Qinghe / 不拯救世界 / 蹲下听 / 九岁女孩 / 纸板屋 / 没敢问出口的话）。
- **压缩备选（237 字符，未采用）**：*Tomorrow's Gods is a life-adventure RPG of two worlds. In Qinghe, you're not here to save the world — you're here to crouch down and listen to a nine-year-old girl tell you about her cardboard house, and the question she never dared ask.* 仅在后台字符上限收紧时启用；按原则 1，它删的是修饰（the everyday and the dream / finish the story of），核心意象未删。

---

## 2. About This Game

> 三段与中文 §2.1 / §2.2 / §2.3 一一对应；每段后的括注为内部依据，**不随商店页发布**（03 §6）。

### 2.1 The World（对应中文 §2.1，一句）

> Gods here do not come down from the sky. They are ordinary people remembered, long and well, by many others; they do not appear in miracles, but only happen to be at a crossroads on the day you can hardly hold on, with a single sentence for you — which is why tomorrow is the only day you can meet them.

（设定陈述，一般现在时；「所以只有明天才遇得到」呼应官方宣传语「如果今天看不到神明，也许明天就能遇见」（`00-提案/00:26`）。保留否定「不会显灵」，不构成宗教布道。）

### 2.2 The Everyday（对应中文 §2.2，一段）

> In the everyday life of Qinghe, you will meet people worth stopping for: a word left unsaid, a paper house that will not be taken apart, an old memory kept carefully folded away. By daylight and after dark, the same street will take on different colors for the heart; some things only come into focus when you go very, very close. It is all right if you cannot find the words — the story will not hold it against you, and the way you answer will quietly leave a trace. When you look up again, the town will not be quite the one you arrived in.

（中文已改将来时 + 情感化，英文统一 `will / can / 纯描写`；三处情绪落点逐一对应中文，均未回译任何设计态机制名或功能词。中文原段已撤下的子宣称一个未回译，撤下清单只在 §5.3 登记区列名。依据：03 号 §2.2。）

### 2.3 The Heart（对应中文 §2.3，一段）

> This is a story about small, useless, laughed-at dreams. With the boards her father left behind, Xiaoman builds a little pig a house of paper and calls it a new home; when others say a pig does not deserve a house, she still crouches there every day. The story does not happen to you — you only pass by, crouch down, and listen to the end. You do not raise a fist, and you do not have to win; you simply let it finish what it has to say. Every leap of time takes something from you first, and gives something back.

（中文原段「pigs 不配有房子」的中英混写统一为英文 `a pig does not deserve a house`；「你不挥拳，也不必赢，只是听它把话说完」为原 Features 3 撤下后的情感化落点，未引入任何战斗机制名；「先失去再得到」为剧本既有内容，英译未新增、未强化为系统承诺。依据：03 号 §2.3。）

### 2.4 特色条目列表

见 §3（**4 条**，可直接拆为 Steam 商店页 Features 区块；仅含 `【已落盘】` 证据对应的现在时事实）。

---

## 3. Features（4 条，严格直译）

> 中文 §3 各条下的 `> 游戏内证据【已落盘】` 括注按 03 §6 不随商店页发布，故本文不译；四条标题 + 展开句逐句对应，不改写、不加不减。**2026-11-10 双语改写**：Features 4 展开句按用户裁决与中文 03 号**同步**改为玩家可读表述（去掉工程内部标识），仍逐句一一对应；标题与事实陈述不变，详见该条下的改写记录。

**1. You are not the chosen one.**
The protagonist is only an ordinary young man who works the night shift at a convenience store after returning home; the story belongs to Xiaoman, crouching by the pigpen.

**2. One town, three faces.**
The daylight of the everyday world, the night of the reflected world, the fragment world — each of the three is carried by its own scene, continuing one and the same hand-drawn art language; the same character takes on a different face in a different space.

**3. Crouching down is an answer too.**
In dialogue, silence is not skipping — it makes Xiaoman inch a little closer.

**4. The first chapter is made up of seven chapter steps.**
From the night shift at the convenience store, to dusk at the house of paper, to morning in the fragment world — the seven chapter steps of the first chapter are linked into one complete sequence.

> **双语改写记录（2026-11-10）**：按用户裁决，Features 4 展开句已去掉工程内部标识，改为玩家可读的场景串述，与中文 03 号 §3 Features 4 一一对应；标题 `The first chapter is made up of seven chapter steps` 与 `seven chapter steps` 事实陈述保留。工程证据信息按 §0.1 原则 3 不进入对外文案，已集中登记于 **§5.3 内部登记区**。原「发布前是否改写」待裁项至此已裁并落地。

---

## 4. Suggested Steam Tags（对应中文 §4）

中文 03 号 §4 建议标签表**实际为 9 个**；本文按表格一一对应译出（Steam 标签本身用英文词表，**不需另译**）。

| # | 中 / en | 依据（中文 §4） | 备注 |
|---|---|---|---|
| 1 | 独立 / **Indie** | 1 人 + 多 AI 协作 | 稳妥 |
| 2 | 冒险 / **Adventure** | 生活冒险 RPG 定位 | 稳妥 |
| 3 | 剧情丰富 / **Story Rich** | 五主题 + 完整第 1 章剧本 | 稳妥 |
| 4 | 情感 / **Emotional** | 梦想 / 遗憾 / 希望 | 稳妥 |
| 5 | 2D / **2D** | URP 2D Renderer、2.5D 水彩绘本风 | 稳妥 |
| 6 | 手绘 / **Hand-drawn** | 水彩纸纹、湿痕、手绘规范（`20-美术/02`） | 终稿美术未量产，按方向预留 |
| 7 | 单人 / **Singleplayer** | 单一平台、单人叙事 | 稳妥 |
| 8 | 氛围 / **Atmospheric** | 三层世界、夜晚映界 | 稳妥 |
| 9 | 轻松 / **Relaxing** | 无惩罚性失败（红线 2） | 稳妥 |

**明确排除**（沿用 03 §4，英文标签名）：`Pixel Art`、`Choices Matter`、`Multiple Endings`、`Open World`、`Multiplayer`、`Roguelike`、`Full Controller Support`、`Cloud Saves`。

> **计数差异（已消除，2026-11-10）**：原 03 号 `:109` / `:171` 两处文字写「10 个建议标签」而 §4 表格只有 9 行，属中文版计数笔误；**本批已按裁决把两处统一修正为「9 个建议标签」**，与实际表格一致，**不补第 10 个**（03 §4「不臆造」）。本文标签表一直是 9 个，**未改动**。若上架前确需第 10 个，候选仍为 `Cute` / `Cozy` / `Colorful` / `Casual`（中文版无对应依据，须先补中文依据），按「不轻易删、也不轻易加」原则留作上架前待裁项。

---

## 5. 红线 5 / W5 自检（英译专项）

### 5.1 逐条 Features 与长描述关键句

| 对象 | 红线 5 | W5 | 说明 |
|---|---|---|---|
| Short Description | 通过 | 通过 | 类型 + 情感钩子，无功能承诺、无真实人物、无宗教布道、无高对比画面 |
| §2.1 `Gods here do not come down…` | 通过 | 通过 | 世界观设定 + 明确否定神迹，非布道；人物均虚构 |
| §2.2 `you will meet people worth stopping for` | 通过 | 通过 | 将来时情感化，非承诺 |
| §2.2 `the same street will take on different colors` | 通过 | 通过 | 意象，非「纯黑纯白高对比」，非演出承诺 |
| §2.2 `the story will not hold it against you` | 通过 | 通过 | 无 Game Over / 日记 / 温柔模式 |
| §2.2 `the way you answer will quietly leave a trace` | 通过 | 通过 | 模糊化，无五维 / 数值 / 成长演出 |
| §2.2 `the town will not be quite the one you arrived in` | 通过 | 通过 | 意象，无世界演化系统 |
| §2.3 `You do not raise a fist…` | 通过 | 通过 | 不写「共鸣对决」机制名 |
| §2.3 `Every leap of time takes something…` | 通过 | 通过 | 剧本既有诗意表述，英译未新增、未写成系统 |
| Features 1 / 3 | 通过 | 通过 | 一般现在时已落盘事实（人物表 / 选项节点 / C 段实测） |
| Features 2 | 通过 | 通过 | 四张场景图 + 两 Demo 已落盘；无演出承诺词 |
| Features 4 | 通过 | 通过 | 第一章配置事实，无体验承诺；英文 `is made up of` 已用 `The first chapter` 限定范围。**双语改写后**：展开句为玩家可读场景串述，`seven chapter steps` 事实陈述保留，无工程内部标识、无端到端体验承诺 |
| §4 标签 | 通过 | 通过 | 排除表保持，无无依据标签 |

### 5.2 语言差异是否让哪条 Features 比中文更像承诺

**结论：无 W5 违规，但有 2 处语气固化 + 1 处潜在误读，逐条登记。**

| 位置 | 中文 | 英文 | 判定 |
|---|---|---|---|
| Features 2 | 「同一个角色，在不同空间里**会**显出不同的模样」 | `the same character **takes on** a different face` | 中文「会」是倾向语气，英文一般现在时把它固化为事实陈述，**语气更硬**。但四张场景图已落盘，且 03 §5.2 原则 1 本就要求 Features 只用现在时已实现事实 → **属合规的语气对齐，不是变成承诺** |
| Features 3 | 「它**会**让小满慢慢挪过来一点」 | `it **makes** Xiaoman inch a little closer` | 同上，`makes` 比「会让」确定；有选项节点与童心 +2 的落盘证据 → 合规 |
| Features 4 | 「第一章由七个章节步骤构成」 | `**The first chapter** is made up of seven chapter steps` | 英文 `chapter steps` 有被误读为「全作 7 章」的风险；已用 `The first chapter` 主语限定，且 §0.1 原则 4 白名单登记为第一章配置事实 → **潜在误读点，非承诺，上架前可复核** |
| Features 1 | 「你不是被选中的那个人」 | `You are not the chosen one` | 英文 "the chosen one" 是奇幻套路固定说法，语气略强于中文，但仍是**否定陈述**、非功能承诺 → 无强化 |

> 一般规律：英文商店页 Features 惯用一般现在时，比中文的「会 / 已」更硬。本批因此**统一用一般现在时**收口，四条均有中文版 `【已落盘】` 证据支撑，未出现 `will / can / would / feature / support / include` 等承诺式或营销动词。

### 5.3 数值与 C 档词核查

- **数值白名单**（均为中文原有、允许保留）：`nine-year-old`（§1 人物设定）、`seven chapter steps`（§3 Features 4 标题，第一章配置事实）。`38 nodes` 已随工程内部标识从对外文案移出，仅作内部证据登记（见下）。全文**无**全作章数、总时长、结局数、售价、平台数等规模数值。
- **Features 4 工程证据（内部登记，不随商店页发布；2026-11-10 双语改写后从 Features 正文移入）**：`ch1.asset` 七步序列 `surface_chat → reflectia → fragment → fragment_c_dialogue → fragment_cleared → ending → finale`；C 段对话图 38 节点链已由 mcp Play 走通至 `fragment_cleared`；门禁 G1/G3/G4 全绿（对话图 8、EditMode 31/31、PlayMode 17/17）。对应中文 03 号 §3 证据括注与 §5.2 自检表。
- **C 档子宣称**（水彩交叉淡入 / 心墙 / 回合制 / 次日再来 / 温柔模式 / 日记写入 / 芽到果 / 换模型 / 老人离世 / 打工 / 送礼 / 委托 / 映界导航解谜 / 储蓄罐 / 共用一套地理坐标 / 共鸣对决）：对外文案区（§1 短描述 / §2 三段 / §3 Features / §4 建议标签表）**零命中**，中文对应词亦未回译；完整清单仅在**本节登记区**列名，与 03 号 §5.2 的做法一致。
- **功能承诺词**：`achievements` / `cloud saves` / `controller` / `multiple endings` / `voice acting` / `localization` / `hours of` / `X endings` —— **对外文案区零命中**；仅作为「明确排除项」出现在 §4 排除表与 §5 自检表中，属内部工作稿，不随商店页发布。

---

## 6. 语言版本与后续

| 条目 | 本批 | ja 版 | 备注 |
|---|---|---|---|
| Short Description | **en v0.1** | 待办 | `01-Steam上架与发行Checklist.md:26`：首发 zh-CN，同步 en / ja |
| About This Game §2.1–2.3 | **en v0.1** | 待办 | 日区质量不可妥协（同上行） |
| Features 4 条 | **en v0.1** | 待办 | 严格直译原则同样适用 |
| Tags | 9 个 en 词表 | 不需另译 | Steam 标签用英文词表 |
| 翻译原则 / 证据依据 / 自检 | 中文（内部工作稿） | 待办 | **不建议随商店页发布** |

- **ja 版待办（本批登记、不启动）**：`01` §0 / `01` Checklist `:26` 要求首发同步 ja；本批只做 en，ja 另批。ja 版应复用本文 §0 四条原则 + 时态映射（日语无将来时，需单独定映射规则），并重新过一遍 §5 自检。
- **文档地图已补登（2026-11-10）**：`docs/00-文档地图.md` 70 段已在 04 号之后补登 05 号一行（编号与路径一致）；v0.1 因边界未动的待办至此关闭。
- **落点选择理由（新建 05，不追加为 03 的 §9）**：
  1. **性质不同**：03 是「中文定调 + 游戏内证据括注 + 红线自检 + 待裁清单」的**内部工作稿**（其 §6 明写证据括注/自检「不建议随商店页发布」）；英文版是**对外可发布文案**。混在同一文件会让「哪段能上架、哪段是内部稿」边界模糊。
  2. **语言版本解耦**：03 已 232 行且含 8 节；追加 §9 后 ja 版还要再追加，en/ja 会与中文定调互相耦合。独立文件让 en / ja 各自 review、各自定版、各自演进。
  3. **编号与维护**：70 段 01–04 已占，05 顺号空置；独立文件可单独补登文档地图、单独打版本，03 中文 v0.1 保持「零需再修」的冻结状态不被触碰。
  4. **代价**：需在文档地图补登 05 一行（已登记待办）；两处文案需人工保持同步（本文 §0.1 原则 2 的「一一对应」即为同步契约）。

---

## 7. 版本与边界记录

- **v0.1 en（`本批`，2026-11-10）**：只新建本文一篇。内容 = §0 翻译原则与映射 / §1 短描述（273 字符）/ §2 三段长描述 / §3 Features 4 条严格直译 / §4 标签 9 个 + 排除表 + 计数差异登记 / §5 红线 5 与 W5 自检 / §6 语言版本与落点理由。
- **Features 4 双语改写（2026-11-10）**：与中文 03 号同步，展开句去掉 `ch1.asset` / `fragment_cleared` / `mcp Play` / 38 节点等工程内部标识，改为玩家可读表述；标题与 `seven chapter steps` 事实陈述保留；证据信息移入 §5.3 内部登记；§4 计数差异登记更新为「已消除」（中文 03 号两处 10→9，本文标签表 9 个**未改动**）；文档地图 05 号已补登。仅改本文与 03 号 / 文档地图三份文档，零代码 / 资产 / 场景 / 生成器 / 测试改动，`.github/` 零 diff；ja 版未启动。
- **v0.1 新建批未改**：`03-Steam商店页文案框架.md`（一个字未动）、`AGENTS.md`、文档地图、核心设计文档、`00-提案/00`、代码 / 资产 / 场景 / 生成器 / 测试、`.github/` 与 `workflows-disabled/`（零 diff）。（2026-11-10 双语改写批已按裁决改动 03 号与文档地图，见上方记录；两批边界互不覆盖。）
- **未启动**：ja 版文案、第一章剧本自检、技术债、测试增强、选项 2 增强、b17→C 段桥接。
- **不发布动作**：未生成图片、未选底稿、未填 Steamworks、未定价；本文为草案，待 review。
- 文档格式：worktree CRLF、索引 LF、无 BOM（沿用 `docs/00-项目规则规范.md`）。
