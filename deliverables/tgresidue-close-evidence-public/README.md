# TG-RESIDUE-CLOSE-01 历史残留目录证据归档（脱敏公共副本）

本目录保存两个精确历史残留目录在安全回收前的**独有证据**。原始目录在证据完成公共持久化与恢复校验前未被删除；本归档不覆盖或修改 TG-MAINT-02 已封存的 `tgdev-history-evidence-public`。

## 基线
- 对应 main SHA：`8f7adc0856936b2945a8b5dd130f45ce84f91ce4`
- 归档日期：2026-12-03
- 来源目录（脱敏后）：`<TEST_ROOT>`（TG-ACCEPT-01 失败隔离工程）、`<RESIDUE_ROOT>`（DEV05 单文件日志残留）
- 覆盖任务：TG-ACCEPT-01、TG-RESIDUE-AUDIT-01、TG-RESIDUE-CLOSE-01

## 内容
- `TG-ACCEPT-01/`：2 份隔离工程独有脚本、5 份构建日志、2 份人工验收文档、1 份阻断报告、身份与源码版本信息。
- `DEV05-RESIDUE/`：唯一一份历史编译失败日志。
- `TRACEABILITY.md` / `FILE_LIST.md`：来源映射与独立文件清单。
- `REDACTION.md` / `EXCLUSION.md`：脱敏规则与排除范围。
- `MANIFEST.sha256`：覆盖本目录内全部相对路径文件的 SHA256（不含 MANIFEST 自身）。

## 状态
本归档仅为证据公共持久化，不构成新功能开发、新一轮审计或正式美术制作授权。
