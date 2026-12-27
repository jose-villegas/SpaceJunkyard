using System;
using System.Collections.Generic;
using Shared.Odometer;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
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
        private bool _answers;

        // The player tapped the icon.
        internal event Action Tapped;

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

        // Open for an answer that the player asked for, whatever was chosen. A tap ends it.
        internal bool Answers
        {
            set
            {
                if (_answers != value)
                {
                    _answers = value;
                    Show(!UiMotion.Reduced);
                }
            }
        }

        // What the player chose, and what there is room for.
        internal PanelSize Chosen { get; private set; }
        internal PanelSize Size => _answers ? PanelSize.Open : _givesWay && Chosen == PanelSize.Open ? Smaller : Chosen;

        private PanelSize Smaller => _line ? PanelSize.Line : PanelSize.Icon;
        private string Key => _key + (_area.Compact ? ".compact" : ".usual");

        // The panel has the class "fold" and holds a button "fold-icon" with a face for each state, with a label
        // "fold-value" if there is a number to show, and what unfolds as "fold-body". With a line in between, what that
        // leaves out is "fold-details". The first size is that of a new game.
        internal IconToggle(VisualElement panel, string key, PanelSize first = PanelSize.Icon, bool line = false)
        {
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

        private void Tap()
        {
            if (Size == Chosen && !(Size == PanelSize.Open && Missing?.Invoke() == true))
            {
                Chosen = Chosen switch
                {
                    PanelSize.Icon => PanelSize.Open,
                    PanelSize.Open => Smaller,
                    _ => PanelSize.Icon
                };
                Preferences.Store.SetInt(Key, (int)Chosen);
                Preferences.Store.Save();
            }
            _givesWay = _answers = false;
            Show(!UiMotion.Reduced);
            Tapped?.Invoke();
        }

        private void Restore()
        {
            Chosen = (PanelSize)Preferences.Store.GetInt(Key, (int)_first);
            _givesWay = _answers = false;
            Show(false);
        }

        private void Show(bool animate)
        {
            _panel.EnableInClassList("open", Size != PanelSize.Icon);
            _panel.EnableInClassList("line", Size == PanelSize.Line);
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
