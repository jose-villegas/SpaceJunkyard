using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The panel of the ship in view. Open, it has its readings or its commands under the head, and a switch between them at the foot. In
    // a line there are the head and the signs of the commands. The list of stations takes the place of all that, and gives it back as it
    // was. The rocket in the corner never moves.
    internal sealed class ShipFrame : IDisposable
    {
        // The same on every screen.
        internal const string Preference = "SpaceJunkyard.Panel.Ship.page";
        private const int Details = 0;
        private const int Orders = 1;

        // In points, as in the sheets.
        private const float FullHeight = 210;
        private const float SlimHeight = 188;
        // With lower commands and readings, on the lowest screens.
        private const float TightHeight = 175;
        // At most: its head, the rows and the foot.
        private const float FullList = 186;
        private const float TightList = 175;
        private const float LineHead = 168;
        private const float LineCommands = 4 * 44;
        // Between the line and the open fleet.
        private const float Gap = 5;

        private readonly VisualElement _panel;
        private readonly IconToggle _toggle;
        private readonly PanelFrame _frame;
        private readonly VisualElement _switch;
        private readonly Button[] _entries;
        private (bool Full, bool Line) _heads = (true, true);

        internal PanelHead Head { get; }
        internal ShipReadings Readings { get; }
        internal ShipCommands Commands { get; }
        internal StationList List { get; }
        // Whether the player can read them now.
        internal bool ReadingsShown => _frame.Size == PanelSize.Open && _frame.Page == Details && !List.Shown;
        internal bool StateShown => !List.Shown && (_frame.Size == PanelSize.Open || _frame.Size == PanelSize.Line && _heads.Line);

        internal float OpenHeight { get; private set; } = FullHeight;
        internal float ListHeight => OpenHeight < SlimHeight ? TightList : FullList;

        // The list came or went.
        internal event Action Listed;

        internal ShipFrame(VisualElement panel, IconToggle toggle, IStationListSource source)
        {
            _panel = panel;
            _toggle = toggle;
            _frame = new PanelFrame(panel, toggle, Preference, Orders);
            Head = new PanelHead(_frame.Body);
            (Head.Name.name, Head.Words.name) = ("ship-name", "status");
            Readings = new ShipReadings(_frame.Body);
            Commands = new ShipCommands(_frame.Body);
            List = new StationList(_frame.Body, source);
            _entries = _frame.AddSwitch(out _switch, "ship-to-details", "ship-to-commands");
            _frame.Changed += Show;
            _toggle.Tapped += LeaveList;
            List.Closed += Return;
            Show();
        }

        public void Dispose()
        {
            _frame.Changed -= Show;
            _toggle.Tapped -= LeaveList;
            List.Closed -= Return;
            List.Dispose();
            Readings.Dispose();
            Head.Dispose();
            _frame.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            Readings.Translate(text);
            Commands.Translate(text);
            List.Translate(text);
            _entries[Details].tooltip = text.Get("hud.details");
            _entries[Orders].tooltip = text.Get("hud.commands");
        }

        internal void OpenList(OrderAction purpose)
        {
            List.Open(purpose);
            Show();
            Listed?.Invoke();
        }

        // Whether the picture and the name have room: above the open panel up to the money, and in a line up to the open fleet.
        internal static (bool Full, bool Line) Heads(Vector2 area)
        {
            var (edge, fleet) = PanelFrame.Room(area);
            return (Height(area) >= FullHeight,
                area.x - 2 * edge - fleet >= PanelFrame.Icon + LineHead + LineCommands + Gap);
        }

        // How high it is open, so that it ends below the money.
        internal static float Height(Vector2 area)
        {
            var room = area.y - 2 * PanelFrame.Room(area).Edge - PanelFrame.Icon;
            return room >= FullHeight ? FullHeight : room >= SlimHeight ? SlimHeight : TightHeight;
        }

        // How wide it gets in a line, which is more than the open panel takes. The fleet beside it keeps clear of that.
        internal static float LineWidth(Vector2 area)
        {
            return PanelFrame.Icon + LineCommands + (Heads(area).Line ? LineHead : 0);
        }

        // The rocket goes on to the next size, which has no list.
        private void LeaveList()
        {
            List.Close();
        }

        private void Return(bool sent)
        {
            Show();
            Listed?.Invoke();
        }

        private void Show()
        {
            if (_frame.Area.x > 0)
            {
                _heads = Heads(_frame.Area);
                OpenHeight = Height(_frame.Area);
            }
            var open = !List.Shown && _frame.Size == PanelSize.Open;
            var line = !List.Shown && _frame.Size == PanelSize.Line;
            Head.Shape(line ? HeadForm.Small : _heads.Full ? HeadForm.Large : HeadForm.Slim);
            Set(Head.Panel, open || line && _heads.Line);
            Set(Readings.Panel, open && _frame.Page == Details);
            Set(Commands.Panel, line || open && _frame.Page == Orders);
            Set(_switch, open);
            _panel.EnableInClassList("ship-open", open);
            _panel.EnableInClassList("ship-line", line);
            _panel.EnableInClassList("ship-tight", OpenHeight < SlimHeight);
            // The sheet knows the widths of the open panel and of the list.
            _panel.style.width = line ? PanelFrame.Icon + LineCommands + (_heads.Line ? LineHead : 0) : StyleKeyword.Null;
        }

        private static void Set(VisualElement part, bool shown)
        {
            part.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
