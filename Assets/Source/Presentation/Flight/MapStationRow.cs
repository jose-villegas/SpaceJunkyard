using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // One station to read: what it does, its name and what it asks or pays, and below that a wait if there is one. All of it is one button,
    // which opens the details.
    internal sealed class MapStationRow : Button
    {
        private readonly VisualElement _sign = Part("station-bead");
        private readonly Label _name = new() { pickingMode = PickingMode.Ignore };
        private readonly StationFigure _figure = new("kind-money");
        private readonly VisualElement _below = Part("station-trip");
        private readonly StationFigure _wait = new("kind-time");

        internal Entity Station { get; private set; }

        internal MapStationRow()
        {
            AddToClassList("station-row");
            AddToClassList("map-station");
            AddToClassList(ButtonRole.Plain);
            var left = Part("map-station-sign");
            left.Add(_sign);
            Add(left);
            var words = Part("map-station-words");
            var offer = Part("station-offer");
            _name.AddToClassList("station-name");
            offer.Add(_name);
            offer.Add(_figure);
            words.Add(offer);
            _below.Add(_wait);
            words.Add(_below);
            Add(words);
        }

        // Every second one lies in a well, so that long lines are easy to follow.
        internal void Show(in PlaceRow row, string name, bool well)
        {
            Station = row.Station;
            _name.text = name;
            var role = RoleOf(row.Roles);
            StationListRow.Mark(_sign, role);
            ShowFigure(_figure, row, role);
            var wait = role == OrderAction.Collect ? row.Wait : null;
            _below.style.display = wait != null ? DisplayStyle.Flex : DisplayStyle.None;
            _wait.Show(wait is { } seconds ? StationFigure.Clock(seconds) : "");
            EnableInClassList("well", well);
            EnableInClassList("off", row.Block == PlaceBlock.Closed);
        }

        // The first thing it does. A place that does nothing has only its pocket.
        internal static OrderAction RoleOf(StationRoles roles)
        {
            return (roles & StationRoles.Refuels) != 0 ? OrderAction.Refuel :
                (roles & StationRoles.Buys) != 0 ? OrderAction.Sell : OrderAction.Collect;
        }

        private static void ShowFigure(StationFigure figure, in PlaceRow row, OrderAction role)
        {
            figure.Show(role == OrderAction.Collect ? "kind-cargo" : "kind-money", Figure(row, role));
        }

        internal static string Figure(in PlaceRow row, OrderAction role)
        {
            return role switch
            {
                OrderAction.Refuel => StationFigure.Rate(row.Rate),
                OrderAction.Sell => $"+${row.CellPrice}",
                _ => $"{row.Cells}"
            };
        }

        private static VisualElement Part(string name)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(name);
            return part;
        }
    }
}
