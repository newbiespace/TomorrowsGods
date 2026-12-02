# 排除清单（TG-DEV 历史测试证据）

以下文件不进入公共归档，理由：

- `TG-DEV-13/logs/build2.log`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `TG-DEV-15/edit_main_full.log`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `TG-DEV-16/logs/edit_main_after_merge.log`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `TG-DEV-19/logs/build_no_skinconfig_retry.log`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `TG-DEV-19/logs/compile_pr_candidate.log`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `TG-DEV-20/logs/Library_Bee_tundra.log.json`：Unity 构建噪音日志，含授权会话、OS/内存/编译器系统配置、内网 IP、机器名；属可再生重复构建日志，非测试结论证据，且含不宜入库的系统/网络信息。
- `MANIFEST.sha256`（原始归档）：由本公共副本的新 MANIFEST 替代（覆盖脱敏后文件集）。

原始归档 176 文件，排除 6 个构建日志 + 1 个原 MANIFEST，其余 169 文件进入公共副本。
