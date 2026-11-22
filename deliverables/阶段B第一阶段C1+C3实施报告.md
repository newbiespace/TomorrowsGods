# 阶段 B 第一阶段 C1+C3 实施报告

- 报告时间：2026-11-19
- 执行分支：`chore/unified-public-memory-governance`（沿用，未新建/切换）
- 状态：C1、C3 实施完成；全部测试通过；**未提交、未推送、未创建 Tag**，等待用户评审
- 范围边界：仅 C1 + C3；未实施 C2/C4/C5；未改第一类提前返回逻辑；未碰并行美术文件
- 唯一代码改动文件：`tools/guard-public-memory-readonly.ps1`（未跟踪文件；相对仓库外备份 +266 / -68 行）

---

## 1. 授权依据与确认单口径

- 用户指令「继续执行阶段 B 第一阶段 C1+C3 实施」已明确授权：执行前检查与仓库外备份均已通过，禁止重新方案审查、禁止扩大范围。
- 用户提供的「修订项目宪法」分享链接正文仅返回标题（动态空壳页），不含 C1/C3 确认内容；历史会话/公共记忆/临时夹具检索亦无独立确认单文档。故**以用户本轮指令所列的 C1 六点 + C3 八点作为唯一权威确认单**执行，未另行引入口径。
- 唯一事实来源遵循 `AGENTS.md` §1：未创建/写入任何 AI 私有记忆；本报告写入公共 `deliverables/`。

## 2. 实际修改的文件与函数

唯一修改文件：`tools/guard-public-memory-readonly.ps1`

| 位置 | 函数/区块 | 变更摘要 |
|---|---|---|
| 顶部统计 `$stats` | — | 新增 `copyMethodFailures`、`copyVerdicts`（confirmedCopy/noMatchComplete/indeterminate/notEvaluated） |
| 全局标志 | `Test-CopyMethodInjected`、`Register-ActualCopyDegradation`、`$script:actualCopyDegraded` | C3 区分"实际降级"与"测试注入"，集中管理注入识别（不新增环境变量钩子） |
| 规则表 | `$infoGateSuggestion` | C1-5 统一 INFO 门禁表述常量 |
| 哈希函数 | `New-MethodState`、`Get-Sha256`、`Get-NormHash`、`Get-ParaHashes` | C3：返回结构化状态对象（ok/failed/not-applicable，附 injected 标记）；仅实际失败置全局降级标志 |
| 基线构建 | `Add-Baseline` | C3：每个公共基线各自记录三方法状态；基线解码失败记入降级并传播 |
| 副本检测 | `New-NotEvaluatedCopyEval`、`Test-PublicCopy`（重写） | C3：三方法独立比较、逐基线逐方法记录、四态判定 |
| 单文件判定 | `Judge-File` | C1：元描述仅进 basis、hasKnowledge 去抵消项；C3：indeterminate→P2、四态统计、copyEvaluation 入 Extra、保留既有字段别名 |
| 扫描收尾 | 主流程、`$summaryLine` | C3-7：实际降级传播 `scanStatus=partial`；summary 增列方法失败与四态计数 |

## 3. 关键代码变更

### C1（六点，全部落地）
1. **hasKnowledge 判定**：由 `state=full && knowledgeHits≥2 && (-not $isRuleDefText)` 改为 `state=full && knowledgeHits≥2`，删除元描述抵消项。
2. **删除元描述抵消逻辑**：`$isRuleDefText` 变量与所有代码引用清零（仅保留一处说明性注释）。
3. **阈值不变**：普通文件 `$minKnowledgeHits=2`、业务文档阈值 4（`if ($isBusinessDoc){4}`）各保持 1 处，未改。
4. **元描述只进 basis**：`metaRuleHits>0` 时向 basis 追加"仅记录，不抵消知识证据、不参与风险判定"，不进入任何风险分支。
5. **统一 INFO 门禁表述**：新增 `$infoGateSuggestion`，替换 8 处 INFO 分支 suggestion；第一类提前返回分支的措辞按确认单第 6 点保持不变。
6. **第一类提前返回逻辑保持不变**：`Judge-File` 中 `if ($firstClassHit){...return}` 分支结构未改（C1-7 验证）。

### C3（八点，全部落地）
1. **三方法结构化状态**：`New-MethodState` 统一构造 `{method,state,value,error,injected}`，state ∈ `ok`/`failed`/`not-applicable`。
2. **目标与基线分别记录**：目标侧 `targetMethods` + `methods`；每个基线在 `Add-Baseline` 中各自记录 `methods`，比较结果写入 `comparisons[]`（逐基线 × 逐方法）。
3. **三方法独立执行**：`Get-Sha256/NormHash/ParaHashes` 各自 try/catch，任一失败不阻断其余；基线构建亦逐方法独立。
4. **逐目标/逐基线/逐方法比较**：`comparisons[]` 每项含 `baseline` + `methods{sha256,normHash,paragraphHashes}`，取值为 match/no-match/failed/not-applicable/not-evaluated。
5. **四态判定**：`confirmed-copy`（强匹配）/ `no-match-complete`（有可比基线 + 适用方法完成 + 无失败降级）/ `indeterminate`（方法失败或基线降级）/ `not-evaluated`（无正文或无基线）。判定优先级：confirmed > not-evaluated(无基线) > indeterminate > no-match-complete。
6. **indeterminate → P2**：即使其他分支判 INFO，indeterminate 也被提升为 P2，`reason` 前缀 `copy-verdict-indeterminate`。
7. **实际降级传播 partial**：`$script:actualCopyDegraded` 在方法真实失败/基线解码失败时置位，扫描收尾调用 `Set-ScanStatus 'partial'`；**测试注入的失败不置位**（保持既有 H04 语义）。
8. **扩展 JSON 并保留既有字段**：finding 新增 `copyEvaluation`（verdict/risk/reason + 三方法状态 + comparisons + 匹配别名）；stats 新增 2 字段；顶层既有字段零丢失（见 §5 JSON 兼容性）。

### 重点检查项对照
- **SHA256 失败不静默转不匹配**：`Get-Sha256` 失败返回 `state=failed`，比较项写 `failed` 而非 `no-match`（C3-12/C3-14）。
- **基线降级传播至受影响目标**：基线三方法任一 failed → `degradedBaselines++` → 目标 `indeterminate`（C3-12/C3-13）。
- **已确认副本不被其他方法失败清除**：四态优先级中 confirmed 最高；SHA 相同 + norm/para 注入失败仍判 confirmed-copy/P1（C3-14、COMBO-1）。
- **no-match-complete 门槛**：要求有可比基线 + 至少一个方法可用 + 零失败零降级，否则不得判该态（C3-15）。

## 4. 测试结果

| 阶段 | 用例 | 结果 |
|---|---|---|
| C1 | C1-1..C1-7（7） | 7/7 PASS |
| C3 | C3-1..C3-20 + COMBO-1/2（22） | 22/22 PASS |
| 原有回归 | T01–T20（21 断言） | 21/21 PASS |
| 原有回归 | F01–F07/G01–G08/H01–H04/I01–I03（22 断言） | 22/22 PASS |
| 新增修正测试 U/J/DEDUP/E1/BA/COV | 21 | 21/21 PASS |
| **合计** | **93** | **93/93 PASS，failed=0** |

- 测试期间有 2 次用例设计/构造修正（非降低断言）：
  - C1-6 初版断言把第一类文件也纳入"统一表述"，与确认单第 6 点冲突 → 改为"非第一类统一 + 第一类保持原样"的更强断言。
  - C3 首轮 4 项失败：2 项为夹具构造错误（逗号间插空格不满足规范化规则、`\xff\xfe` 被当 UTF-16LE BOM），1 项为真实逻辑缺陷（无基线时 not-evaluated 应优先于注入失败的 indeterminate），均已修正后全过。
- 测试注入全部隔离在仓库外（`C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119`），**未向生产脚本引入任何新的测试专用环境变量钩子**；C3 注入仅沿用 B-13 遗留、43 项回归依赖的 `GUARD_TEST_INJECT_HASH_FAIL`。
- 格式检查：PowerShell 5.1 语法 `SYNTAX_OK`；UTF-8 BOM=True；CRLF=1163，裸 LF=0。

## 5. JSON 兼容性

对同一夹具运行"修改前备份脚本"与"当前脚本"对比字段集合：

| 层级 | 丢失字段 | 新增字段 |
|---|---|---|
| 顶层 | 无 | 无 |
| stats | 无 | `copyMethodFailures`、`copyVerdicts` |
| finding | 无 | `copyEvaluation` |

结论：既有字段零丢失，仅在原字段基础上增量扩展，`PASS=true`。

## 6. 真实仓库只读扫描结果

- 方式：对当前仓库运行 `-Json`，受控参数 `-MaxExecutionTimeSec 120 -MaxFileCount 20000 -MaxDepth 6`，输出 JSON 存仓库外。
- 摘要：`SUMMARY: scan=partial P0=0 P1=0 P2=4 INFO=655 | files=659 full=553 meta=105 notscanned=1 unparseable=1 oversize=36 overDepthDirs=7 excludedDirs=4 errors=1 degraded=0 methodFailures=0 verdicts[confirmed=0 nomatch=528 indet=0 notEval=106] unscannedRanges=14 | elapsed=7.94s`
- `scanStatus=partial`，reason 为"排除目录 unity-project/Logs 轻量检测达到 200 文件上限"，与既有行为一致；非 C3 降级所致（`copyDetectionDegraded=0`、`copyMethodFailures=0` 证实真实扫描无方法失败）。
- 四态统计：confirmedCopy=0、noMatchComplete=528、indeterminate=0、notEvaluated=106；finding 级分布 no-match-complete 528 / not-evaluated 106 / 无评估 25（第一类与排除目录候选）。
- P2 共 4 项：
  - `deliverables/阶段B只读扫描器缺陷修正报告.md`（long-term-context-markers，verdict=no-match-complete）
  - `docs/60-执行/17-阶段B公共记忆只读扫描器设计.md`（同上）
  - `tools/guard-public-memory-readonly.ps1`（同上）
  - `docs/20-美术/明日神明-美术方向板.miora`（unparseable，verdict=not-evaluated，既有项）
- **P2 由上一轮 2 升至 4 属 C1 预期效果**：前三个"规则元描述"文件此前靠 `isRuleDefText` 抵消知识证据判 INFO，C1 删除抵消后按知识特征判 P2，正是"元描述不能抵消知识证据"的落地体现；非回归缺陷。
- 只读性：`gitOptionalLocksRestored=True`；扫描前后 Git 工作区状态一致（见 §7）；扫描器未写/删/改任何被扫描文件，退出码 0。

## 7. Git 工作区变化

执行前后 `git status --short` 完全一致：

```
 M AGENTS.md
 M BACKLOG.md
 M CHANGELOG.md
 M docs/20-美术/07-第一批美术产出交接卡.md
 M memory/2026-11-19.md
?? deliverables/
?? docs/20-美术/M1-Gate/04-M1评审操作清单.md
?? docs/60-执行/17-阶段B公共记忆只读扫描器设计.md
?? tools/guard-public-memory-readonly.ps1
```

- 本轮仅改 `tools/guard-public-memory-readonly.ps1`（未跟踪）；其余 5 个已修改文件为前序轮次遗留，本轮未触碰。
- 未提交、未推送、未创建 Tag、未删除备份。

## 8. 备份完整性

- 仓库外备份：`C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1`
- 修改前 SHA256：`7702392d77a95e80c371f3e73693e7ac5bdf8b97ffebd38644a7c5977dcecaa3`（与执行前记录一致，未被改动）
- 修改后 SHA256：`b571c5927de7b71f3f17a0de74f189c4976400ae2575c725c51e8730f59708cc`
- 两者 DIFFERENT，证明修改已落地而备份完整保留，可随时回退。

## 9. 未解决问题与剩余风险

1. **规则版本号未更新**：`$RuleVersion` 仍为 `guard-public-memory-readonly/1.1-fix`。C1+C3 属实质规则变更，按惯例宜升版（如 `1.2-c1c3`）；但确认单未列此项，本轮为"不扩大范围"未改，留待用户裁决。
2. **"实际降级 vs 测试注入"的语义分流**：为使 43 项回归中 H04（断言注入降级不改变 scanStatus）与新 C3-7（实际降级必须 partial）并存，二者被区分处理。该区分是合理工程折中，但属本轮设计判断，提请评审确认。
3. **真实仓库 partial 非完整审计**：受 MaxFileCount/MaxDepth 与排除目录轻量上限约束，14 个未扫描范围 + 106 个盲区 + 1 个错误（.miora 无法解析）如实记录，未自动判安全；本次为定向验证，非完整安全审计。
4. **规则元描述文件判 P2**：C1 后扫描器脚本/设计文档/缺陷修正报告自身均判 P2（见 §6）。这是确认单要求的直接后果；如不希望这些文件出现在 P2 清单，需另行裁决（例如引入独立的"治理规则文件"分类），但那超出本轮范围。
5. **未修改公共治理文件**：CHANGELOG/BACKLOG/AGENTS/memory 均未改（停止条件 + §4.1 并发保护）；如需登记本次变更到公共记录，须用户授权的执行轮处理。

## 10. 红线自检

- 五条设计红线：本轮为工具脚本改造，无触碰。
- C# 编译：本轮无 .cs 改动，不涉及。
- 文档/脚本格式：目标脚本 CRLF + BOM、PS5.1 语法通过。
- 资产删除：无。
- 私有记忆：未创建/写入；公共治理文件未改；未提交/推送/Tag。

---

**结论**：C1 六点、C3 八点按确认单全部实现；93 项测试断言全过；JSON 既有字段零丢失；真实仓库扫描结果与治理事实一致。按停止条件，本轮到此为止，等待用户评审。
