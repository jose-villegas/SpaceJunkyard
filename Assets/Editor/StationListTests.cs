using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The list on a panel of its own, with a stand-in for the flight.
    public class StationListTests
    {
        private GameObject _holder;
        private PanelSettings _settings;
        private Flight _flight;
        private StationList _list;
        private VisualElement _root;
        private readonly List<string> _heard = new();

        [SetUp]
        public void Open()
        {
            _settings = ScriptableObject.CreateInstance<PanelSettings>();
            _settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:ThemeStyleSheet", new[] { "Assets" }).First()));
            _holder = new GameObject("Station list");
            var document = _holder.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            _root = document.rootVisualElement;
            _flight = new Flight();
            _list = new StationList(_root, _flight);
            _heard.Clear();
            _list.Previewed += station => _heard.Add($"way {station.Index}");
            _list.Closed += sent => _heard.Add(sent ? "sent" : "back");
            _list.Refused += (_, row) => _heard.Add($"no {row.Station.Index}");
        }

        [TearDown]
        public void Close()
        {
            _list.Dispose();
            UnityEngine.Object.DestroyImmediate(_holder);
            UnityEngine.Object.DestroyImmediate(_settings);
        }

        [Test]
        public void TheArrowSendsAndTheNameOnlyShowsTheWay()
        {
            _list.Open(OrderAction.Sell);
            Assert.AreEqual(new[] { "S2", "S1" }, Names());
            Press("station-preview", 1);
            Assert.IsEmpty(_flight.Orders);
            Assert.IsTrue(_list.Shown);
            Press("station-send", 1);
            Assert.AreEqual(new[] { (OrderAction.Sell, 1) }, _flight.Orders);
            Assert.IsFalse(_list.Shown);
            Assert.AreEqual(new[] { "way 2", "way 1", "way 0", "sent" }, _heard, "No way is left on the map");
        }

        [Test]
        public void AnOfferThatChangedUnderTheFingerNeedsAnotherTap()
        {
            _list.Open(OrderAction.Sell);
            Touch("station-send", 0);
            _flight.Income++;
            Click("station-send", 0);
            Assert.IsEmpty(_flight.Orders);
            Assert.AreEqual("no 2", _heard.Last());
            Assert.AreEqual($"${_flight.Income}", Row(0).Q<StationFigure>(className: "kind-money").Words, "It shows the new one");
            Touch("station-send", 0);
            Click("station-send", 0);
            Assert.AreEqual(1, _flight.Orders.Count);
        }

        [Test]
        public void TheQuoteGoesBackToTheListAndTheListToThePanel()
        {
            _list.Open(OrderAction.Refuel);
            Press("station-details", 1);
            Assert.IsTrue(_list.Quotes);
            Assert.AreEqual("S1", _root.Q<Label>(className: "station-title").text);
            _list.GoBack();
            Assert.IsTrue(_list.Shown && !_list.Quotes);
            Assert.AreEqual(1, Rows().Count(row => row.ClassListContains("chosen")));
            Assert.IsTrue(Row(1).ClassListContains("chosen"), "On the same row");
            _list.GoBack();
            Assert.IsFalse(_list.Shown);
            Assert.AreEqual("back", _heard.Last());
        }

        [Test]
        public void AGreyArrowIsExplainedAndSendsNobody()
        {
            _flight.Block = PlaceBlock.LowFuel;
            _list.Open(OrderAction.Refuel);
            var send = Row(0).Send;
            Assert.IsFalse(send.enabledSelf);
            Assert.AreEqual("", Row(0).Q<StationFigure>(className: "kind-money").Words, "Nobody knows its price");
            Assert.IsTrue(_list.Explain(send));
            Assert.AreEqual("no 2", _heard.Last());
            Assert.IsFalse(_list.Explain(_list.Back), "Not a button that sends");
            Assert.IsEmpty(_flight.Orders);
        }

        [Test]
        public void ALookingListHasNoArrowsAndNoStripes()
        {
            _list.Open(OrderAction.None);
            Assert.IsTrue(Rows().All(row => row.Send.style.display == DisplayStyle.None));
            Assert.AreEqual(DisplayStyle.None, _root.Q(className: "fuel-used").style.display.value);
            Press("station-preview", 1);
            Assert.AreEqual("way 1", _heard.Last(), "The way is shown all the same");
        }

        [Test]
        public void TheStripesNeverTakeMoreThanIsAboard()
        {
            _flight.Fuel = new ShipFuel(2) { Remaining = 0.1 };
            _flight.Block = PlaceBlock.LowFuel;
            _list.Open(OrderAction.Sell);
            Assert.AreEqual(5, _root.Q(className: "fuel-left").style.width.value.value, 1e-3);
            Assert.AreEqual(100, _root.Q(className: "fuel-used").style.width.value.value, 1e-3);
        }

        // The price is 50.
        [TestCase(200, false)]
        [TestCase(50, false)]
        [TestCase(49, true)]
        [TestCase(-10, true)]
        public void APriceThatLeadsIntoDebtLooksLikeItAndStillSends(long cash, bool debt)
        {
            _flight.Cash = cash;
            _list.Open(OrderAction.Refuel);
            Assert.AreEqual(debt, Row(0).Q<StationFigure>(className: "kind-money").ClassListContains("into-debt"));
            Press("station-send", 0);
            Assert.AreEqual(1, _flight.Orders.Count);
        }

        [TestCase(0, "0:00")]
        [TestCase(59.2, "1:00")]
        [TestCase(6900, "115:00")]
        [TestCase(double.PositiveInfinity, "–")]
        [TestCase(double.NaN, "–")]
        public void ATimeIsNeverTooEarly(double seconds, string words)
        {
            Assert.AreEqual(words, StationFigure.Clock(seconds));
        }

        private List<StationListRow> Rows()
        {
            return _root.Query<StationListRow>().ToList();
        }

        private StationListRow Row(int place)
        {
            return Rows()[place];
        }

        private IEnumerable<string> Names()
        {
            return Rows().Select(row => row.Q<Label>(className: "station-name").text);
        }

        private void Press(string name, int place)
        {
            SpaceJunkyardTests.Submit(Row(place).Q<Button>(className: name));
        }

        private void Touch(string name, int place)
        {
            using var down = PointerDownEvent.GetPooled(new Event { type = EventType.MouseDown, button = 0, clickCount = 1 });
            down.target = Row(place).Q<Button>(className: name);
            _root.panel.visualTree.SendEvent(down);
        }

        // What the button does once the finger is up, without the keys, which forget the finger.
        private void Click(string name, int place)
        {
            var button = Row(place).Q<Button>(className: name);
            using var click = ClickEvent.GetPooled();
            typeof(Clickable).GetMethod("Invoke", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(button.clickable, new object[] { click });
        }

        private sealed class Flight : IStationListSource
        {
            internal readonly List<(OrderAction, int)> Orders = new();
            internal long Income = 240;
            internal PlaceBlock Block;

            public long Cash { get; set; } = 200;
            public ShipFuel Fuel { get; set; } = new(2);
            public ShipCargo Cargo { get; } = new() { Capacity = 48, Count = 24 };

            public string NameOf(Entity station)
            {
                return $"S{station.Index}";
            }

            public NativeList<PlaceOffer> Offers(OrderAction purpose)
            {
                var offers = new NativeList<PlaceOffer>(Allocator.Temp);
                foreach (var station in new[] { 1, 2 })
                {
                    offers.Add(new PlaceOffer
                    {
                        Station = new Entity { Index = station, Version = 1 }, Seconds = 300 - 100 * station, Needed = 0.2,
                        Fuel = 0.1, Price = 50, Income = Income, Block = Block
                    });
                }
                return offers;
            }

            public bool Send(OrderAction action, Entity station)
            {
                Orders.Add((action, station.Index));
                return true;
            }
        }
    }
}