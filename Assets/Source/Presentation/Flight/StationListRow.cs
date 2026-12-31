using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // One station: its sign opens the quote, its name shows the way there, and the arrow sends the ship.
    internal sealed class StationListRow : VisualElement
    {
        private static readonly Dictionary<OrderAction, string> Signs = Enum.GetValues(typeof(OrderAction)).Cast<OrderAction>()
            .ToDictionary(action => action, action => $"for-{action.ToString().ToLowerInvariant()}");

        private readonly VisualElement _sign = new() { pickingMode = PickingMode.Ignore };
        private readonly Label _name = new() { pickingMode = PickingMode.Ignore };
        private readonly StationFigure _money = new("kind-money");
        private readonly StationFigure _time = new("kind-time");
        private readonly StationFigure _fuel = new("kind-fuel");
        private OrderAction? _purpose;

        internal Button Details { get; } = new();
        internal Button Preview { get; } = new();
        internal Button Send { get; } = new();
        internal Entity Station { get; private set; }

        internal StationListRow()
        {
            AddToClassList("station-row");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("station-bar");
            Add(bar);
            Details.AddToClassList("station-details");
            Details.AddToClassList(ButtonRole.Plain);
            _sign.AddToClassList("station-bead");
            Details.Add(_sign);
            Add(Details);

            Preview.AddToClassList("station-preview");
            Preview.AddToClassList(ButtonRole.Plain);
            var offer = Line("station-offer");
            _name.AddToClassList("station-name");
            offer.Add(_name);
            offer.Add(_money);
            var trip = Line("station-trip");
            trip.Add(_time);
            trip.Add(_fuel);
            Add(Preview);

            Send.AddToClassList("station-send");
            Send.AddToClassList(ButtonRole.Go);
            Add(Send);
        }

        private VisualElement Line(string name)
        {
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList(name);
            Preview.Add(line);
            return line;
        }

        internal void Show(in PlaceRow row, OrderAction purpose, string name, int room, long cash, bool chosen)
        {
            Station = row.Station;
            _name.text = name;
            _time.Show(row.Routed ? StationFigure.Clock(row.Seconds) : "–");
            _fuel.Show(row.Routed ? $"{row.Fuel}%" : "–");
            ShowMoney(_money, row, purpose, room, cash);
            EnableInClassList("chosen", chosen);
            EnableInClassList("off", !row.Ready);
            ButtonLock.Set(Send, row.Ready);
            if (_purpose != purpose)
            {
                _purpose = purpose;
                Mark(_sign, purpose);
            }
        }

        // What the order costs or brings: money, or as many cells as the hold still takes. A price that leads into debt looks like it.
        internal static void ShowMoney(StationFigure figure, in PlaceRow row, OrderAction purpose, int room, long cash)
        {
            figure.EnableInClassList("into-debt", purpose == OrderAction.Refuel && row.Money > Math.Max(0, cash));
            if (purpose == OrderAction.Collect)
            {
                figure.Show("kind-cargo", row.Routed ? $"+{room}" : "");
                return;
            }
            figure.Show("kind-money", row.Money is { } money ? $"${money}" : "");
        }

        internal static void Mark(VisualElement sign, OrderAction purpose)
        {
            foreach (var (action, name) in Signs)
            {
                sign.EnableInClassList(name, action == purpose);
            }
        }
    }
}