using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // What the list has to know of the flight, and how it sends the ship.
    internal interface IStationListSource
    {
        ShipFuel Fuel { get; }
        ShipCargo Cargo { get; }
        long Cash { get; }
        string NameOf(Entity station);
        // The same in every game, unlike the entity. Empty for one that is gone.
        string KeyOf(Entity station);
        // As of now, and without any trips for no order. Whoever asks disposes of the list.
        NativeList<PlaceOffer> Offers(OrderAction purpose);
        bool Send(OrderAction action, Entity station);
    }

    // The stations for one order. The arrow sends the ship on exactly what its row showed as the
    // finger came down. If that has changed since, the row shows the new offer and waits for another tap.
    internal sealed class StationList : IDisposable
    {
        // While it is open its figures follow this often, in milliseconds of real time.
        internal const long Milliseconds = 250;

        private readonly IStationListSource _source;
        private readonly PlaceRows _places = new();
        private readonly List<StationListRow> _rows = new();
        private readonly VisualElement _panel;
        private readonly Label _title;
        private readonly ClayBar _bar = new("fuel", true);
        private readonly Label _aboard;
        private readonly ListTouch _touch;
        private readonly ScrollView _list = new() { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        private readonly VisualElement _quote;
        private readonly StationFigure _quoteTime = new("kind-time");
        private readonly StationFigure _quoteFuel = new("kind-fuel");
        private readonly StationFigure _quoteBasis = new("kind-money");
        private readonly StationFigure _quoteMoney = new("kind-money");
        private readonly VisualElement _foot;
        private readonly StationFigure _cargo = new("kind-cargo");
        private readonly VisualElement _sort;
        private readonly Button[] _sorts;
        private readonly ChoiceRow _choice;
        private readonly Button _commit;
        private readonly IVisualElementScheduledItem _updates;
        private ILocalizer _text;
        // What the row or the quote showed as the finger came down.
        private PlaceRow? _seen;

        internal Button Back { get; }
        internal bool Shown { get; private set; }
        internal bool Quotes { get; private set; }
        internal OrderAction Purpose => _places.Purpose;

        // The station whose way is to be shown, or none.
        internal event Action<Entity> Previewed;
        // It closes: true once the ship has its order.
        internal event Action<bool> Closed;
        // Why not is up to the listener, who knows the words.
        internal event Action<Button, PlaceRow> Refused;

        internal StationList(VisualElement host, IStationListSource source)
        {
            _source = source;
            _panel = Part(host, "station-list");
            _panel.pickingMode = PickingMode.Position;
            _panel.style.display = DisplayStyle.None;

            _list.AddToClassList("station-rows");
            _list.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            _panel.Add(_list);
            _touch = new ListTouch(_list, () => _list.contentContainer.layout.height > _list.contentViewport.layout.height + 0.5f);

            // Over the rows: the shadow of its button falls on them and on their soft end.
            var head = Part(_panel, "station-head");
            Back = Press(head, "station-back", GoBack);
            Back.AddToClassList("plain");
            var readout = Part(head, "station-readout");
            _title = Words(readout, "station-title");
            var tank = Part(readout, "station-tank");
            tank.AddToClassList("kind-fuel");
            Part(tank, "icon");
            tank.Add(_bar);
            _aboard = Words(tank, "station-aboard");

            _quote = Part(_panel, "station-quote");
            Pair(_quoteTime, _quoteFuel);
            Pair(_quoteBasis, _quoteMoney);

            _foot = Part(_panel, "station-foot");
            _foot.Add(_cargo);
            _sort = Part(_foot, "station-sort");
            _sorts = new[] { SortButton(PlaceSort.Time), SortButton(PlaceSort.Fuel) };
            _choice = new ChoiceRow(_sort, _sorts);
            _commit = Press(_foot, "station-commit", null);
            _commit.AddToClassList("does-go");
            Watch(_commit, () => _places.Chosen);

            _updates = _panel.schedule.Execute(Refresh).Every(Milliseconds);
            _updates.Pause();
        }

        public void Dispose()
        {
            _updates.Pause();
            _choice.Dispose();
            _touch.Dispose();
            _panel.RemoveFromHierarchy();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            Back.tooltip = text.Get("menu.back");
            _sorts[0].tooltip = text.Get("hud.time");
            _sorts[1].tooltip = text.Get("hud.fuel");
            if (Shown)
            {
                Show();
            }
        }

        internal void Open(OrderAction purpose)
        {
            using (var offers = _source.Offers(purpose))
            {
                _places.Open(purpose, offers.AsArray(), _source.Fuel.Capacity);
            }
            Quotes = false;
            Shown = true;
            _seen = null;
            _panel.style.display = DisplayStyle.Flex;
            _list.scrollOffset = default;
            Show();
            _updates.Resume();
            Previewed?.Invoke(_places.Chosen);
        }

        // From the quote to the list, and from there to where it was opened.
        internal void GoBack()
        {
            if (Quotes)
            {
                Quotes = false;
                Show();
                Reveal();
                return;
            }
            Close(false);
        }

        internal void Close(bool sent = false)
        {
            if (!Shown)
            {
                return;
            }
            Shown = Quotes = false;
            _seen = null;
            _updates.Pause();
            _panel.style.display = DisplayStyle.None;
            Previewed?.Invoke(Entity.Null);
            Closed?.Invoke(sent);
        }

        // A tap on a grey arrow. False if it was another button.
        internal bool Explain(VisualElement control)
        {
            if (!Shown || control is not Button button || button != _commit && !_touch.Meant)
            {
                return false;
            }
            var station = button == _commit ? _places.Chosen : _rows.Find(row => row.Send == button)?.Station ?? Entity.Null;
            var place = _places.Find(station);
            if (place < 0)
            {
                return false;
            }
            Refused?.Invoke(button, _places.Rows[place]);
            return true;
        }

        internal void Refresh()
        {
            if (!Shown)
            {
                return;
            }
            using (var offers = _source.Offers(Purpose))
            {
                _places.Update(offers.AsArray(), _source.Fuel.Capacity);
            }
            Show();
        }

        private void Show()
        {
            var room = Math.Max(0, _source.Cargo.Capacity - _source.Cargo.Count);
            while (_rows.Count < _places.Rows.Count)
            {
                AddRow();
            }
            for (var i = 0; i < _rows.Count; i++)
            {
                var used = i < _places.Rows.Count;
                _rows[i].style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                if (used)
                {
                    var row = _places.Rows[i];
                    _rows[i].Show(row, Purpose, _source.NameOf(row.Station), room, _source.Cash, row.Station == _places.Chosen);
                }
            }
            var chosen = _places.Find(_places.Chosen);
            var fuel = _source.Fuel;
            var aboard = fuel.Capacity > 0 ? (int)(100 * fuel.Remaining / fuel.Capacity + 1e-8) : 0;
            _aboard.text = $"{aboard}%";
            _bar.Show(aboard, chosen >= 0 ? _places.Rows[chosen].Fuel : 0);
            _cargo.Show($"{_source.Cargo.Count}/{_source.Cargo.Capacity}");
            _panel.EnableInClassList("quotes", Quotes);
            for (var i = 0; i < _sorts.Length; i++)
            {
                _sorts[i].EnableInClassList("chosen", i == (int)_places.Sort);
            }
            _choice.Choose((int)_places.Sort);
            _title.text = Quotes ? _source.NameOf(_places.Chosen) : Title();
            _commit.text = Title();
            if (chosen >= 0)
            {
                ShowQuote(_places.Rows[chosen], room);
            }
        }

        private void ShowQuote(in PlaceRow row, int room)
        {
            _quoteTime.Show(row.Routed ? StationFigure.Clock(row.Seconds) : "–");
            _quoteFuel.Show(row.Routed ? $"{row.Fuel}%" : "–");
            StationListRow.ShowMoney(_quoteMoney, row, Purpose, room, _source.Cash);
            if (Purpose == OrderAction.Refuel)
            {
                _quoteBasis.Show("kind-money", StationFigure.Rate(row.Rate));
            }
            else
            {
                _quoteBasis.Show("kind-cargo", Purpose == OrderAction.Sell
                    ? $"{_source.Cargo.Count}" : $"{_source.Cargo.Count}/{_source.Cargo.Capacity}");
            }
            ButtonLock.Set(_commit, row.Ready);
        }

        private string Title()
        {
            return _text?.Get(Purpose switch
            {
                OrderAction.Collect => "hud.collect",
                OrderAction.Sell => "hud.sell",
                OrderAction.Refuel => "hud.refuel",
                _ => "hud.refit"
            }) ?? "";
        }

        private void AddRow()
        {
            var row = new StationListRow();
            _rows.Add(row);
            _list.Add(row);
            ClayFaces.Dress(row);
            foreach (var button in new[] { row.Preview, row.Details, row.Send })
            {
                _touch.Watch(button);
            }
            row.Preview.clicked += () => Choose(row.Station, false);
            row.Details.clicked += () => Choose(row.Station, true);
            Watch(row.Send, () => row.Station);
        }

        private void Choose(Entity station, bool quotes)
        {
            // A tap that only stops the list chooses nothing.
            if (!_touch.Meant)
            {
                return;
            }
            Quotes = quotes;
            _places.Choose(station);
            Show();
            Previewed?.Invoke(_places.Chosen);
        }

        private void Reveal()
        {
            if (_rows.Find(row => row.Station == _places.Chosen) is { } row)
            {
                _panel.schedule.Execute(() =>
                {
                    if (row.panel != null)
                    {
                        _list.ScrollTo(row);
                    }
                });
            }
        }

        // Remembers the offer under the finger. Keys have none, so they take what stands there.
        private void Watch(Button button, Func<Entity> station)
        {
            button.RegisterCallback<PointerDownEvent>(_ => _seen = Row(station()), TrickleDown.TrickleDown);
            button.RegisterCallback<NavigationSubmitEvent>(_ => _seen = null, TrickleDown.TrickleDown);
            button.clicked += () => GameSound.Press(() => Send(button, _seen ?? Row(station())));
        }

        private PlaceRow? Row(Entity station)
        {
            var place = _places.Find(station);
            return place < 0 ? null : _places.Rows[place];
        }

        private void Send(Button button, PlaceRow? shown)
        {
            _seen = null;
            if (shown is not { } seen || button != _commit && !_touch.Meant)
            {
                return;
            }
            Refresh();
            if (_places.Agrees(seen) && _source.Send(Purpose, seen.Station))
            {
                Close(true);
                return;
            }
            Refused?.Invoke(button, Row(seen.Station) ?? seen);
        }

        private Button SortButton(PlaceSort sort)
        {
            var button = Press(_sort, sort == PlaceSort.Time ? "sort-time" : "sort-fuel", () =>
            {
                _places.SortBy(sort);
                Show();
            });
            button.AddToClassList("choice");
            return button;
        }

        private void Pair(VisualElement left, VisualElement right)
        {
            var line = Part(_quote, "station-pair");
            line.Add(left);
            line.Add(right);
        }

        private static Button Press(VisualElement parent, string name, Action pressed)
        {
            var button = pressed == null ? new Button() : new Button(pressed);
            button.AddToClassList(name);
            parent.Add(button);
            return button;
        }

        private static Label Words(VisualElement parent, string name)
        {
            var words = new Label { pickingMode = PickingMode.Ignore };
            words.AddToClassList(name);
            parent.Add(words);
            return words;
        }

        private static VisualElement Part(VisualElement parent, string name)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(name);
            parent.Add(part);
            return part;
        }
    }
}
