using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // One station in full: picture, name and role, then a reading for each thing it does. What the player can do there will stand below.
    internal sealed class MapStationDetails : IDisposable
    {
        private readonly ScrollView _panel = new() { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        private readonly PanelHead _head;
        private readonly VisualElement _readings = new() { pickingMode = PickingMode.Ignore };
        private readonly ReadingRow _fuel;
        private readonly ReadingRow _price;
        private readonly ReadingRow _cells;
        private readonly ReadingRow _wait;
        private ILocalizer _text;
        private int _shown;

        internal VisualElement Panel => _panel;
        internal Button Back { get; }

        internal MapStationDetails(VisualElement host, Action back)
        {
            _panel.AddToClassList("map-place");
            _panel.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            // Only a note below the panel ever leaves it less room than it needs.
            EdgeFades.Watch(_panel);
            host.Add(_panel);
            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.AddToClassList("map-place-head");
            _panel.Add(top);
            Back = new Button(back);
            Back.AddToClassList("station-back");
            Back.AddToClassList("plain");
            top.Add(Back);
            _head = new PanelHead(top);
            _readings.AddToClassList("readings");
            _panel.Add(_readings);
            _fuel = Reading("fuel", "kind-money");
            _price = Reading("cargo", "kind-money");
            _cells = Reading("cargo", "kind-cargo");
            _wait = Reading("time", "kind-time");
        }

        public void Dispose()
        {
            foreach (var reading in new[] { _fuel, _price, _cells, _wait })
            {
                reading.Dispose();
            }
            _head.Dispose();
            _panel.RemoveFromHierarchy();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            Back.tooltip = text.Get("menu.back");
            _fuel.Label.text = text.Get("hud.fuel");
            _price.Label.text = text.Get("hud.perCell");
            _cells.Label.text = text.Get("hud.cells");
            _wait.Label.text = text.Get("hud.waitTime");
        }

        internal void Show(in PlaceRow row, string name)
        {
            var role = MapStationRow.RoleOf(row.Roles);
            _head.ShowStation(name, role, _text.Get(role switch
            {
                OrderAction.Refuel => "hud.placeDepot",
                OrderAction.Sell => "hud.placeBuyer",
                _ => "hud.placeDebris"
            }));
            var pocket = role == OrderAction.Collect;
            _shown = 0;
            Say(_fuel, (row.Roles & StationRoles.Refuels) != 0, MapStationRow.Figure(row, OrderAction.Refuel));
            Say(_price, (row.Roles & StationRoles.Buys) != 0, MapStationRow.Figure(row, OrderAction.Sell));
            Say(_cells, pocket, MapStationRow.Figure(row, OrderAction.Collect));
            Say(_wait, pocket && row.Wait != null, StationFigure.Clock(row.Wait ?? 0));
        }

        private void Say(ReadingRow reading, bool known, string words)
        {
            // On the smallest screen the folded fleet lies beside every row but the first.
            reading.Panel.EnableInClassList("lower", known && _shown > 0);
            _shown += known ? 1 : 0;
            reading.Panel.style.display = known ? DisplayStyle.Flex : DisplayStyle.None;
            reading.Show(words, null, 0);
        }

        // Neither a price nor a wait has a gauge. The number has the colour of what it counts, not that of its row.
        private ReadingRow Reading(string kind, string figure)
        {
            var reading = new ReadingRow(_readings, kind);
            // The ship's own rows have these names.
            (reading.Panel.name, reading.Label.name, reading.Value.name, reading.Bar.Fill.name) = ("", "", "", "");
            reading.Bar.style.display = DisplayStyle.None;
            reading.Value.AddToClassList(figure);
            return reading;
        }
    }
}
