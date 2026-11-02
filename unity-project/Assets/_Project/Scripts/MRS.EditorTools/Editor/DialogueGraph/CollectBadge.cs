using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace MRS.EditorTools.DialogueGraph
{
    /// <summary>
    /// 【T-02】图鉴徽标行 —— 台词节点与跳转节点共用。
    ///
    /// <para>【为什么单独抽一个组件】
    /// 「埋了图鉴」是任意节点都能带的属性，不是排他身份：一个跳转节点也可能顺手给一条
    /// 图鉴。若分别在 <c>DialogueNodeView</c> 与 <c>JumpNodeView</c> 里各写一遍徽标，
    /// 两处样式迟早走样，且第三类节点出现时又得抄一遍。</para>
    ///
    /// <para>【为什么用文字徽标而不是图片】
    /// 图鉴图标资产尚未由美术产出（同维度徽标的既有做法：无资源时文字兜底）。
    /// 且**颜色之外必有文字** —— 只靠颜色区分对色觉障碍者无效。</para>
    ///
    /// <para>【配色纪律】避开纯黑纯白与高对比，用低饱和柔金；与跳转节点的柔蓝一眼可分。</para>
    /// </summary>
    internal static class CollectBadge
    {
        /// <summary>图鉴专属强调色（低饱和柔金）。用于节点左边框与徽标底色。</summary>
        public static readonly Color AccentColor = new Color(0.86f, 0.70f, 0.38f, 1f);

        /// <summary>徽标文字。**不依赖图标资源**，且颜色之外必有文字说明。</summary>
        public const string ChipText = "图鉴";

        /// <summary>
        /// 图鉴标签文字色（暗金）。徽标底色 <c>AccentColor</c> 太浅，
        /// 直接当文字色在浅色节点背景上读不清，故单独定一个加深版本。
        /// </summary>
        public static readonly Color LabelColor = new Color(0.52f, 0.38f, 0.08f, 1f);

        /// <summary>节点左边框宽度（埋了图鉴时才加）。</summary>
        public const float AccentBorderWidth = 3f;

        /// <summary>校验通过（柔绿）。</summary>
        public static readonly Color OkColor = new Color(0.45f, 0.76f, 0.55f, 1f);

        /// <summary>待补（琥珀黄）：不合建议格式，或同一 id 在本图里重复埋。</summary>
        public static readonly Color WarningColor = new Color(0.95f, 0.72f, 0.30f, 1f);

        /// <summary>有问题（柔红）。</summary>
        public static readonly Color ErrorColor = new Color(0.92f, 0.45f, 0.38f, 1f);

        /// <summary>次要信息（空提示）的灰色。</summary>
        public static readonly Color MutedColor = new Color(0.62f, 0.62f, 0.66f, 1f);

        /// <summary>校验状态 → 提示色。**颜色只是辅助，文字始终存在**。</summary>
        public static Color ColorFor(CollectStatus status)
        {
            return status switch
            {
                CollectStatus.Ok => OkColor,
                CollectStatus.Warning => WarningColor,
                CollectStatus.Error => ErrorColor,
                _ => MutedColor
            };
        }

        private const float SmallFontSize = 10f;

        /// <summary>
        /// 建一行「图鉴」徽标 + 可编辑 id 输入框 + 校验提示。
        /// </summary>
        /// <param name="initialId">当前 id（可为空）。</param>
        /// <param name="onIdChanged">id 变更回调（已 Trim）。</param>
        public static CollectRow Create(string initialId, Action<string> onIdChanged)
        {
            var row = new CollectRow();

            row.Root = new VisualElement();
            row.Root.style.flexDirection = FlexDirection.Row;
            row.Root.style.marginTop = 2f;
            row.Root.style.marginBottom = 2f;

            // 徽标：文字 + 底色，不依赖任何图标资源
            var chip = new Label(ChipText);
            chip.style.fontSize = SmallFontSize;
            chip.style.color = new Color(0.25f, 0.20f, 0.10f, 1f);
            chip.style.backgroundColor = AccentColor;
            chip.style.paddingLeft = 4f;
            chip.style.paddingRight = 4f;
            chip.style.paddingTop = 1f;
            chip.style.paddingBottom = 1f;
            chip.style.marginRight = 4f;
            chip.style.unityTextAlign = TextAnchor.MiddleCenter;
            chip.tooltip = "本节点埋了图鉴条目：玩家推进到这里时解锁该条目。";
            row.Root.Add(chip);

            row.Field = new TextField();
            row.Field.style.flexGrow = 1f;
            row.Field.style.minHeight = 20f;
            row.Field.tooltip = "图鉴条目 id。建议格式：codex_<类别>_<名称>，例 codex_plant_dandelion。\n" +
                                "留空 = 本节点不解锁任何条目。\n" +
                                "存档只存这个字符串，改名会让已解锁的老存档对不上。";
            row.Field.SetValueWithoutNotify(initialId ?? string.Empty);
            row.Field.RegisterValueChangedCallback(evt =>
                onIdChanged?.Invoke((evt.newValue ?? string.Empty).Trim()));
            row.Root.Add(row.Field);

            row.Hint = new Label();
            row.Hint.style.fontSize = SmallFontSize;
            row.Hint.style.color = MutedColor;
            row.Hint.style.marginTop = 1f;

            // 返回外层容器：徽标行 + 提示行（提示换行显示，避免挤压输入框）
            var wrapper = new VisualElement();
            wrapper.Add(row.Root);
            wrapper.Add(row.Hint);
            row.Wrapper = wrapper;

            return row;
        }

        /// <summary>应用/取消节点的图鉴强调边框。</summary>
        public static void ApplyAccent(VisualElement node, bool hasCollect)
        {
            if (node == null) return;
            node.style.borderLeftWidth = hasCollect ? AccentBorderWidth : 0f;
            node.style.borderLeftColor = AccentColor;
        }
    }

    /// <summary>徽标行的控件句柄，供节点视图在 <c>Refresh()</c> 时回写。</summary>
    internal sealed class CollectRow
    {
        /// <summary>加入节点容器的外层元素。</summary>
        public VisualElement Wrapper;

        /// <summary>徽标 + 输入框所在行。</summary>
        public VisualElement Root;

        /// <summary>id 输入框。</summary>
        public TextField Field;

        /// <summary>校验提示。</summary>
        public Label Hint;

        /// <summary>回写 id。用 <c>SetValueWithoutNotify</c> —— 否则会触发回调形成刷新回环。</summary>
        public void SetId(string id)
        {
            string next = id ?? string.Empty;
            if (Field != null && Field.value != next) Field.SetValueWithoutNotify(next);
        }

        /// <summary>设置提示文字与颜色。</summary>
        public void SetHint(string text, Color color)
        {
            if (Hint == null) return;
            Hint.text = text ?? string.Empty;
            Hint.style.color = color;
        }
    }
}
