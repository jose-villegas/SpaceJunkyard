using System;
using System.Collections.Generic;
using Shared.Odometer;
using SpaceJunkyard.Presentation.App;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // The numbers are kept between games.
    internal enum PanelSize
    {
        Icon = 0,
        Open = 1,
        // Only the row beside the icon.
        Line = 2
    }

    // A panel that shrinks to its icon. The icon is the toggle and keeps its place, and the rest unfolds beside it. It stays
    // as the player left it, also in the next game, and apart for the compact layout, which has less room.
    internal sealed class IconToggle : IDisposable
    {
        private const string Preference = "SpaceJunkyard.Panel.";
        // How often it looks whether the faces have come to rest, in milliseconds.
        private const long RestEvery = 50;

        private readonly VisualElement _panel;
        private readonly SafeArea _area;
        private readonly string _key;
        private readonly PanelSize _first;
        private readonly bool _iconIfNarrow;
        private readonly bool _line;
        private readonly Button _icon;
        private readonly List<Label> _values;
        private readonly IconDrum _faces;
        private readonly VisualElement _closed;
        private readonly TimeSign _time;
        // Cuts the faces off at the edge of the button, only while they turn: a round cut costs draw calls.
        private readonly VisualElement _window = new() { pickingMode = PickingMode.Ignore };
        private readonly IVisualElementScheduledItem _rest;
        // Only for a number that rolls.
        private List<NumberDrum> _drums;
        private bool _givesWay;

        // The player tapped the icon.
        internal event Action Tapped;
        // By the player, for a neighbour, or for another layout.
        internal event Action Resized;

        // The one number that matters while the panel is closed. The open panel shows it itself, or on its face of the icon.
        internal string Value
        {
            set
            {
                foreach (var label in _values)
                {
                    label.text = value;
                    // Without it the picture has the middle of the icon.
                    label.style.display = value.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
        }

        internal string Tooltip
        {
            set => _icon.tooltip = value;
        }

        // Something of the open panel went by itself. The next tap brings it back instead of closing the panel.
        internal Func<bool> Missing { private get; set; }

        // The tap was about something else, such as the name of the icon.
        internal Func<bool> Ignores { private get; set; }

        // What the player chose, and what there is room for.
        internal PanelSize Chosen { get; private set; }
        internal PanelSize Size => _givesWay && Chosen == PanelSize.Open ? Smaller : Chosen;

        private PanelSize Smaller => _line ? PanelSize.Line : PanelSize.Icon;
        private string Key => _key + (_area.Compact ? ".compact" : ".usual");

        // The panel has the class "fold" and holds a button "fold-icon" with a face for each state, with a label
        // "fold-value" if there is a number to show, and what unfolds as "fold-body". With a line in between, the panel
        // has the class "line" as well. The first size is that of a new game, unless the smallest screens begin with the icon.
        internal IconToggle(VisualElement panel, string key, PanelSize first = PanelSize.Icon, bool line = false, bool iconIfNarrow = false)
        {
            _iconIfNarrow = iconIfNarrow;
            _panel = panel;
            _key = Preference + key;
            _first = first;
            _line = line;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _icon = panel.Q<Button>(className: "fold-icon");
            _values = _icon.Query<Label>(className: "fold-value").ToList();
            _closed = _icon.Q(className: "closed-face");
            _time = _closed.Q<TimeSign>();
            var open = _icon.Q(className: "open-face");
            _window.AddToClassList("fold-window");
            _icon.Insert(0, _window);
            _window.Add(_closed);
            _window.Add(open);
            _rest = _window.schedule.Execute(Rest).Every(RestEvery);
            _rest.Pause();
            _faces = new IconDrum(_icon, _closed, open);
            _icon.clicked += Tap;
            _area.CompactChanged += Restore;
            Restore();
        }

        public void Dispose()
        {
            _icon.clicked -= Tap;
            _area.CompactChanged -= Restore;
            _rest.Pause();
            _faces.Dispose();
            _drums?.ForEach(drum => drum.Dispose());
        }

        // Smaller for as long as a neighbour needs the room. The choice stays, and a tap brings the panel back.
        internal void GiveWay(bool givesWay)
        {
            if (_givesWay != givesWay)
            {
                _givesWay = givesWay;
                Show(!UiMotion.Reduced);
            }
        }

        // The same number, whose changed digits roll. Without a direction it is there at once.
        internal void Roll(string value, int direction)
        {
            _drums ??= _values.ConvertAll(label => new NumberDrum(label));
            foreach (var drum in _drums)
            {
                drum.Show(value, UiMotion.Reduced ? 0 : direction);
            }
        }

        // The player asked for what lies on it in another way than by the icon.
        internal void Open()
        {
            if (Size != PanelSize.Open)
            {
                Choose(PanelSize.Open);
            }
        }

        private void Tap()
        {
            if (Ignores?.Invoke() == true)
            {
                return;
            }
            var stays = Size != Chosen || Size == PanelSize.Open && Missing?.Invoke() == true;
            Choose(stays ? Chosen : Chosen switch
            {
                PanelSize.Icon => PanelSize.Open,
                PanelSize.Open => Smaller,
                _ => PanelSize.Icon
            });
            Tapped?.Invoke();
        }

        private void Choose(PanelSize size)
        {
            if (size != Chosen)
            {
                Chosen = size;
                Preferences.Store.SetInt(Key, (int)size);
                Preferences.Store.Save();
            }
            _givesWay = false;
            Show(!UiMotion.Reduced);
        }

        private void Restore()
        {
            var first = _iconIfNarrow && _area.layout.width < SafeArea.NarrowWidth ? PanelSize.Icon : _first;
            Chosen = (PanelSize)Preferences.Store.GetInt(Key, (int)first);
            _givesWay = false;
            Show(false);
        }

        private void Show(bool animate)
        {
            _panel.EnableInClassList("open", Size != PanelSize.Icon);
            _panel.EnableInClassList("line", Size == PanelSize.Line);
            Resized?.Invoke();
            // It draws itself, and Unity does not draw it anew for another colour.
            _time?.MarkDirtyRepaint();
            _faces.Show(Size != PanelSize.Icon, animate);
            if (animate)
            {
                _window.AddToClassList("turning");
                _rest.ExecuteLater(RestEvery);
            }
        }

        private void Rest()
        {
            if (_closed.style.opacity.value is 0 or 1)
            {
                _window.RemoveFromClassList("turning");
                _rest.Pause();
            }
        }
    }
}
