using System;
using System.Collections.Generic;
using MRS.Core.UI;
using MRS.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MRS.Tests.BuildGate
{
    /// <summary>
    /// TG-WB-NPC-07：NPC 数据运行时消费链路的 EditMode 验证。
    ///
    /// 覆盖两层：
    /// 1) NpcDialogueResolver 的确定性映射 —— 五个正式资产真实加载、id/portraitId 不错配、
    ///    缺失 / 重复 ID、名称优先级、无效 portraitId、不触碰 initialHearts。
    /// 2) DialogueUI 的可选注入缝 —— 未注入时逐字回落原有行为（零回归），
    ///    注入后从 NPC 数据取名称与头像标识；异常被吞并降级。
    ///
    /// 不进入 Play Mode，不加载正式玩家存档；资产经 AssetDatabase 只读加载。
    /// 真实 Game View 渲染 / 手感 / 场景接线不在本用例范围（NOT_VERIFIED）。
    /// </summary>
    [TestFixture]
    public class NpcDialogueResolverEditModeTests
    {
        private const string FormalNpcDir = "Assets/_Project/Data/SO/Npc";

        private Func<string, string, string> _savedNameResolver;
        private Func<string, string, string> _savedPortraitKeyResolver;

        [SetUp]
        public void SetUp()
        {
            _savedNameResolver = DialogueUI.NpcNameResolver;
            _savedPortraitKeyResolver = DialogueUI.NpcPortraitKeyResolver;
            DialogueUI.NpcNameResolver = null;
            DialogueUI.NpcPortraitKeyResolver = null;
        }

        [TearDown]
        public void TearDown()
        {
            DialogueUI.NpcNameResolver = _savedNameResolver;
            DialogueUI.NpcPortraitKeyResolver = _savedPortraitKeyResolver;
        }

        private static List<NpcRecord> LoadFormalRecords()
        {
            var result = new List<NpcRecord>();
            foreach (string guid in AssetDatabase.FindAssets("t:NpcRecord", new[] { FormalNpcDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var record = AssetDatabase.LoadAssetAtPath<NpcRecord>(path);
                if (record != null) result.Add(record);
            }
            return result;
        }

        private static NpcRecord MakeRecord(string id, string name, string portrait)
        {
            // CreateInstance 而非 new ScriptableObject：EditMode 下无需 AssetDatabase 写盘。
            var r = ScriptableObject.CreateInstance<NpcRecord>();
            r.id = id;
            r.displayName = name;
            r.portraitId = portrait;
            r.initialHearts = "5,5,10,10,20";
            return r;
        }

        // ---------- 解析器：五个正式资产 ----------

        [Test]
        public void RealAssets_AllFiveResolvedByIdSpeakerAndPortrait()
        {
            var records = LoadFormalRecords();
            Assert.AreEqual(5, records.Count, "正式 NpcRecord 资产应为 5 个");

            var resolver = new NpcDialogueResolver(records);
            Assert.AreEqual(5, resolver.Count);
            Assert.AreEqual(0, resolver.DuplicateIds.Count);

            string[] ids = { "npc_xiaoman", "npc_liuyi", "npc_laoyi", "npc_xiaomu", "npc_chenjiayi" };
            string[] portraits = { "xiaoman", "liuyi", "laoyi", "xiaomu", "chenjiayi" };
            for (int i = 0; i < ids.Length; i++)
            {
                NpcRecord byId;
                Assert.IsTrue(resolver.TryResolveById(ids[i], out byId), ids[i]);
                Assert.AreEqual(ids[i], byId.id);

                NpcRecord bySpeaker;
                Assert.IsTrue(resolver.TryResolveBySpeaker(byId.displayName, out bySpeaker), byId.displayName);
                Assert.AreSame(byId, bySpeaker);

                NpcRecord byPortraitRef;
                Assert.IsTrue(resolver.TryResolveByPortrait(ids[i], out byPortraitRef), ids[i]);
                Assert.AreSame(byId, byPortraitRef);
                Assert.IsTrue(resolver.TryResolveByPortrait(portraits[i], out byPortraitRef), portraits[i]);
                Assert.AreSame(byId, byPortraitRef);

                string key;
                Assert.IsTrue(resolver.TryGetPortraitKey(byId.displayName, ids[i], out key));
                Assert.AreEqual(portraits[i], key);
            }
        }

        // ---------- 解析器：id 与 portraitId 不错配 ----------

        [Test]
        public void NpcIdAndPortraitIdAreNotAssumedEqual()
        {
            var resolver = new NpcDialogueResolver(new[]
            {
                MakeRecord("npc_a", "甲", "short_a"),
                MakeRecord("npc_b", "乙", "short_b")
            });

            NpcRecord r;
            // npc id 不会被误当成短名 portraitId 去匹配别人
            Assert.IsTrue(resolver.TryResolveByPortrait("npc_a", out r));
            Assert.AreEqual("npc_a", r.id);
            Assert.IsFalse(resolver.TryResolveByPortrait("short_a", out r) && r.id != "npc_a");

            string key;
            // 头像标识始终来自 NpcRecord.portraitId，而非 npc id
            Assert.IsTrue(resolver.TryGetPortraitKey("甲", "npc_a", out key));
            Assert.AreEqual("short_a", key);
            Assert.AreNotEqual("npc_a", key);

            // 换成另一条记录的显示名，不会串到前一条
            Assert.IsTrue(resolver.TryGetPortraitKey("乙", "npc_b", out key));
            Assert.AreEqual("short_b", key);
        }

        // ---------- 缺失 / 未知 / 无效 ----------

        [Test]
        public void UnknownOrMissing_DegradeToFalse()
        {
            var resolver = new NpcDialogueResolver(new[] { MakeRecord("npc_a", "甲", "short_a") });
            NpcRecord r;
            Assert.IsFalse(resolver.TryResolveById("npc_missing", out r));
            Assert.IsNull(r);
            Assert.IsFalse(resolver.TryResolveBySpeaker("路人", out r));
            Assert.IsFalse(resolver.TryResolveByPortrait("no_such", out r));

            Assert.IsFalse(resolver.TryResolveById(null, out r));
            Assert.IsFalse(resolver.TryResolveById("  ", out r));
            Assert.IsFalse(resolver.TryResolveBySpeaker("", out r));

            string s;
            Assert.IsFalse(resolver.TryGetDisplayName("npc_missing", null, out s));
            Assert.IsNull(s);
            Assert.IsFalse(resolver.TryGetPortraitKey("路人", "no_such", out s));
            Assert.IsNull(s);
        }

        [Test]
        public void InvalidPortraitId_DegradesToFalse()
        {
            var resolver = new NpcDialogueResolver(new[] { MakeRecord("npc_a", "甲", "") });
            string key;
            Assert.IsFalse(resolver.TryGetPortraitKey("甲", "npc_a", out key));
            Assert.IsNull(key);
        }

        [Test]
        public void DuplicateIds_FirstWinsAndReported()
        {
            var first = MakeRecord("npc_dup", "先到", "p_first");
            var second = MakeRecord("npc_dup", "后到", "p_second");
            var resolver = new NpcDialogueResolver(new[] { first, second });

            Assert.AreEqual(1, resolver.Count);
            Assert.AreEqual(1, resolver.DuplicateIds.Count);
            Assert.AreEqual("npc_dup", resolver.DuplicateIds[0]);

            NpcRecord r;
            Assert.IsTrue(resolver.TryResolveById("npc_dup", out r));
            Assert.AreSame(first, r);
            Assert.AreEqual("p_first", r.portraitId);
        }

        [Test]
        public void NullInputAndNullElements_DoNotThrow()
        {
            Assert.DoesNotThrow(() => new NpcDialogueResolver(null));
            var resolver = new NpcDialogueResolver(new NpcRecord[] { null, MakeRecord("npc_a", "甲", "p") });
            Assert.AreEqual(1, resolver.Count);
            Assert.AreEqual(0, resolver.DuplicateIds.Count);
        }

        // ---------- 名称优先级 ----------

        [Test]
        public void NamePriority_OnlyReplacesWhenSpeakerIsNpcId()
        {
            var resolver = new NpcDialogueResolver(new[] { MakeRecord("npc_xiaoman", "小满", "xiaoman") });

            string name;
            // speaker 已是中文显示名 → 返回 false，调用方保留原文（不覆盖）
            Assert.IsFalse(resolver.TryGetDisplayName("小满", "npc_xiaoman", out name));
            // speaker 是 npc id → 用 NpcRecord.displayName 替换
            Assert.IsTrue(resolver.TryGetDisplayName("npc_xiaoman", "npc_xiaoman", out name));
            Assert.AreEqual("小满", name);
        }

        [Test]
        public void ResolverDoesNotTouchInitialHearts()
        {
            var record = MakeRecord("npc_a", "甲", "p");
            string before = record.initialHearts;
            var resolver = new NpcDialogueResolver(new[] { record });
            NpcRecord r;
            resolver.TryResolveById("npc_a", out r);
            string key;
            resolver.TryGetPortraitKey("甲", "npc_a", out key);
            Assert.AreEqual(before, record.initialHearts);
            Assert.AreEqual(before, r.initialHearts);
            Assert.AreEqual("5,5,10,10,20", string.Join(",", Array.ConvertAll(r.ParseHearts(), x => x.ToString())));
        }

        // ---------- UI 注入缝 ----------

        [Test]
        public void UIHook_NoResolverInjection_FallsBackToSpeakerVerbatim()
        {
            Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("小满", "npc_xiaoman"));
            Assert.AreEqual("小满", DialogueUI.ResolvePortraitKey("小满", "npc_xiaoman"));
            Assert.AreEqual("旁白", DialogueUI.ResolveDisplayName("旁白", ""));
            Assert.AreEqual("", DialogueUI.ResolvePortraitKey(null, null));
        }

        [Test]
        public void UIHook_WithInjectedDelegates_UsesNpcData()
        {
            var resolver = new NpcDialogueResolver(new[] { MakeRecord("npc_xiaoman", "小满", "xiaoman") });
            DialogueUI.NpcNameResolver = (speaker, portrait) =>
            {
                string n;
                return resolver.TryGetDisplayName(speaker, portrait, out n) ? n : null;
            };
            DialogueUI.NpcPortraitKeyResolver = (speaker, portrait) =>
            {
                string k;
                return resolver.TryGetPortraitKey(speaker, portrait, out k) ? k : null;
            };

            Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("npc_xiaoman", "npc_xiaoman"));
            Assert.AreEqual("xiaoman", DialogueUI.ResolvePortraitKey("npc_xiaoman", "npc_xiaoman"));
            // 显示名已是「小满」时，名称回落原文（不覆盖），头像标识仍取 NPC 数据
            Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("小满", "npc_xiaoman"));
            Assert.AreEqual("xiaoman", DialogueUI.ResolvePortraitKey("小满", "npc_xiaoman"));
            // 旁白无 NPC 记录 → 全程回落
            Assert.AreEqual("旁白", DialogueUI.ResolveDisplayName("旁白", ""));
            Assert.AreEqual("旁白", DialogueUI.ResolvePortraitKey("旁白", ""));
        }

        [Test]
        public void UIHook_ThrowingDelegate_DegradesWithoutException()
        {
            DialogueUI.NpcNameResolver = (s, p) => { throw new InvalidOperationException("boom"); };
            DialogueUI.NpcPortraitKeyResolver = (s, p) => { throw new InvalidOperationException("boom"); };

            Assert.AreEqual("小满", DialogueUI.ResolveDisplayName("小满", "npc_xiaoman"));
            Assert.AreEqual("小满", DialogueUI.ResolvePortraitKey("小满", "npc_xiaoman"));
        }

        [Test]
        public void PortraitBook_ResolvesShortPortraitIdFromNpcData()
        {
            // NpcRecord.portraitId 短名经 PortraitBook 别名映射到真实 Resources 立绘。
            Assert.IsNotNull(PortraitBook.ResolvePortrait("xiaoman"));
            Assert.IsNotNull(PortraitBook.ResolvePortrait("laoyi"));
            // 未知短名安全降级：返回 null，槽位隐藏。
            Assert.IsNull(PortraitBook.ResolvePortrait("no_such_character"));
        }
    }
}
