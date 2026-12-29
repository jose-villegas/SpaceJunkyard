using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // What the panel of a ship has in each of its sizes, with a stand-in for the flight.
    public class ShipFrameTests
    {
        private BarePanel _panel;
        private VisualElement _host;
        private Button _rocket;
        private IconToggle _toggle;
        private ShipFrame _frame;

        [SetUp]
        public void Open()
        {
            Preferences.Store.Delete(ShipFrame.Preference);
            Preferences.Store.Delete("SpaceJunkyard.Panel.Test.usual");
            _panel = new BarePanel();
            var area = new SafeArea();
            _host = new VisualElement();
            _host.AddToClassList("fold");
            _rocket = new Button();
            _rocket.AddToClassList("fold-icon");
            foreach (var name in new[] { "closed-face", "open-face" })
            {
                var face = new VisualElement();
                face.AddToClassList(name);
                _rocket.Add(face);
            }
            _host.Add(_rocket);
            area.Add(_host);
            _panel.Root.Add(area);
            Build();
        }

        [TearDown]
        public void Close()
        {
            Leave();
            _panel.Dispose();
        }

        // The smallest phone at 130 %, a usual one at 130 and at 100 %, a tablet, and a large screen.
        [TestCase(451, 254, false, false)]
        [TestCase(650, 301, true, true)]
        [TestCase(845, 391, true, true)]
        [TestCase(1013, 635, true, true)]
        [TestCase(1600, 900, true, true)]
        [TestCase(650, 273, false, true)]
        [TestCase(650, 274, true, true)]
        [TestCase(648, 301, true, false)]
        [TestCase(649, 301, true, true)]
        public void ThePictureComesWhereItHasRoom(float width, float height, bool full, bool line)
        {
            Assert.AreEqual((full, line), ShipFrame.Heads(new Vector2(width, height)));
        }

        // The iPhone 13 mini at 130 % is the lowest screen there is.
        [TestCase(483, 241, 175)]
        [TestCase(451, 254, 188)]
        [TestCase(650, 273, 188)]
        [TestCase(650, 274, 210)]
        public void TheOpenPanelEndsBelowTheMoney(float width, float height, float panel)
        {
            var area = new Vector2(width, height);
            Assert.AreEqual(panel, ShipFrame.Height(area));
            Assert.GreaterOrEqual(ShipRoom.Room(area, panel), 0);
        }

        // One message takes 54. Where there is less, either the panel gives way or the message waits.
        [TestCase(451, 254, 188, 2)]
        [TestCase(586, 330, 210, 56)]
        [TestCase(845, 391, 210, 117)]
        [TestCase(1600, 900, 210, 606)]
        public void TheMessagesHaveWhatThePanelLeaves(float width, float height, float panel, float room)
        {
            Assert.AreEqual(room, ShipRoom.Room(new Vector2(width, height), panel));
        }

        [Test]
        public void TheRocketGoesFromTheOpenPanelToALineAndToItself()
        {
            Assert.AreEqual("panel-head ship-commands frame-switch", Seen());
            Press(_rocket);
            Assert.AreEqual("panel-head ship-commands", Seen());
            Press(_rocket);
            Assert.AreEqual("", Seen());
            Press(_rocket);
            Assert.AreEqual("panel-head ship-commands frame-switch", Seen());
        }

        [Test]
        public void TheEntryIsRememberedAndALineAlwaysHasCommands()
        {
            Press("ship-to-details");
            Assert.AreEqual("panel-head readings frame-switch", Seen());
            Assert.IsTrue(_frame.ReadingsShown);
            Press(_rocket);
            Assert.AreEqual("panel-head ship-commands", Seen());
            Assert.IsFalse(_frame.ReadingsShown);
            Press(_rocket);
            Press(_rocket);
            Assert.AreEqual("panel-head readings frame-switch", Seen(), "As it was left");
            Leave();
            Build();
            Assert.AreEqual("panel-head readings frame-switch", Seen(), "In the next game too");
        }

        [Test]
        public void TheListTakesThePlaceOfEverythingAndGivesItBack()
        {
            Press(_rocket);
            _frame.OpenList(OrderAction.Refuel);
            Assert.AreEqual("station-list", Seen());
            Assert.IsFalse(_frame.StateShown);
            Press(_frame.List.Back);
            Assert.AreEqual("panel-head ship-commands", Seen(), "The line that it came from");
            _frame.OpenList(OrderAction.Sell);
            Press(_rocket);
            Assert.IsFalse(_frame.List.Shown);
            Assert.AreEqual("", Seen(), "The rocket goes on from the line");
        }

        [Test]
        public void ACommandIsOnlyATapOnTheListOfItsStations()
        {
            var chosen = new List<OrderAction>();
            _frame.Commands.Chosen += chosen.Add;
            var orders = new[] { OrderAction.Refuel, OrderAction.Refit, OrderAction.Collect, OrderAction.Sell };
            var buttons = _host.Query<Button>(className: "ship-command").ToList();
            Assert.AreEqual(orders, buttons.Select(_frame.Commands.OrderOf), "As they are read");
            Assert.AreEqual(OrderAction.None, _frame.Commands.OrderOf(_rocket));
            buttons.ForEach(Press);
            Assert.AreEqual(orders, chosen);
            _frame.Commands.Allow(OrderAction.Sell, false);
            Assert.AreEqual(new[] { true, true, true, false }, buttons.Select(button => button.enabledSelf));
        }

        private void Build()
        {
            _toggle = new IconToggle(_host, "Test", PanelSize.Open, true);
            _frame = new ShipFrame(_host, _toggle, new Flight());
        }

        private void Leave()
        {
            _frame.Dispose();
            _toggle.Dispose();
        }

        // What is there, by its class.
        private string Seen()
        {
            return string.Join(" ", _host.Q(className: "frame-body").Children().Where(part => part.style.display != DisplayStyle.None)
                .Select(part => part.GetClasses().First(name => !name.StartsWith("unity-") && !name.EndsWith("-head") || name == "panel-head")));
        }

        private void Press(string name)
        {
            Press(_host.Q<Button>(className: name));
        }

        private static void Press(Button button)
        {
            SpaceJunkyardTests.Submit(button);
        }

        private sealed class Flight : IStationListSource
        {
            public ShipFuel Fuel => new(2);
            public ShipCargo Cargo => new() { Capacity = 24 };
            public long Cash => 0;

            public string NameOf(Entity station)
            {
                return "";
            }

            public NativeList<PlaceOffer> Offers(OrderAction purpose)
            {
                return new NativeList<PlaceOffer>(Allocator.Temp);
            }

            public bool Send(OrderAction action, Entity station)
            {
                return false;
            }
        }
    }
}
