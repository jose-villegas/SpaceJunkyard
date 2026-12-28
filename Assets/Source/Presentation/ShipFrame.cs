using System;
using Shared.Localization;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The panel of the ship in view. Open, it has its readings or its commands under the head, and a switch between them at the foot. In
    // a line there are the head and the signs of the commands. The list of stations takes the place of all that, and gives it back as it
    // was. The rocket in the corner never moves.
    internal sealed class ShipFrame : IDisposable
    {
        // Kept between games, and the same on every screen.
        internal const string Preference = "SpaceJunkyard.Panel.Ship.details";

        // In points, as in the sheets. The rocket is as high as the money at the top.
        private const float Rocket = 48;
        private const float RoomyEdge = 18;
        private const float Edge = 8;
        private const float RoomyWidth = 276;
        private const float UsualWidth = 236;
        private const float SlimWidth = 206;
        private const float FullHeight = 210;
        private const float LineHead = 168;
        private const float LineCommands = 4 * 44;
        // Between the line and the open fleet.
        private const float Gap = 5;

        private readonly VisualElement _panel;
        private readonly IconToggle _toggle;
        private readonly SafeArea _area;
        private readonly VisualElement _body = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _switch = new() { pickingMode = PickingMode.Ignore };
        private readonly Button[] _entries;
        private readonly ChoiceRow _choice;
        private bool _details;
        private (bool Full, bool Line) _heads = (true, true);

        internal ShipHead Head { get; }
        internal ShipReadings Readings { get; }
        internal ShipCommands Commands { get; }
        internal StationList List { get; }
        // Whether the player can read them now.
        internal bool ReadingsShown => _toggle.Size == PanelSize.Open && _details && !List.Shown;
        internal bool StateShown => !List.Shown && (_toggle.Size == PanelSize.Open || _toggle.Size == PanelSize.Line && _heads.Line);

        // The panel has the rocket already, which the toggle turns.
        internal ShipFrame(VisualElement panel, IconToggle toggle, IStationListSource source)
        {
            _panel = panel;
            _toggle = toggle;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _body.AddToClassList("ship-body");
            // Below the rocket and its badge.
            _panel.Insert(0, _body);
            Head = new ShipHead(_body);
            Readings = new ShipReadings(_body);
            Commands = new ShipCommands(_body);
            List = new StationList(_body, source);
            _switch.AddToClassList("ship-switch");
            _entries = new[] { Entry("ship-to-details", true), Entry("ship-to-commands", false) };
            _choice = new ChoiceRow(_switch, _entries);
            _body.Add(_switch);
            _details = Preferences.Store.GetInt(Preference, 0) == 1;
            _toggle.Resized += Show;
            _toggle.Tapped += LeaveList;
            List.Closed += Return;
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            Show();
        }

        public void Dispose()
        {
            _toggle.Resized -= Show;
            _toggle.Tapped -= LeaveList;
            List.Closed -= Return;
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            _choice.Dispose();
            List.Dispose();
            Readings.Dispose();
            Head.Dispose();
            _body.RemoveFromHierarchy();
        }

        internal void Translate(ILocalizer text)
        {
            Readings.Translate(text);
            Commands.Translate(text);
            List.Translate(text);
            _entries[0].tooltip = text.Get("hud.details");
            _entries[1].tooltip = text.Get("hud.commands");
        }

        internal void OpenList(OrderAction purpose)
        {
            List.Open(purpose);
            Show();
        }

        // Whether the picture and the name have room: above the open panel up to the money, and in a line up to the open fleet.
        internal static (bool Full, bool Line) Heads(float width, float height)
        {
            var roomy = width >= SafeArea.RoomyWidth && height >= SafeArea.RoomyHeight;
            var edge = roomy ? RoomyEdge : Edge;
            var fleet = roomy ? RoomyWidth : width < SafeArea.NarrowWidth ? SlimWidth : UsualWidth;
            return (height - 2 * edge - Rocket >= FullHeight,
                width - 2 * edge - fleet >= Rocket + LineHead + LineCommands + Gap);
        }

        private void Measure(GeometryChangedEvent evt)
        {
            if (evt.newRect.width > 0 && evt.newRect.height > 0)
            {
                _heads = Heads(evt.newRect.width, evt.newRect.height);
                Show();
            }
        }

        // The rocket goes on to the next size, which has no list.
        private void LeaveList()
        {
            List.Close();
        }

        private void Return(bool sent)
        {
            Show();
        }

        private void Show()
        {
            var list = List.Shown;
            var open = !list && _toggle.Size == PanelSize.Open;
            var line = !list && _toggle.Size == PanelSize.Line;
            Head.Shape(line ? HeadForm.Small : _heads.Full ? HeadForm.Large : HeadForm.Slim);
            Set(Head.Panel, open || line && _heads.Line);
            Set(Readings.Panel, open && _details);
            Set(Commands.Panel, line || open && !_details);
            Set(_switch, open);
            _panel.EnableInClassList("ship-open", open);
            _panel.EnableInClassList("ship-line", line);
            // The sheet knows the widths of the open panel and of the list.
            _panel.style.width = line ? Rocket + LineCommands + (_heads.Line ? LineHead : 0) : StyleKeyword.Null;
            for (var i = 0; i < _entries.Length; i++)
            {
                _entries[i].EnableInClassList("chosen", i == Entered());
            }
            _choice.Choose(Entered());
        }

        private int Entered()
        {
            return _details ? 0 : 1;
        }

        private Button Entry(string name, bool details)
        {
            var button = new Button(() => Enter(details));
            button.AddToClassList(name);
            button.AddToClassList("choice");
            _switch.Add(button);
            return button;
        }

        private void Enter(bool details)
        {
            if (_details == details)
            {
                return;
            }
            _details = details;
            Preferences.Store.SetInt(Preference, details ? 1 : 0);
            Preferences.Store.Save();
            Show();
        }

        private static void Set(VisualElement part, bool shown)
        {
            part.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
