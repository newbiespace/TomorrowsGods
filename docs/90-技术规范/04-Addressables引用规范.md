<!--
  CRLF 声明：本文件统一使用 Windows 标准 CRLF（\r\n）换行符。
  目的：保证 Git 版本控制 diff 稳定、CI 解析一致。
  请勿在编辑器中将其转换为 LF（Unix 换行）。
-->

# 05 · Addressables 引用规范

> 文档归属：90-技术规范｜关联：03-扩展性架构审计与Mod底线、16-Unity技术栈方案
> 维护人：技术总监｜状态：强制规范，T-01 起生效

## 1. 为什么必须按 address（字符串键）引用

加载 `DialogueGraph` / `NpcRecord` 等资产时，**唯一允许的引用方式是字符串 address，严禁依赖 Unity 内部 GUID 或工程相对路径**。

- GUID 是 Unity 内部实现细节，资源移动、重导入、合并冲突都会改变它；Mod 作者与协作方无法预知，主工程一旦重构即断链。
- 字符串 address 可约定稳定命名空间，使 Mod / 多语言包 / 热更内容与主工程解耦。
- 存档中只持久化 address 字符串，天然满足 19-任务规格要求的"Schema 向后兼容"。

## 2. 地址命名规范

统一格式（小写，下划线分隔，分层）：

```
game/<系统>/<实体>/<id>
```

示例：

```
game/dialogue/ch1_intro          // 章节对话图
game/npc/lin_qing               // NPC 静态记录
game/loc/jp/ui_common           // 本地化资产（按 Locale）
mod.<author>/npc/custom_001     // Mod 命名空间，强制前缀
```

- 主工程地址前缀固定为 `game/`；Mod 地址**强制** `mod.<author>/` 前缀，加载时按前缀去重。
- address 一经发布即不可更改语义（如确需变更，保留旧地址作别名转发）。

## 3. API 规范用法

### 3.1 正确：按字符串 key 加载

```csharp
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

// 按 address 字符串键加载 DialogueGraph
public AsyncOperationHandle<DialogueGraph> LoadDialogue(string address)
{
    // address 为字符串常量或配置，绝不来自 GUID
    return Addressables.LoadAssetAsync<DialogueGraph>(address);
}

// 使用时
AsyncOperationHandle<DialogueGraph> handle = LoadDialogue("game/dialogue/ch1_intro");
handle.Completed += op =>
{
    if (op.Status == AsyncOperationStatus.Succeeded)
    {
        var graph = op.Result;   // 使用资产
    }
    else
    {
        // 失败不抛异常、不 Game Over：走降级叙事分支
        HandleSoftFailure(op.OperationException);
    }
};
```

### 3.2 正确：用 AssetReferenceT 但以地址初始化

```csharp
// 序列化字段只暴露地址字符串，不暴露 GUID
[SerializeField] private string _npcAddress = "game/npc/lin_qing";

public AsyncOperationHandle<NpcRecord> LoadNpc()
{
    return Addressables.LoadAssetAsync<NpcRecord>(_npcAddress);
}
```

### 3.3 禁止：以下写法一律打回

```csharp
// ❌ 禁止：直接持有 GUID / 工程路径
[SerializeField] private AssetReference _badRef;   // 内部耦合 GUID
Addressables.LoadAssetAsync<DialogueGraph>(someGuidString); // ❌

// ❌ 禁止：Resources.Load 硬编码路径（破坏 Addressables 分组与 Mod）
Resources.Load<DialogueGraph>("Dialogue/ch1_intro"); // ❌
```

## 4. 打包时如何校验

### 4.1 编辑器静态扫描（CI / 提交前）
提供 `Editor` 脚本 `AddressablesReferenceAuditor`，在打包前扫描全部 `*.cs` 与 prefab：

- 检测 `AssetReference`（非泛型）字段 → 报错：要求改为 `AssetReferenceT<>` + 地址初始化。
- 检测 `Resources.Load` / 硬编码 `.prefab` 路径字符串 → 报错。
- 检测任何以 GUID 形态（32 位十六进制）作为 Load 参数的调用 → 报错。
- 检测 address 是否匹配 `^game/|^mod\.[a-z0-9_]+/` 命名正则 → 不匹配则警告。

### 4.2 Addressables Analyze 规则
在 `Addressables Groups` 窗口添加自定义 `AnalyzeRule`：

- `CheckNoGuidReferences`：遍历 `AddressableAssetEntry`，断言 `entry.guid` 未被任何代码路径直接引用。
- `CheckAddressNaming`：断言所有 address 符合命名规范。
- 打包流水线（`BuildPipeline` 钩子）在 Analyze 存在 Error 时**中断构建**。

### 4.3 构建产物校验
- 构建后解析 `addressables_content_state.bin` 与 `catalog.json`，断言所有 entry 的 `address` 字段均为字符串键且非空。
- 生成 `address-manifest.json` 供 Mod 工具与 QA 读取，作为对外契约。

## 5. 与存档 / MRS 命名的关系

- 存档只写 address 字符串（如 `game/npc/lin_qing`），不写 GUID；Schema 升级时 address 不变即兼容。
- 类型与 API 命名遵循 MRS 规范：公共方法 `PascalCase`，私有字段 `_camelCase`，资产类以 `T` 泛型或明确后缀区分。
- 任何影响已有存档的引用方式变更，必须先评估 19-任务规格的向后兼容要求，再提交。

<!-- 本文件结束 · 全程 CRLF -->
