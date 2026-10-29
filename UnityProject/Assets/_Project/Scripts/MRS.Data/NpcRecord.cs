using UnityEngine;

namespace MRS.Data
{
    /// <summary>
    /// NPC 数据。
    ///
    /// 【设计原则被固化为数据结构】
    /// 「每个 NPC 都有一个梦想、一个遗憾、一个秘密」不是文档里的一句话，
    /// 而是编译进类型的强制字段 —— 少填一项，Inspector 上就会显眼地空着。
    ///
    /// 这比写在文档里等作者自觉有效得多。
    /// </summary>
    [CreateAssetMenu(fileName = "Npc", menuName = "MRS/NPC")]
    public class NpcRecord : ScriptableObject
    {
        [Header("身份")]
        public string id = "";
        public string displayName = "";
        public int age = 0;

        [TextArea(2, 3)]
        [Tooltip("居住区域 id，如 oldstreet / school")]
        public string homeArea = "";

        [Header("三层梦想（核心设计工具）")]
        [TextArea(2, 3)]
        [Tooltip("角色自己说的愿望。他人眼中他想要的东西。")]
        public string surfaceDream = "";

        [TextArea(2, 3)]
        [Tooltip("他真正想要的东西。玩家在共鸣对决中帮他认清的那个。")]
        public string trueDream = "";

        [TextArea(3, 5)]
        [Tooltip("他没说出口的那件事。遗憾的来源。")]
        public string regret = "";

        [TextArea(3, 5)]
        [Tooltip("他自己都不一定知道的部分。推动后续章节的伏笔。")]
        public string secret = "";

        [Header("玩法")]
        [Tooltip("该 NPC 对应的心结体 id（如 knot_obsession）。无则为空")]
        public string knotId = "";

        [Tooltip("五维心灵属性的初始值，格式：勇气,温柔,知识,守护,童心")]
        public string initialHearts = "0,0,0,0,0";

        [Header("演出")]
        [TextArea(2, 3)]
        [Tooltip("立绘/头像资产 id")]
        public string portraitId = "";

        [TextArea(3, 6)]
        [Tooltip("作者备注。给自己的，不进游戏。")]
        public string authorNote = "";

        /// <summary>解析初始五维值。</summary>
        public int[] ParseHearts()
        {
            var parts = initialHearts.Split(',');
            var result = new int[5];
            for (int i = 0; i < 5 && i < parts.Length; i++)
                int.TryParse(parts[i].Trim(), out result[i]);
            return result;
        }

        /// <summary>内容完整性检查。评审时逐条对照五支柱。</summary>
        public string Validate()
        {
            var issues = new System.Collections.Generic.List<string>();

            if (string.IsNullOrWhiteSpace(id)) issues.Add("id 为空");
            if (string.IsNullOrWhiteSpace(displayName)) issues.Add("姓名为空");
            if (string.IsNullOrWhiteSpace(surfaceDream)) issues.Add("缺少「表层梦想」");
            if (string.IsNullOrWhiteSpace(trueDream)) issues.Add("缺少「真实梦想」");
            if (string.IsNullOrWhiteSpace(regret)) issues.Add("缺少「遗憾」");
            if (string.IsNullOrWhiteSpace(secret)) issues.Add("缺少「秘密」");

            if (surfaceDream == trueDream)
                issues.Add("表层梦想与真实梦想相同 —— 缺少层次");

            return issues.Count == 0
                ? null
                : $"NPC「{displayName}（{id}）」: {string.Join(" / ", issues)}";
        }
    }
}
