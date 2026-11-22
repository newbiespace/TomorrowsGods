# TG-CH01-L10N-29｜全局 UI Key 规范与七项内容审批纪要（待签署）

> **本文件为审批纪要。四组正式决定已由审批人 Nook 本人明确提供并记录（`FORMAL_DECISIONS_RECORDED`）；独立签署凭据尚未提供（`SIGNATURE_EVIDENCE_PENDING`）；任何工程实施均未被授权（`IMPLEMENTATION_NOT_AUTHORIZED`）。本文件不构成正式规范、正典裁决或工程实施授权。**

> 本纪要依据已提交的审批草案整理，四组拟议意见与草案及前序专业核对一致。四组正式决定、审批人、权限、日期与审批依据均由 Nook 本人在对话中明确提供，据此更新签署记录；审批依据名称为「ChatGPT裁决」，当前未附带可单独核验的签署文件、电子签名或聊天记录永久链接。仍不启动任何实施批次。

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

**正式状态：** `APPROVED_WITH_CONDITIONS`

**正式决定：** 有条件批准全局 UI Key 命名规则补充；批准范围与排除项以本组上述条目为准。审批人 Nook，日期 2026-11-23，依据「ChatGPT裁决」。`ImplementationAuthorization = NOT_AUTHORIZED`，不得启动 Batch A。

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

**正式状态：** `APPROVED_WITH_CONDITIONS`

**正式决定：** 有条件批准将两条 Codex Toast 候选归档为历史设计候选。条件：保留原始中文及历史来源；明确原固定文案未逐字实现；通用 Codex Toast 仅代表功能覆盖、不代表原文案完全等价；不新增重复 Key；不改变现有运行时行为。审批人 Nook，日期 2026-11-23，依据「ChatGPT裁决」。`ImplementationAuthorization = NOT_AUTHORIZED`，不得启动 Batch B，不得修改 `LocalizationSource.csv` 或删除候选行。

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

**正式状态：** `DEFERRED`

**正式决定：** 关系解锁 Toast 延期。重新启动条件：关系反馈功能需求确认；存在真实运行时调用点；显示文本与动态参数规则明确。当前不得新增 Key，不得修改 `ToastUI`。审批人 Nook，日期 2026-11-23，依据「ChatGPT裁决」。`ImplementationAuthorization = NOT_AUTHORIZED`。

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

**正式状态：** `APPROVED_WITH_CONDITIONS`

**正式决定：** 批准四条 UI/NARR 候选「暂不实施」的处置方式。此批准只针对暂不实施本身，不代表相关正典文案、剧情节点、NARR 映射或表现层已经获批；四条全部继续保持 `CANON_PENDING`；老周日记仍需对具体 `diaryNote` 版本作出独立正典裁决；不得修改 `LocalizationSource.csv`、`DialogueGraph`、`diaryNote`、存档数据或 String Table。审批人 Nook，日期 2026-11-23，依据「ChatGPT裁决」。`ImplementationAuthorization = NOT_AUTHORIZED`，不得启动 Batch C。

---

## 签署记录

| DecisionId | DecisionScope | ProposedDecision | FormalDecision | DecisionOwnerRole | ActualApprover | DecisionDate | EvidenceReference | SignatureReference | ImplementationAuthorization |
|---|---|---|---|---|---|---|---|---|---|
| D1 | 全局 UI Key 规范 | 接受有限范围的规范补充 | APPROVED_WITH_CONDITIONS | 项目负责人；拥有规范、内容与系统设计的最终审批权限 | Nook | 2026-11-23 | ChatGPT裁决 | 待补充／未提供 | NOT_AUTHORIZED |
| D2 | 两条 Codex Toast 候选归档 | 有条件归档为历史设计候选 | APPROVED_WITH_CONDITIONS | 项目负责人；拥有规范、内容与系统设计的最终审批权限 | Nook | 2026-11-23 | ChatGPT裁决 | 待补充／未提供 | NOT_AUTHORIZED |
| D3 | 关系解锁 Toast | 延期 | DEFERRED | 项目负责人；拥有规范、内容与系统设计的最终审批权限 | Nook | 2026-11-23 | ChatGPT裁决 | 待补充／未提供 | NOT_AUTHORIZED |
| D4 | 四条 UI/NARR 候选 | 暂不实施，保持 `CANON_PENDING` | APPROVED_WITH_CONDITIONS | 项目负责人；拥有规范、内容与系统设计的最终审批权限 | Nook | 2026-11-23 | ChatGPT裁决 | 待补充／未提供 | NOT_AUTHORIZED |

四组 `FormalDecision` 由审批人 Nook 本人在对话中明确提供并记录（D1/D2/D4 = `APPROVED_WITH_CONDITIONS`，D3 = `DEFERRED`）；`DecisionOwnerRole` 为「项目负责人；拥有规范、内容与系统设计的最终审批权限」。**审批人是 Nook，审批依据名称是「ChatGPT裁决」，实际决定是 Nook 本人作出的四组决定；不得写成「ChatGPT 作为审批人批准」。** 未声称已独立验证项目审批系统或电子签名。独立签署凭据当前未提供：`SignatureReference = 待补充／未提供`，当前未附带可单独核验的签署文件、电子签名或聊天记录永久链接，未伪造或猜测聊天 ID、URL、文件编号或签名。四组 `ImplementationAuthorization` 均为 `NOT_AUTHORIZED`，决定已记录不等于工程实施已获授权。

---

## 实施门槛

- **Batch A：** 正式批准规范后，另行授权补充现行本地化规范。
- **Batch B：** 正式批准归档后，另行授权更新设计候选状态，不删除历史源表行。
- **Batch C：** 逐项确认正典文案、表现层和实际调用点后，另行授权实施必要本地化接入。

Batch A / B / C 当前全部未启动。虽四组正式决定已记录，但 `ImplementationAuthorization` 均为 `NOT_AUTHORIZED`，且独立签署凭据未提供（`SIGNATURE_EVIDENCE_PENDING`）；各 Batch 仍须在独立工程实施授权下达后方可启动。本纪要更新本身不触发任何 Batch。

---

## 明确未变更

本轮仅在纪要文件内更新四组正式决定、审批人信息及必要说明；未修改审批草案、正式规范、本地化源表、冲突记录、定稿剧本、Game String Table 或任何 Unity 代码 / 资产 / 测试；未新增本地化 Key；未执行 Unity 编译 / EditMode / PlayMode / GUI 检查；未执行任何 Git 写操作或远程访问；未读取、创建或更新 AI 私有记忆。文件名保持不变，未重命名或迁移引用。两份受保护文件哈希未变、仍未提交。

纪要状态：`FORMAL_DECISIONS_RECORDED` / `SIGNATURE_EVIDENCE_PENDING` / `IMPLEMENTATION_NOT_AUTHORIZED`。

**最终状态：L10N_NOOK_DECISIONS_RECORDED_SIGNATURE_EVIDENCE_PENDING**
