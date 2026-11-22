# TG-CH01-L10N-29｜全局 UI Key 规范与七项内容审批纪要（待签署）

> **本文件为待签署审批意见整理稿，不构成正式规范、正典裁决或工程实施授权。所有正式决定均保持 PENDING，直到具有相应权限的实际负责人完成签署。**

> 本纪要依据已提交的审批草案整理，四组拟议意见与草案及前序专业核对一致。本轮仅落盘纪要，不填写审批人、签署日期或最终批准结果，不启动任何实施批次。

---

## 依据与基线

- 项目：TomorrowsGods / 第一章本地化。
- 权威依据：`deliverables/ch01-localization/GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md`。
- 依据版本（提交）：`932a2da777247e83febce14c9668e1be93239f6d`。
- 仓库基线：`main` / HEAD `932a2da777247e83febce14c9668e1be93239f6d` / 暂存区空 / 本地 `origin/main...main = 0 3`（仅为本地跟踪引用快照，不代表已验证 GitHub 服务器状态）。

---

## 决策一：全局 UI Key 规范

**拟议意见：接受有限范围的规范补充。**

仅涉及：
- 系统级与章节级 UI Key 的归属。
- 五类 Toast 语义。
- 动态参数与多语言兼容。
- 逻辑 NPC ID 与显示名称分离。
- 既有稳定 Key 的兼容原则。

明确排除：
- 自动创建示例 Key。
- 新增 String Table 条目。
- 修改 `L.Get` 签名。
- 重命名 `UI_CH1_TOAST_CODEX_UNLOCK_PREFIX`。
- 修改现有 Codex Toast 运行时行为。

**建议职责：** 本地化负责人主责，系统设计负责人会签。

**正式状态：** `PENDING_SIGNATURE`

---

## 决策二：两条 Codex Toast

**涉及：**
- `UI_CH1_TOAST_CODEX_XIAOMAN_SURFACE`
- `UI_CH1_TOAST_CODEX_GAIN`

**拟议意见：有条件归档为历史设计候选。**

条件：
- 保留历史来源和原始文本。
- 明确原固定文案没有逐字实现。
- 通用 Codex 解锁机制只视为功能覆盖。
- 不新增重复 Key。
- 不更改现有运行时行为。

**建议职责：** 内容负责人、系统设计负责人、本地化负责人。

**正式状态：** `PENDING_SIGNATURE`

---

## 决策三：关系解锁 Toast

**涉及：** `UI_CH1_TOAST_RELATION_UNLOCK`

**拟议意见：延期。**

重新启动条件：
- 关系反馈功能需求确认。
- 存在真实运行时调用点。
- 显示文本与参数规则经审批。

延期期间不新增 Key、不修改 `ToastUI`。

**建议职责：** 系统设计负责人主责，内容及本地化负责人参与。

**正式状态：** `PENDING_SIGNATURE`

---

## 决策四：四条 UI/NARR

**涉及：**
- `UI_CH1_HINT_CLUE`
- `UI_CH1_HINT_ANOMALY`
- `UI_CH1_HINT_FRAGMENT_ENTRY`
- `UI_CH1_DIARY_LAOZHOU`

**拟议意见：暂不实施，全部保持 `CANON_PENDING`。**

后续内容负责人逐条确认：
1. 是否需要独立 UI 表现层。
2. 正式中文内容。
3. 对应剧情节点或数据字段。
4. 是否与现有 NARR 文本属于不同表达。

老周日记必须额外确认具体 `diaryNote` 正典版本。

**建议职责：** 内容负责人主责，系统设计及本地化负责人参与。

**正式状态：** `PENDING_SIGNATURE`

---

## 签署记录

| DecisionId | DecisionScope | ProposedDecision | FormalDecision | DecisionOwnerRole | ActualApprover | DecisionDate | EvidenceReference | SignatureReference | ImplementationAuthorization |
|---|---|---|---|---|---|---|---|---|---|
| DEC-01 | 全局 UI Key 规范 | 接受有限范围的规范补充 | PENDING | 本地化负责人主责，系统设计负责人会签 | 待填写 | 待填写 | `GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md` §3–§5 / 提交 `932a2da` | 待填写 | NOT_AUTHORIZED |
| DEC-02 | 两条 Codex Toast 候选归档 | 有条件归档为历史设计候选 | PENDING | 内容负责人、系统设计负责人、本地化负责人 | 待填写 | 待填写 | `GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md` §6.1 / 提交 `932a2da` | 待填写 | NOT_AUTHORIZED |
| DEC-03 | 关系解锁 Toast | 延期 | PENDING | 系统设计负责人主责，内容及本地化负责人参与 | 待填写 | 待填写 | `GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md` §6.2 / 提交 `932a2da` | 待填写 | NOT_AUTHORIZED |
| DEC-04 | 四条 UI/NARR 候选 | 暂不实施，保持 `CANON_PENDING` | PENDING | 内容负责人主责，系统设计及本地化负责人参与 | 待填写 | 待填写 | `GLOBAL_UI_KEY_POLICY_APPROVAL_DRAFT.md` §6.3 / 提交 `932a2da` | 待填写 | NOT_AUTHORIZED |

签署前全部 `FormalDecision` 保持 `PENDING`，`ImplementationAuthorization` 为 `NOT_AUTHORIZED`；不得将 `ProposedDecision` 视为已批准的 `FormalDecision`。本纪要不含具体审批人姓名、签署日期或签名。

---

## 实施门槛

- **Batch A：** 正式批准规范后，另行授权补充现行本地化规范。
- **Batch B：** 正式批准归档后，另行授权更新设计候选状态，不删除历史源表行。
- **Batch C：** 逐项确认正典文案、表现层和实际调用点后，另行授权实施必要本地化接入。

未签署事项不得启动实施。本纪要落盘本身不触发任何 Batch。

---

## 明确未变更

本轮未修改审批草案、正式规范、本地化源表、冲突记录、定稿剧本、Game String Table 或任何 Unity 代码 / 资产 / 测试；未新增本地化 Key；未执行 Unity 编译 / EditMode / PlayMode / GUI 检查；未执行任何 Git 写操作或远程访问；未读取、创建或更新 AI 私有记忆。两份受保护文件哈希未变、仍未提交。

**最终状态：L10N_APPROVAL_MINUTES_PENDING_READY**
