# B-G1 补证索引 — 测试 B-G1-02

- 测试编号：B-G1-02（阶段 B / B-G1 第②项：强匹配 + 真实基线方法失败共存）
- 性质：独立于 B-G2 历史归档的 B-G1 补充证据；**不是**原 B-G2 历史证据的一部分。
- 执行日期：2026-11-21
- 原始来源：受控临时测试设施 `guard-c1c3-test-20261119`（Temp 下 `b_g1_02_test.py`、`b_g1_02-results.json` 与 `fixcases/b_g1_02/` 合成夹具），以原始字节复制归档，未重写任何判定。

## 原始与归档 SHA256（一致）
| 文件 | SHA256 |
|---|---|
| b_g1_02_test.py | 59185ad787a91b7c0ae8a1051175788853c7f27f3a61b4b85219561963d0d97a |
| b_g1_02-results.json | 3b55c749be8f9315cea9c579f754b6d1e1d46827ad93abc0bde2a5d3afede101 |

## 六项验收断言（原始 JSON 直接证据，全部 PASS）
1. C1_verdict_confirmed_copy = true
2. C2_risk_P1 = true
3. C3_real_baseline_fail_recorded_injected_false = true
4. C4_degraded_baselines_reflect = true（degradedBaselines=1）
5. C5_incomplete_status_propagated_partial = true（scanStatus=partial）
6. C6_strong_match_evidence = true（matchType=sha256-identical）

- overall = PASS；inject_env_used = false（无注入环境变量，失败为真实失败）。
- 真实失败登记：normHash 与 paragraphHashes 两条，scope=baseline、injected=false、objectPath=AGENTS.md。

## 测试限制
- 扫描器在该合成夹具上无法取得有效 Git 元数据，scanErrors 记录 `git-info-unavailable`；Git 七态信息仅作辅助证据，不参与任何判定。此为环境限制，不影响六项断言。

## 剩余事项
- B-G1 第①项（强匹配 + 真实目标方法失败）与第③项（真实目标失败统计语义）：TECHNICALLY_BLOCKED，未补证、未结案。
- 93/93 维持「有条件通过」；扫描器仍为 1.1-fix / VERSION_PENDING；WorkBuddy 冻结；F-03 未关闭；阶段 B 未整体关闭。
- 本归档不改变上述任何状态，也不扩大第②项测试结论。

## 本机绝对路径例外登记
- 原始 JSON 内 `fixture_path` / `repoPath` / scanError.target 含受控 Temp 目录的本机绝对路径（含 Windows 用户名）。此为测试夹具路径常量，不含真实凭证、邮箱或 GitHub 账户信息。
- 依原样保留要求未改写；与 B-G2 归档"历史绝对路径例外"处理一致，**仓库公开前须逐文件隐私审查**。
