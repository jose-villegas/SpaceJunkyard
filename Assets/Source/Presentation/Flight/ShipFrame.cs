using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The panel of the ship in view. Open, it has its readings or its commands under the head, and a switch between them at the foot. In
    // a line there are the signs of the commands, and the head lies on a tab on top of them. The list of stations takes the place of all
    // that, and gives it back as it was. The rocket in the corner never moves, and the clay slides from one size to the next.
    internal sealed class ShipFrame : IDisposable
    {
        // The same on every screen.
        internal const string Preference = "SpaceJunkyard.Panel.Ship.page";
        private const int Details = 0;
        private const int Orders = 1;
        // In the tree of the screen. What lies in space keeps clear of the head too, as its tab reaches out of the panel.
        internal const string HeadName = "ship-head";
        private const string TitleName = "ship-name";
        private const string StateName = "status";

        // In points, as in the sheets.
        private const float FullHeight = 210;
        private const float SlimHeight = 188;
        // With lower commands and readings, on the lowest screens.
        private const float TightHeight = 175;
        // At most: its head, the rows and the foot.
        private const float FullList = 186;
        private const float TightList = 175;
        // The picture in the open panel: from its left side, and from the top to its own lower edge. Where there is none it gets smaller.
        private const float PictureLeft = 7;
        private const float PictureFoot = 48;
        private const float SunkSize = 0.6f;
        // Its corners in the open panel and on the tab, as in the sheets.
        internal const float OpenCorner = 15;
        internal const float TabCorner = 18;
        internal const float LineHeight = PanelFrame.Icon + PanelSlide.Tab;
        // The commands of a line are all there before the open panel has shrunk to it.
        private const float CommandsCome = 1.6f;

        private static readonly PictureSeat IconSeat = new(new Vector2(4, 4), 0.5f, 0, TabCorner);
        private static readonly PictureSeat LineSeat = new(new Vector2(52, 49), 1, 1, TabCorner);

        private readonly VisualElement _panel;
        private readonly IconToggle _toggle;
        private readonly PanelFrame _frame;
        private readonly PanelSlide _slide;
        private readonly VisualElement _switch;
        private readonly Button[] _entries;
        private Vector2 _area;
        private bool _wasLine;
        // Where the picture of the ship was as the clay set out, and is now.
        private PictureSeat _from;
        private PictureSeat _seat;
        // How much of its commands was seen then, and of its tab, and is now.
        private (float Commands, float Tab) _left;
        private float _commands = 1;

        internal PanelHead Head { get; }
        internal ShipReadings Readings { get; }
        internal ShipCommands Commands { get; }
        internal StationList List { get; }
        // Whether the player can read them now.
        internal bool ReadingsShown => _frame.Size == PanelSize.Open && _frame.Page == Details && !List.Shown;
        internal bool StateShown => !List.Shown && _frame.Size != PanelSize.Icon;
        // How its clay gets from one size to another.
        internal PanelSlide Slide => _slide;
        // The picture in the open panel. The height is known before the first layout with it.
        private Vector2 LargeSeat => new(PictureLeft, OpenHeight - PictureFoot);

        internal float OpenHeight { get; private set; } = FullHeight;
        internal float ListHeight => OpenHeight < SlimHeight ? TightList : FullList;

        // The list came or went.
        internal event Action Listed;
        // Its clay is a step further, or there.
        internal event Action Moved;

        internal ShipFrame(VisualElement panel, IconToggle toggle, IStationListSource source)
        {
            _panel = panel;
            _toggle = toggle;
            _frame = new PanelFrame(panel, toggle, Preference, Orders);
            _slide = new PanelSlide(panel, _frame.Body);
            Head = new PanelHead(_frame.Body);
            (Head.Panel.name, Head.Name.name, Head.Words.name) = (HeadName, TitleName, StateName);
            Readings = new ShipReadings(_frame.Body);
            Commands = new ShipCommands(_frame.Body);
            List = new StationList(_frame.Body, source);
            _entries = _frame.AddSwitch(out _switch, "ship-to-details", "ship-to-commands");
            _frame.Changed += Show;
            _toggle.Tapped += LeaveList;
            List.Closed += Return;
            _slide.Moved += Follow;
            Show();
        }

        public void Dispose()
        {
            _frame.Changed -= Show;
            _toggle.Tapped -= LeaveList;
            List.Closed -= Return;
            _slide.Moved -= Follow;
            List.Dispose();
            Readings.Dispose();
            Head.Dispose();
            _slide.Dispose();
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

        // How high it is open, so that it ends below the money.
        internal static float Height(Vector2 area)
        {
            var room = area.y - 2 * PanelFrame.Room(area).Edge - PanelFrame.Icon;
            return room >= FullHeight ? FullHeight : room >= SlimHeight ? SlimHeight : TightHeight;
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
            var area = _frame.Area;
            // Another screen has it at once.
            var other = area != _area;
            _area = area;
            if (area.x > 0)
            {
                OpenHeight = Height(area);
            }
            // Setting out already draws a first step.
            var (seat, left) = (_seat, (_commands, _slide.Rise));
            if (_slide.Go(_frame.Size != PanelSize.Icon, PanelFrame.LeftSide(area), !List.Shown && _frame.Size == PanelSize.Line, other))
            {
                (_from, _left) = (seat, left);
            }
            Fill();
            Follow();
        }

        // What there is of it. A line leaves with the clay, though the rocket is alone from now on, and nothing of it can be used any more.
        private void Fill()
        {
            var open = !List.Shown && _frame.Size == PanelSize.Open;
            var line = !List.Shown && _frame.Size == PanelSize.Line;
            var leaves = _wasLine && _slide.Moves && _slide.ToIcon;
            _wasLine = line || leaves;
            Head.Shape(_wasLine ? HeadForm.Small : OpenHeight >= FullHeight ? HeadForm.Large : HeadForm.Slim,
                _wasLine && _area.x < SafeArea.NarrowWidth ? PanelHead.LeastNarrow : PanelHead.LeastSize);
            Head.Panel.SetEnabled(!leaves);
            Commands.Panel.SetEnabled(!leaves);
            Set(Head.Panel, open || _wasLine);
            Set(Readings.Panel, open && _frame.Page == Details);
            Set(Commands.Panel, _wasLine || open && _frame.Page == Orders);
            Set(_switch, open);
            _panel.EnableInClassList("ship-open", open);
            _panel.EnableInClassList("ship-line", _wasLine);
            _panel.EnableInClassList("ship-tight", OpenHeight < SlimHeight);
        }

        // Everything of the head keeps to the clay on its way.
        private void Follow()
        {
            if (!_slide.Moves)
            {
                if (_wasLine && _slide.ToIcon)
                {
                    Fill();
                }
                _seat = Rest();
                _commands = 1;
                Head.Carry(Vector2.zero, 1, Vector2.zero, 1, 1, null);
            }
            else
            {
                _seat = PictureSeat.Between(_from, Rest(), PanelSlide.Ease(_slide.Time), _slide.FromIcon || _slide.ToIcon ? 0 : _wasLine ? -1 : 1);
                // Name and state keep to the upper edge of the tab. From the icon it rises before them, as the commands are there already.
                var low = _slide.FromIcon ? 0 : PanelSlide.Tab - _slide.Rise;
                var up = _wasLine ? _slide.Height - PanelFrame.Icon - low : 0;
                var place = _wasLine ? LineSeat.At + up * Vector2.up : LargeSeat;
                var off = _seat.At - place;
                Head.Carry(up * Vector2.down, _wasLine ? _slide.Rise / PanelSlide.Tab : 1, new Vector2(off.x, -off.y), _seat.Size, _seat.Shown,
                    Mathf.Round(_seat.Corner));
                _commands = !_wasLine ? 1
                    : _slide.ToIcon ? _left.Tab > 0 ? _left.Commands * _slide.Rise / _left.Tab : 0
                    : _slide.FromIcon ? 1 : PanelSlide.Ease(CommandsCome * _slide.Time);
            }
            // Also while all of them is seen: what cannot be used would be dimmed by its sheet.
            Commands.Panel.style.opacity = _slide.Moves ? _commands : StyleKeyword.Null;
            Moved?.Invoke();
        }

        // Where the picture of the ship is in this size. Without one it goes behind the rocket or into the head.
        private PictureSeat Rest()
        {
            return _frame.Size == PanelSize.Icon ? IconSeat
                : List.Shown || _frame.Size == PanelSize.Open && OpenHeight < FullHeight ? new PictureSeat(LargeSeat, SunkSize, 0, OpenCorner)
                : _frame.Size == PanelSize.Line ? LineSeat : new PictureSeat(LargeSeat, 1, 1, OpenCorner);
        }

        private static void Set(VisualElement part, bool shown)
        {
            part.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The picture from its lower left corner to that of the panel, with up as up, how large it is there, how much of it is seen
        // and how round it is.
        private readonly struct PictureSeat
        {
            internal readonly Vector2 At;
            internal readonly float Size;
            internal readonly float Shown;
            internal readonly float Corner;

            internal PictureSeat(Vector2 at, float size, float shown, float corner)
            {
                (At, Size, Shown, Corner) = (at, size, shown, corner);
            }

            // Sideways it goes last on the way up and first on the way down, so that it stays on the clay.
            internal static PictureSeat Between(in PictureSeat from, in PictureSeat to, float share, int up)
            {
                var side = up > 0 ? share * share * share : up < 0 ? PanelSlide.Ease(share) : share;
                return new PictureSeat(new Vector2(Mathf.Lerp(from.At.x, to.At.x, side), Mathf.Lerp(from.At.y, to.At.y, share)),
                    Mathf.Lerp(from.Size, to.Size, share), Mathf.Lerp(from.Shown, to.Shown, share),
                    Mathf.Lerp(from.Corner, to.Corner, share));
            }
        }
    }
}
