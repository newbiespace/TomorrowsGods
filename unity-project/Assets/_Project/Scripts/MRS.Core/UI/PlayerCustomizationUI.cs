using System;
using MRS.Core.Save;
using UnityEngine;
using UnityEngine.UIElements;

namespace MRS.Core.UI
{
    /// <summary>
    /// 主角自定义 UI（TG-DEV-07 / WP-C，CHAR-01 §4 的 S1–S4 数据闭环）。
    ///
    /// 【实现方式】沿用 DialogueUI 的 UIToolkit 纯 C# 动态构建：不依赖 UXML/USS，
    /// 复用场景已有的 UIDocument.rootVisualElement，不另建 UIDocument / PanelSettings。
    ///
    /// 【本轮范围】姓名输入、代词三选、四个外观 id 选择、预览/错误提示、确认写回与取消。
    /// 没有正式立绘资源，界面只显示安全占位文本，不伪造头像 Sprite。
    /// 正式开局入口（CHAR-01 的主菜单）当前不存在；本组件可独立 Show()，
    /// 场景/入口挂载属独立裁决项，不在本轮擅自改第一章正式场景。
    /// </summary>
    [AddComponentMenu("MRS/UI/Player Customization UI")]
    [DisallowMultipleComponent]
    public class PlayerCustomizationUI : MonoBehaviour
    {
        [SerializeField] private SaveSystem saveSystem;
        [SerializeField] private string locale = "zh-CN";

        private PlayerCustomizationDraft _draft;
        private UIDocument _doc;
        private VisualElement _overlay;
        private TextField _nameField;
        private Label _previewLabel;
        private Label _errorLabel;
        private VisualElement _avatarButtons;

        /// <summary>编辑态草稿。UI 只改它；确认前 SaveData 不受影响。</summary>
        public PlayerCustomizationDraft Draft => _draft ?? (_draft = CreateDraft());

        /// <summary>覆盖层是否已显示。</summary>
        public bool IsVisible => _overlay != null && _overlay.style.display == DisplayStyle.Flex;

        /// <summary>用户确认并成功写盘后触发，供开局控制器推进流程。</summary>
        public event Action OnConfirmed;

        /// <summary>用户取消（返回修改）时触发；草稿已回滚，调用方不应推进流程。</summary>
        public event Action OnCancelled;

        /// <summary>用户明确跳过自定义时触发；不写盘，调用方可推进流程。</summary>
        public event Action OnSkipped;

        private SaveSystem Save => saveSystem != null ? saveSystem : (saveSystem = SaveSystem.Instance);

        private PlayerCustomizationDraft CreateDraft()
        {
            var draft = new PlayerCustomizationDraft { Locale = locale };
            if (Save != null) draft.LoadFrom(Save.Current);
            return draft;
        }

        private void Awake()
        {
            // EditMode 下 AddComponent 不触发 Awake；测试可显式调用 BindSave + LoadFromSaved。
            if (_draft == null) _draft = CreateDraft();
        }

        /// <summary>绑定存档并回显已有合法数据；重复调用不会创建第二份主角配置。</summary>
        public void BindSave(SaveSystem target)
        {
            saveSystem = target;
            if (_draft == null) _draft = CreateDraft();
            else if (target != null) _draft.LoadFrom(target.Current);
            RefreshPreview();
            SyncNameFieldFromDraft();
        }

        public void LoadFromSaved()
        {
            Draft.LoadFrom(Save != null ? Save.Current : null);
            RefreshPreview();
            SyncNameFieldFromDraft();
        }

        public bool TrySetName(string raw)
        {
            bool ok = Draft.TrySetName(raw, out string error);
            RefreshPreview();
            return ok;
        }

        public bool TrySetPronoun(string raw)
        {
            bool ok = Draft.TrySetPronoun(raw, out string error);
            RefreshPreview();
            return ok;
        }

        public bool TrySetAvatarId(string raw)
        {
            bool ok = Draft.TrySetAvatarId(raw, out string error);
            RefreshPreview();
            return ok;
        }

        /// <summary>
        /// S4 确认：先就地写回现有 SaveData，再走既有 SaveSystem.Save(0) 路径一次。
        /// 不直接 File.Write，不绕过 SavePathPolicy，不修改真实存档以外的任何文件。
        /// </summary>
        public bool Confirm()
        {
            var save = Save;
            if (save == null)
            {
                SetError("存档系统尚未就绪");
                return false;
            }

            if (!Draft.TryApplyTo(save.Current, out string error))
            {
                SetError(error);
                return false;
            }

            bool ok = save.Save(0);
            if (!ok) SetError("存档写入失败");
            else
            {
                Hide();
                OnConfirmed?.Invoke();
            }
            return ok;
        }

        /// <summary>取消：回滚草稿到上次确认值，不清空已有合法存档数据，也不推进开局流程。</summary>
        public void Cancel()
        {
            LoadFromSaved();
            SetError("");
            Hide();
            OnCancelled?.Invoke();
        }

        /// <summary>跳过：同样回滚草稿且不写盘，但允许开局控制器继续进入游戏。</summary>
        public void Skip()
        {
            LoadFromSaved();
            SetError("");
            Hide();
            OnSkipped?.Invoke();
        }

        /// <summary>仅在已有 UIDocument 时构建覆盖层；没有文档时控制器仍可测试与使用。</summary>
        public bool Show()
        {
            if (!BuildIfNeeded()) return false;
            _overlay.style.display = DisplayStyle.Flex;
            RefreshPreview();
            SyncNameFieldFromDraft();
            return true;
        }

        public void Hide()
        {
            if (_overlay != null) _overlay.style.display = DisplayStyle.None;
        }

        private bool BuildIfNeeded()
        {
            if (_overlay != null) return true;

            _doc = GetComponent<UIDocument>();
            if (_doc == null) _doc = FindFirstObjectByType<UIDocument>();
            if (_doc == null)
            {
                Debug.LogWarning("[PlayerCustomizationUI] 场景里没有 UIDocument；自定义控制器可用，但覆盖层不显示。");
                return false;
            }
            VisualElement root = _doc.rootVisualElement;
            if (root == null) return false;

            _overlay = new VisualElement { name = "player-customization-overlay" };
            _overlay.style.position = Position.Absolute;
            _overlay.style.top = 0;
            _overlay.style.left = 0;
            _overlay.style.right = 0;
            _overlay.style.bottom = 0;
            _overlay.style.paddingLeft = Length.Percent(6);
            _overlay.style.paddingRight = Length.Percent(6);
            _overlay.style.paddingTop = Length.Percent(6);
            _overlay.style.paddingBottom = Length.Percent(6);
            _overlay.style.backgroundColor = new StyleColor(new Color(0.12f, 0.11f, 0.16f, 0.96f));
            _overlay.style.display = DisplayStyle.None;

            var title = new Label(L.Get("UI_PLAYER_CUSTOM_TITLE", "主角自定义"));
            title.style.fontSize = 26;
            title.style.color = new StyleColor(new Color(0.95f, 0.63f, 0.23f));
            _overlay.Add(title);

            _nameField = new TextField(L.Get("UI_PLAYER_CUSTOM_NAME", "姓名"));
            _nameField.style.maxWidth = 420;
            _nameField.RegisterValueChangedCallback(evt => TrySetName(evt.newValue));
            _overlay.Add(_nameField);

            _overlay.Add(BuildChoiceRow(
                L.Get("UI_PLAYER_CUSTOM_PRONOUN", "代词"),
                new[] { "", "she", "he" },
                new[] { "不说 / TA", "她 / she", "他 / he" },
                TrySetPronoun));

            _avatarButtons = new VisualElement();
            _avatarButtons.style.flexDirection = FlexDirection.Row;
            _avatarButtons.style.flexWrap = Wrap.Wrap;
            string[] ids = PlayerCustomizationCatalog.AvatarIds;
            string[] labels = { "短发 · 米白外套", "长发 · 靛蓝工装", "束发 · 苔绿针织", "卷发 · 赭石风衣" };
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                var button = new Button(() => TrySetAvatarId(id)) { name = "avatar-" + id, text = labels[i] };
                button.style.marginRight = 8;
                button.style.marginBottom = 8;
                _avatarButtons.Add(button);
            }
            _overlay.Add(BuildSectionLabel(L.Get("UI_PLAYER_CUSTOM_AVATAR", "外观")));
            _overlay.Add(_avatarButtons);

            var resourceNote = new Label(L.Get(
                "UI_PLAYER_CUSTOM_AVATAR_PENDING", "形象资源待接入：当前仅显示文字占位，不会生成美术资产。"));
            resourceNote.style.fontSize = 13;
            resourceNote.style.color = new StyleColor(new Color(0.72f, 0.70f, 0.68f));
            resourceNote.style.whiteSpace = WhiteSpace.Normal;
            _overlay.Add(resourceNote);

            _previewLabel = new Label();
            _previewLabel.style.whiteSpace = WhiteSpace.Normal;
            _previewLabel.style.marginTop = 14;
            _overlay.Add(_previewLabel);

            _errorLabel = new Label();
            _errorLabel.style.whiteSpace = WhiteSpace.Normal;
            _errorLabel.style.color = new StyleColor(new Color(0.95f, 0.45f, 0.38f));
            _overlay.Add(_errorLabel);

            var actions = new VisualElement();
            actions.style.flexDirection = FlexDirection.Row;
            actions.style.marginTop = 18;
            actions.Add(new Button(() => { Cancel(); })
            {
                name = "player-customization-cancel",
                text = L.Get("UI_PLAYER_CUSTOM_CANCEL", "返回")
            });
            actions.Add(new Button(() => { Skip(); }) { text = L.Get("UI_PLAYER_CUSTOM_SKIP", "跳过自定义") });
            actions.Add(new Button(() => { Confirm(); }) { text = L.Get("UI_PLAYER_CUSTOM_CONFIRM", "就这样开始") });
            _overlay.Add(actions);

            root.Add(_overlay);
            return true;
        }

        private static Label BuildSectionLabel(string text)
        {
            var label = new Label(text);
            label.style.fontSize = 16;
            label.style.marginTop = 12;
            label.style.marginBottom = 6;
            return label;
        }

        private VisualElement BuildChoiceRow(
            string title, string[] values, string[] labels, Func<string, bool> setter)
        {
            var row = new VisualElement();
            row.Add(BuildSectionLabel(title));
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            for (int i = 0; i < values.Length; i++)
            {
                string value = values[i];
                var button = new Button(() => setter(value)) { text = labels[i] };
                button.style.marginRight = 8;
                buttons.Add(button);
            }
            row.Add(buttons);
            return row;
        }

        private void RefreshPreview()
        {
            if (_previewLabel == null) return;
            _previewLabel.text =
                "预览：" + Draft.PreviewName
                + " / " + Draft.PreviewPronounKey
                + " / " + Draft.PreviewAvatarId
                + (Draft.IsDirty ? "（未确认）" : "（已保存）");

            // TG-DEV-28: intentionally NO write-back to the name TextField here.
            // ValueChangedCallback -> TrySetName -> RefreshPreview runs on every keystroke.
            // Writing Draft.Name back on that path cancels user input whenever the draft
            // rejects an intermediate value (single latin letter / IME composition text /
            // Backspace below MinLength), causing I03, I04 and I05. Echo is now isolated
            // to SyncNameFieldFromDraft at explicit data-load/show entry points.
            SetError(Draft.NameError + Draft.PronounError + Draft.AvatarError);

            if (_avatarButtons == null) return;
            foreach (var child in _avatarButtons.Children())
            {
                var button = child as Button;
                if (button == null) continue;
                bool selected = button.name == "avatar-" + Draft.AvatarId;
                button.text = selected ? "［" + button.text.TrimStart('［').TrimEnd('］') + "］" : button.text.TrimStart('［').TrimEnd('］');
            }
        }

        /// <summary>
        /// TG-DEV-28: echo draft name into the TextField ONLY at data-load/show entry points.
        /// SetValueWithoutNotify avoids re-entering ValueChangedCallback (same anti-loop
        /// pattern already used by CollectBadge/JumpToNodeView). Never call from the input path.
        /// </summary>
        private void SyncNameFieldFromDraft()
        {
            if (_nameField != null && _nameField.value != Draft.Name)
                _nameField.SetValueWithoutNotify(Draft.Name);
        }

        private void SetError(string message)
        {
            if (_errorLabel != null) _errorLabel.text = message ?? "";
        }
    }
}
