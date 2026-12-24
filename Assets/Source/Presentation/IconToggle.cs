using System;
using Shared.Odometer;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A panel that shrinks to its icon. The icon is the toggle and keeps its place, and the rest unfolds beside it. It stays
    // as the player left it, also in the next game, and apart for the compact layout, which has less room.
    internal sealed class IconToggle : IDisposable
    {
        private const string Preference = "SpaceJunkyard.Panel.";

        private readonly VisualElement _panel;
        private readonly SafeArea _area;
        private readonly string _key;
        private readonly Button _icon;
        private readonly Label _value;
        private readonly IconDrum _faces;
        private bool _open;

        // The one number that matters while the panel is closed. The open panel shows it itself.
        internal string Value
        {
            set => _value.text = value;
        }

        internal string Tooltip
        {
            set => _icon.tooltip = value;
        }

        private string Key => _key + (_area.Compact ? ".compact" : ".usual");

        // The panel has the class "fold" and holds a button "fold-icon" with a face for each state, the closed one with a
        // label "fold-value", and what unfolds as "fold-body".
        internal IconToggle(VisualElement panel, string key)
        {
            _panel = panel;
            _key = Preference + key;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _icon = panel.Q<Button>(className: "fold-icon");
            _value = _icon.Q<Label>(className: "fold-value");
            _faces = new IconDrum(_icon, _icon.Q(className: "closed-face"), _icon.Q(className: "open-face"));
            _icon.clicked += Toggle;
            _area.CompactChanged += Restore;
            Restore();
        }

        public void Dispose()
        {
            _icon.clicked -= Toggle;
            _area.CompactChanged -= Restore;
            _faces.Dispose();
        }

        private void Toggle()
        {
            Show(!_open, !UiMotion.Reduced);
            Preferences.Store.SetInt(Key, _open ? 1 : 0);
            Preferences.Store.Save();
        }

        private void Restore()
        {
            Show(Preferences.Store.GetInt(Key, 0) == 1, false);
        }

        private void Show(bool open, bool animate)
        {
            _open = open;
            _panel.EnableInClassList("open", open);
            _faces.Show(open, animate);
        }
    }
}
