# 源码版本与构建身份信息（TG-ACCEPT-01）

- 正式 main / origin/main：`8f7adc0856936b2945a8b5dd130f45ce84f91ce4`
- Unity 版本：`6000.3.13f1`（来自构建日志）
- 隔离身份：`TGACCEPT01Manual` / `AcceptancePlayer`
- 隔离 persistentDataPath：`<ISOLATED_PERSISTENT_ROOT>`
- 预期 Player 路径：`<TEST_ROOT>/Build/Windows/TGAccept01Player.exe`（实际未生成）
- 构建结果：5 次尝试均失败，未产生 `build_identity.json`；`BUILD_IDENTITY_EXPECTED.json` 仅记录脚本常量，非 Unity 产物。

## 源码一致性（规范化 CRLF→LF 后）
- 排除项：`ProjectSettings/ProjectSettings.asset`、2 份隔离独有脚本。
- 隔离工作树 vs 正式工作树：`a80efe603a6f35b0fcdd39f1f5bf856b519f6dec2a98523cdd5b53b7b71b7c60`，739 文件，**完全一致**。
- main HEAD 树：`64e69f030b517aa5da213c95b92fbef5d39ac9d8927ee9dc87947f0744a1d235`，676 文件；差异来自正式工作树中未被 git 跟踪的受保护 Addressables、Screenshots 与 InitTestScene。
- `ProjectSettings/ProjectSettings.asset` 唯一有意差异：companyName / productName 改为上述隔离身份。

## 受保护文件副本
- `Assets/AddressableAssetsData/ProfileDataSourceSettings.asset`：正式 = 隔离 = `f8de3d32f69bdd89cd640986e03089048c2254d92b7067f6d649e084d360fdfb`（一致：True）
- `Assets/AddressableAssetsData/ProfileDataSourceSettings.asset.meta`：正式 = 隔离 = `21c5f180a6d39a31ec8747ea9fb14b7a0245aeef9213ededc4565cecddc12f30`（一致：True）

## TG-ART 门禁
- 正式：`PreEntryCancellationRuntimeVerified = false` → True
- 隔离副本：同常量为 false → True

## 独有脚本原始 SHA256
- `TGAccept01Build.cs`：`ab4c11ba2795da1367c2d2b24bce999861ffb81458724591e0a72489621f1520`
- `TGAccept01IdentityProbe.cs`：`3978bdb88d4ea21c0f69b65a8458dbb65af67c5bfa37832cdd434688952ff1f0`
