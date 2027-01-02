using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public sealed class FlightRefusalTests
    {
        [TestCase(20, 1, 25.4f, true)]
        [TestCase(20.1f, 1, 25.4f, false)]
        [TestCase(10, 2, 25.4f, true)]
        [TestCase(0, 1, 0, false)]
        public void CueDistanceUsesThePanelScaleAndRequiresKnownDpi(float gap, float scale, float dpi, bool near)
        {
            Assert.AreEqual(near, ReasonLink<OrderBlock>.IsNear(gap, scale, dpi));
        }

        [TestCase(3.9, true)]
        [TestCase(4.0, false)]
        public void TheRepeatWindowUsesFourRealSeconds(double seconds, bool repeats)
        {
            Assert.AreEqual(repeats, ReasonLink<OrderBlock>.Repeated(seconds, 0));
        }

        [Test]
        public void TheTopRowWinsAndTheLowerRowStaysAsCloseToCentreAsItCan()
        {
            var safe = new Rect(0, 0, 500, 300);
            var size = new Vector2(220, 48);
            var money = new Rect(8, 8, 120, 48);
            var clock = new Rect(330, 8, 162, 48);
            var map = new Rect(292, 62, 200, 104);
            Assert.IsTrue(ScreenToast.TrySeat(safe, new[] { money }, size, 8, out var centre));
            Assert.AreEqual(140, centre.x);
            Assert.IsFalse(ScreenToast.TrySeat(safe, new[] { money, clock, map }, size, 8, out _));
            Assert.IsTrue(ScreenToast.TrySeat(safe, new[] { money, clock, map }, size, 64, out var lower));
            Assert.AreEqual(new Rect(64, 64, 220, 48), lower);
        }
    }

    public partial class ShipyardTests
    {
        // The state is close by while the ship is busy, so it beats first. All else is said in words at once.
        [UnityTest]
        public IEnumerator Flight_AGreyOrderHasOneAnswerAndABusyShipBeatsItsStateFirst()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var phone = FlightScreens().Single(each => each.Name == "Pixel 9 Pro" && each.Size == 100);
            var savedSize = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 100) : (int?)null;
            var orders = World.World.Unmanaged.GetExistingUnmanagedSystem<CollectionSystem>();
            try
            {
                yield return UseFlightScreen(phone, resources);
                var sell = _flight.Q<Button>("sell");
                yield return Within(5, () => Shown(sell) && !sell.enabledSelf);
                yield return LayoutSettles();
                var toast = _flight.Q<PopUp>("screen-toast");
                var clicks = 0;
                sell.clicked += () => clicks++;
                for (var tap = 0; tap < 2; tap++)
                {
                    TapRefusal(sell);
                    Assert.IsTrue(toast.Shown);
                    Assert.AreEqual("Collect cells before selling", toast.Q<RoleText>(className: "words").Words);
                }
                Assert.AreEqual(1, _flight.Query<PopUp>(name: "screen-toast").ToList().Count);
                Assert.AreEqual(0, clicks);
                Assert.IsFalse(_flight.Query(className: "station-list").Where(Shown).ToList().Any(), "It opens no list");
                toast.Leave(MessageEnd.SentAway, true);

                World.World.Unmanaged.ResolveSystemStateRef(orders).Enabled = false;
                SetPhase(ship, CollectionPhase.Searching);
                World.World.GetExistingSystemManaged<SalvageHudSystem>().Update();
                var beat = PulseOf("_statusBeat");
                foreach (var (size, name) in new[] { (PanelSize.Open, "collect"), (PanelSize.Line, "refit") })
                {
                    yield return Fold(resources, "ship-toggle", size);
                    yield return Within(5, () => !beat.Moving);
                    TapRefusal(_flight.Q(name));
                    Assert.IsTrue(beat.Moving && !toast.Shown, $"{size}: the state suffices on the first tap");
                    TapRefusal(_flight.Q(name));
                    Assert.IsTrue(toast.Shown, $"{size}: the second one has words");
                    Assert.AreEqual("Finishing its order first", toast.Q<RoleText>(className: "words").Words);
                    toast.Leave(MessageEnd.SentAway, true);
                }
            }
            finally
            {
                World.World.Unmanaged.ResolveSystemStateRef(orders).Enabled = true;
                LeaveFlightScreen(settings, savedSize);
            }
        }

        // Its row knows the fuel for both ways, and so does the answer.
        [UnityTest]
        public IEnumerator Flight_AGreyArrowSaysHowMuchFuelTheTripTakes()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            SetFuel(ship, 0.01);
            yield return LayoutSettles();
            PressFlight("collect");
            yield return LayoutSettles();
            var rows = _flight.Query<StationListRow>().Where(Shown).ToList();
            Assert.IsFalse(rows[0].Send.enabledSelf || rows[1].Send.enabledSelf);
            TapRefusal(rows[0].Send);
            var toast = _flight.Q<PopUp>("screen-toast");
            Assert.IsTrue(toast.Shown);
            StringAssert.IsMatch(@"^Fuel · .+: \d+%$", toast.Q<RoleText>(className: "words").Words);
            Assert.IsTrue(Shown(_flight.Q(className: "station-list")), "The list stays");
            // In a smaller tank the same way takes a larger share, so the next arrow has other words. They do not cut off the first ones,
            // and Back takes away what is there.
            var said = toast.Q<RoleText>(className: "words").Words;
            toast.Kept = true;
            var need = rows[1].Query<Label>().ToList().Select(label => label.text).ToArray();
            World.SetComponentData(ship, new ShipFuel(World.GetComponentData<ShipFuel>(ship).Capacity / 2) { Remaining = 0.01 });
            yield return Within(3, () => !rows[1].Query<Label>().ToList().Select(label => label.text).SequenceEqual(need));
            TapRefusal(rows[1].Send);
            Assert.AreEqual((true, said), (toast.Shown, toast.Q<RoleText>(className: "words").Words), "The first one is still there");
            SpaceJunkyardTests.Submit(_flight.Q<Button>(className: "station-back"));
            Assert.IsFalse(toast.Shown, "Back leaves what an arrow said");
            yield return Within(5, () => !toast.Running);

            // What the game says itself is not about a row, though a grey arrow was tapped here too.
            PressFlight("collect");
            yield return LayoutSettles();
            TapRefusal(_flight.Query<StationListRow>().Where(Shown).First().Send);
            Assert.IsTrue(toast.Shown);
            toast.Leave(MessageEnd.SentAway, true);
            yield return Within(5, () => !toast.Running);
            FlightToast().Tell(MessageLevel.Error, "Can't save", _ => { });
            Assert.IsTrue(toast.Shown);
            SpaceJunkyardTests.Submit(_flight.Q<Button>(className: "station-back"));
            Assert.IsTrue(_flight.Q(className: "station-list").style.display == DisplayStyle.None, "It closed");
            Assert.IsTrue(toast.Shown, "Back takes the warning away");
        }

        [UnityTest]
        public IEnumerator Flight_AStatusBeatFinishesWhileTheBusyShipStartsCollecting()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var world = World.World;
            var collection = world.GetExistingSystem<CollectionSystem>();
            var collecting = world.Unmanaged.ResolveSystemStateRef(collection).Enabled;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = false;
                world.Unmanaged.ResolveSystemStateRef(collection).Enabled = false;
                SetPhase(ship, CollectionPhase.Searching);
                var button = _flight.Q<Button>("collect");
                yield return Within(5, () => Shown(button) && !button.enabledSelf);
                yield return LayoutSettles();
                var pulse = PulseOf("_statusBeat");
                TapRefusal(button);
                Assert.IsTrue(pulse.Moving);

                var bridge = world.GetExistingSystemManaged<SalvageHudSystem>();
                SetPhase(ship, CollectionPhase.Collecting);
                bridge.Update();
                Assert.IsTrue(pulse.Moving, "new words still say that the ship is busy");
                SetPhase(ship, CollectionPhase.Idle);
                bridge.Update();
                Assert.IsFalse(pulse.Moving, "the reason has ended");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                world.Unmanaged.ResolveSystemStateRef(collection).Enabled = collecting;
            }
        }

        [UnityTest]
        public IEnumerator Flight_AFullOrStoppedShipExplainsItsGreyOrdersAndRefitWithoutOpeningTheYard()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var toast = _flight.Q<PopUp>("screen-toast");
            var world = World.World;
            var collection = world.GetExistingSystem<CollectionSystem>();
            var collecting = world.Unmanaged.ResolveSystemStateRef(collection).Enabled;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = true;
                yield return SetCells(ship, World.GetComponentData<ShipCargo>(ship).Capacity);
                var collect = _flight.Q<Button>("collect");
                yield return Within(5, () => Shown(collect) && !collect.enabledSelf);
                yield return LayoutSettles();
                Assert.AreEqual("Hold full", _flight.Q<Label>("status").text);
                Assert.IsTrue(_flight.Q("sell").enabledSelf);
                TapRefusal(collect);
                Assert.AreEqual("The hold is full. Sell first", toast.Q<RoleText>(className: "words").Words);

                toast.Leave(MessageEnd.SentAway, true);
                world.Unmanaged.ResolveSystemStateRef(collection).Enabled = false;
                SetPhase(ship, CollectionPhase.PausedPickup);
                yield return SetCharge(ship, 0);
                TapRefusal(collect);
                Assert.AreEqual("The battery recharges in sunlight", toast.Q<RoleText>(className: "words").Words);
                Assert.AreEqual(CollectionPhase.PausedPickup, World.GetComponentData<Collector>(ship).Phase);
                Assert.IsFalse(World.GetComponentData<CollectRequest>(ship).Pending);
                Assert.IsFalse(Panel().Readings.Energy.Beat.Moving);

                toast.Leave(MessageEnd.SentAway, true);
                var order = World.GetComponentData<Collector>(ship);
                order.Finish();
                order.Berthed = true;
                World.SetComponentData(ship, order);
                yield return SetCells(ship, 0);
                var bridge = World.World.GetExistingSystemManaged<SalvageHudSystem>();
                bridge.Update();
                var refit = _flight.Q<Button>("refit");
                yield return Within(5, () => Shown(refit) && !refit.enabledSelf);
                TapRefusal(refit);
                Assert.IsTrue(toast.Shown);
                Assert.AreEqual("The battery recharges in sunlight", toast.Q<RoleText>(className: "words").Words);
                using var bays = World.CreateEntityQuery(typeof(SpaceJunkyard.World.Ships.RefitBay));
                Assert.IsTrue(bays.IsEmpty);
            }
            finally
            {
                world.Unmanaged.ResolveSystemStateRef(collection).Enabled = collecting;
                UiMotion.Reduced = reduced;
            }
        }

        [UnityTest]
        public IEnumerator Flight_AReceiptYieldsToAWarningAndTheToastStaysPutDuringASwipe()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var savedSize = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 100) : (int?)null;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = false;
                yield return OpenCrowdedReceipt(resources);
                var receipt = Lines().Single();
                var place = receipt.parent;
                var (safe, free) = (_flight.Q<SafeArea>(), FlightToast().SideRoom);
                // The followed ship is everywhere, so only the receipt can make room.
                FlightToast().SideRoom = () => receipt.Shown ? (default, safe.worldBound, true) : free();
                var closing = 0;
                place.RegisterCallback<TransitionStartEvent>(evt =>
                {
                    if (evt.target == place && evt.stylePropertyNames.Contains(new StylePropertyName("height")))
                    {
                        closing++;
                    }
                });
                Assert.GreaterOrEqual(place.layout.height, receipt.layout.height, "the receipt fits at its measured height");

                var presenter = FlightToast();
                var message = _flight.Q<PopUp>("screen-toast");
                var shown = new List<string>();
                message.Comes += () => shown.Add(message.Q<RoleText>(className: "words").Words);
                const string warning = "The battery recharges in sunlight";
                Assert.IsTrue(presenter.Say(MessageLevel.Warning, warning, () => true));
                Assert.IsTrue(!receipt.Shown && receipt.Running, "the receipt is on its way out");
                Assert.IsFalse(presenter.Say(MessageLevel.Info, "Collect cells before selling"));
                Assert.IsFalse(message.Shown);

                yield return Within(3, () => message.Shown);
                CollectionAssert.AreEqual(new[] { warning }, shown);
                yield return Within(3, () => !receipt.Running && place.layout.height <= 0.5f);
                Assert.Greater(closing, 0, "the receipt's place closes with a height transition");

                // A ship crossing the already free seat is no reason to hide or move a visible answer.
                yield return LayoutSettles();
                var seat = message.parent.layout;
                var room = presenter.SideRoom().Value;
                presenter.SideRoom = () => (room.Space, _flight.Q<SafeArea>().worldBound, room.TwoLines);
                var clock = _flight.Q("simulation-panel");
                var width = clock.layout.width;
                clock.style.width = width - 4;
                yield return LayoutSettles();
                Assert.Less(clock.layout.width, width, "the panel change asks for a seat check");
                Assert.IsTrue(message.Shown);
                Assert.AreEqual(seat, message.parent.layout);
                Assert.AreEqual(PaletteTests.Named("panel"), (Color32)ClayFaces.Colour(message).Value);

                var toast = message.worldBound;
                var at = toast.center;
                var aside = at + Vector2.left * 80;
                Touch(0, at, TouchPhase.Began);
                Touch(0, aside, TouchPhase.Moved);
                Assert.AreEqual(toast, message.worldBound, "the clay stays in its seat during the swipe");
                Touch(0, aside, TouchPhase.Ended);
                var panel = _flight.Q("selection-panel");
                Assert.AreEqual(PanelSize.Line, SizeOf(panel), "the panel left its room to the answer");
                Assert.IsFalse(message.Shown, "the swipe still dismisses the answer");
                yield return Within(3, () => SizeOf(panel) == PanelSize.Open);
            }
            finally
            {
                UiMotion.Reduced = reduced;
                LeaveFlightScreen(settings, savedSize);
            }
        }

        [UnityTest]
        public IEnumerator Flight_AWarningRefreshesFromEitherButtonAndNeverQueuesAnAnswer()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var savedSize = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 100) : (int?)null;
            var reduced = UiMotion.Reduced;
            var ship = Ship(World);
            HoldBattery(ship);
            try
            {
                UiMotion.Reduced = true;
                var phone = FlightScreens().Single(each => each.Name == "Pixel 9 Pro" && each.Size == 100);
                yield return UseFlightScreen(phone, resources);
                yield return SetCharge(ship, 0);
                var collect = _flight.Q<Button>("collect");
                var sell = _flight.Q<Button>("sell");
                yield return Within(5, () => Shown(collect) && !collect.enabledSelf && !sell.enabledSelf);
                yield return LayoutSettles();
                var message = _flight.Q<PopUp>("screen-toast");
                var shown = new List<string>();
                message.Comes += () => shown.Add(message.Q<RoleText>(className: "words").Words);
                const string warning = "The battery recharges in sunlight";
                const string latest = "Collect cells before selling";
                TapRefusal(collect);
                Assert.IsTrue(message.Shown);
                yield return LayoutSettles();
                for (var i = 0; i < 8; i++)
                {
                    message.Pass(0.25);
                }
                var before = message.SecondsLeft;
                TapRefusal(sell);
                Assert.Greater(message.SecondsLeft, before, "the same words from Sell restart the reading time");
                CollectionAssert.AreEqual(new[] { warning }, shown, "the warning stays in place");

                var energy = World.GetComponentData<ShipEnergy>(ship);
                energy.Remaining = energy.Capacity;
                World.SetComponentData(ship, energy);
                TapRefusal(sell);
                CollectionAssert.AreEqual(new[] { warning }, shown, "different words cannot cut off the warning");
                for (var i = 0; i < 80 && message.Shown; i++)
                {
                    message.Pass(0.25);
                }
                Assert.IsTrue(!message.Shown && message.Running, "the warning is still fading out");
                CollectionAssert.AreEqual(new[] { warning }, shown, "the suppressed answer never arrives");
                TapRefusal(sell);
                Assert.IsTrue(message.Shown, "a tap during the fade has its own answer");
                CollectionAssert.AreEqual(new[] { warning, latest }, shown);
            }
            finally
            {
                UiMotion.Reduced = reduced;
                LeaveFlightScreen(settings, savedSize);
            }
        }

        [UnityTest]
        public IEnumerator Flight_AWarningKeepsItsReadingTimeWhenAPanelTakesItsSeat()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var safe = _flight.Q<SafeArea>();
            var clock = _flight.Q("simulation-panel");
            var width = clock.style.width;
            var height = clock.style.height;
            var presenter = FlightToast();
            var message = _flight.Q<PopUp>("screen-toast");
            const string words = "The battery recharges in sunlight";
            var stillTrue = true;
            var readingTimes = new List<double>();
            var interruptedAt = 0d;
            message.Comes += () => readingTimes.Add(message.SecondsLeft);
            message.Left += _ => interruptedAt = message.SecondsLeft;
            try
            {
                yield return LayoutSettles();
                Assert.IsTrue(presenter.Say(MessageLevel.Warning, words, () => stillTrue));
                Assert.IsTrue(message.Shown);
                yield return LayoutSettles();
                for (var i = 0; i < 8; i++)
                {
                    message.Pass(0.25);
                }

                clock.style.width = safe.layout.width;
                clock.style.height = safe.layout.height;
                yield return Within(3, () => !message.Shown);
                yield return LayoutSettles();
                Assert.AreEqual(1, readingTimes.Count);
                clock.style.width = width;
                clock.style.height = height;
                yield return Within(3, () => message.Shown);
                Assert.AreEqual(2, readingTimes.Count);
                Assert.Greater(interruptedAt, 0);
                Assert.Less(interruptedAt, readingTimes[0]);
                Assert.AreEqual(interruptedAt, readingTimes[1], 0.001);

                clock.style.width = safe.layout.width;
                clock.style.height = safe.layout.height;
                yield return Within(3, () => !message.Shown);
                stillTrue = false;
                clock.style.width = width;
                clock.style.height = height;
                yield return LayoutSettles();
                Assert.AreEqual(2, readingTimes.Count, "a resolved warning cannot return");

                clock.style.width = safe.layout.width;
                clock.style.height = safe.layout.height;
                yield return LayoutSettles();
                Assert.IsFalse(presenter.Say(MessageLevel.Info, words, () => true), "an info toast does not wait behind a panel");
                Assert.IsTrue(presenter.Say(MessageLevel.Warning, words, () => true));
                Assert.IsFalse(message.Shown, "a new warning also waits for room");
                clock.style.width = width;
                clock.style.height = height;
                yield return Within(3, () => message.Shown);
                Assert.AreEqual(3, readingTimes.Count);
                Assert.AreEqual(readingTimes[0], readingTimes[2], 0.001, "a warning that never showed still gets its full time");
            }
            finally
            {
                clock.style.width = width;
                clock.style.height = height;
                presenter.Hide();
            }
        }

        [UnityTest]
        public IEnumerator Flight_AWaitingWarningNeedsTheSameReasonShipAndScreen()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var savedSize = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 100) : (int?)null;
            var reduced = UiMotion.Reduced;
            var ship = Ship(World);
            HoldBattery(ship);
            try
            {
                UiMotion.Reduced = true;
                SetPhase(ship, CollectionPhase.Searching);
                yield return OpenCrowdedReceipt(resources, PanelSize.Line);
                var receipt = Lines().Single();
                var presenter = FlightToast();
                var room = presenter.SideRoom;
                var safe = _flight.Q<SafeArea>();
                presenter.SideRoom = () => receipt.Shown ? (default, safe.worldBound, true) : room();
                var message = _flight.Q<PopUp>("screen-toast");
                var bridge = World.World.GetExistingSystemManaged<SalvageHudSystem>();
                var sell = _flight.Q<Button>("sell");
                var energy = World.GetComponentData<ShipEnergy>(ship);
                var empty = energy;
                empty.Remaining = 0;
                var other = AddShip(ship);
                World.AddComponentData(other, new ShipNumber { Value = 2 });
                var hud = GameObject.Find("Commands").GetComponent<SalvageHud>();
                var enable = typeof(SalvageHud).GetMethod("SetFlightEnabled", BindingFlags.Instance | BindingFlags.NonPublic);
                var shown = 0;
                message.Comes += () => shown++;
                var cancelWaiting = new System.Action[]
                {
                    () => World.SetComponentData(ship, energy),
                    () =>
                    {
                        bridge.ShowShip(other);
                        bridge.Update();
                        Assert.AreEqual(other, bridge.Selected);
                    },
                    () =>
                    {
                        enable.Invoke(hud, new object[] { false });
                        enable.Invoke(hud, new object[] { true });
                    }
                };
                for (var scenario = 0; scenario < cancelWaiting.Length; scenario++)
                {
                    Assert.IsTrue(receipt.Shown);
                    if (scenario == 0)
                    {
                        Assert.IsFalse(sell.enabledSelf, "nothing to sell while it searches");
                        World.SetComponentData(ship, empty);
                        TapRefusal(sell);
                    }
                    else
                    {
                        Assert.IsTrue(presenter.Say(MessageLevel.Warning, "The battery recharges in sunlight", () => true));
                    }
                    Assert.IsTrue(!receipt.Shown && receipt.Running, "the warning waits for the receipt");
                    cancelWaiting[scenario]();
                    yield return Within(3, () => !receipt.Running);
                    yield return LayoutSettles();
                    Assert.AreEqual(0, shown);
                    if (bridge.Selected != ship)
                    {
                        bridge.ShowShip(ship);
                        bridge.Update();
                        yield return LayoutSettles();
                    }
                    if (!receipt.Shown)
                    {
                        SpaceJunkyardTests.Submit(MessageIcon);
                    }
                    yield return Within(3, () => receipt.Shown);
                    yield return Arrive();
                }
            }
            finally
            {
                UiMotion.Reduced = reduced;
                LeaveFlightScreen(settings, savedSize);
            }
        }

        [UnityTest]
        public IEnumerator Flight_AnswersFitTheSmallestPhoneWithAReceiptInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var text = (Localizer)LocalizerHost.Current;
            var savedSize = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 100) : (int?)null;
            var reduced = UiMotion.Reduced;
            try
            {
                var ship = Ship(World);
                HoldBattery(ship);
                UiMotion.Reduced = false;
                text.Use(text.Set.Find("de"));
                yield return OpenCrowdedReceipt(resources);
                var messages = _flight.Q("messages");
                var receipt = Lines().Single();
                var presenter = FlightToast();
                var message = _flight.Q<PopUp>("screen-toast");
                yield return SellTapWithReceipt(text, presenter, receipt, message);
                UiMotion.Reduced = true;
                // From here on only places count, and the receipt is opened again after nearly every message.
                PressesTakeNoTime();
                var panels = new[] { resources.Q("resources-panel"), _flight.Q("simulation-panel"), _flight.Q("orbit-panel"),
                    _flight.Q("selection-panel"), _flight.Q("ship-head"), _flight.Q("message-panel"), messages, _flight.Q("fleet-panel") };

                var missing = new List<string>();
                var deferred = 0;
                foreach (var language in text.Set.All)
                {
                    presenter.Hide();
                    text.Use(language);
                    yield return LayoutSettles();
                    foreach (var (level, words) in FlightRefusalWords(text))
                    {
                        if (!presenter.Say(level, words, () => true))
                        {
                            missing.Add($"{language.Code}: {words}");
                            continue;
                        }
                        var patience = new Patience(1);
                        while (!message.Shown && !patience.IsOver())
                        {
                            yield return null;
                        }
                        yield return null;
                        yield return null;
                        var line = message.Q<RoleText>(className: "words");
                        if (!message.Shown || !(line.layout.width > 0 && line.layout.height > 0))
                        {
                            missing.Add($"{language.Code}: {words} found no readable seat");
                        }
                        else
                        {
                            Assert.IsFalse(message.ClassListContains("closable"), "phones dismiss by swiping");
                            foreach (var panel in panels.Where(ReasonLink.Visible))
                            {
                                Assert.IsFalse(message.worldBound.Overlaps(panel.worldBound), $"{language.Code}: {words} covers {panel.name}");
                            }
                            Assert.AreEqual(RoleText.Bare(words), line.Words);
                            Assert.IsTrue(Inside(message.worldBound, line.worldBound), $"{language.Code}: {words} leaves the toast");
                            Assert.IsFalse(message.worldBound.Overlaps(ShipOnScreen(Camera.main, ship)),
                                $"{language.Code}: {words} should use the available seat clear of the ship");
                        }
                        presenter.Hide();
                        if (!receipt.Shown)
                        {
                            deferred++;
                            Assert.AreEqual("1", MessageCount, "the receipt is still on the message icon");
                            SpaceJunkyardTests.Submit(MessageIcon);
                            yield return Within(3, () => receipt.Shown);
                            yield return Arrive();
                            Assert.AreEqual(text.Format("tip.paid", "n", 7), receipt.Q<RoleText>(className: "words").Words);
                        }
                    }
                }
                Assert.IsEmpty(missing, string.Join("\n", missing));
                Assert.Greater(deferred, 0, "a receipt yielded its place and could be opened again");
            }
            finally
            {
                text.Use(text.Set.Source);
                UiMotion.Reduced = reduced;
                LeaveFlightScreen(settings, savedSize);
            }
        }

        private IEnumerator SellTapWithReceipt(ILocalizer text, ScreenToast presenter, PopUp receipt, PopUp message)
        {
            var sell = _flight.Q<Button>("sell");
            yield return Within(3, () => Shown(sell) && !sell.enabledSelf);
            var safe = _flight.Q<SafeArea>();
            var room = presenter.SideRoom;
            presenter.SideRoom = () => receipt.Shown ? (default, safe.worldBound, true) : room();
            try
            {
                TapRefusal(sell);
                Assert.IsFalse(receipt.Shown, "a tap makes the receipt yield to an info toast");
                yield return Within(3, () => message.Shown);
                Assert.AreEqual(RoleText.Bare(text.Get("hud.orderEmpty")), message.Q<RoleText>(className: "words").Words);
                presenter.Hide();
                SpaceJunkyardTests.Submit(MessageIcon);
                yield return Within(3, () => receipt.Shown);
                yield return Arrive();
            }
            finally
            {
                presenter.SideRoom = room;
            }
        }

        private IEnumerator OpenCrowdedReceipt(VisualElement resources, PanelSize panel = PanelSize.Open)
        {
            var screen = FlightScreens().Single(each => each.Name == "iPhone SE" && each.Size == 130);
            yield return UseFlightScreen(screen, resources);
            yield return Fold(resources, "ship-toggle", panel);
            yield return Fold(resources, "orbit-toggle", PanelSize.Open);
            yield return OpenTime();
            var ship = Ship(World);
            var rig = Camera.main.GetComponentInParent<Tools.Camera.CameraTracker>();
            var bridge = World.World.GetExistingSystemManaged<SalvageHudSystem>();
            yield return TestClock.Trip(10, () => !rig.Gliding && bridge.Selected == ship && bridge.ShipRadius > 0);
            SetSale(ship);
            yield return Within(5, () => Lines().Count == 1);
            yield return Arrive();
        }

        private static ScreenToast FlightToast()
        {
            var hud = GameObject.Find("Commands").GetComponent<SalvageHud>();
            var field = typeof(SalvageHud).GetField("_toast", BindingFlags.Instance | BindingFlags.NonPublic);
            return (ScreenToast)field.GetValue(hud);
        }

        private void TapRefusal(VisualElement control)
        {
            var at = control.worldBound.center;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at, TouchPhase.Ended);
        }

        private static (MessageLevel Level, string Words)[] FlightRefusalWords(ILocalizer text)
        {
            return new[]
            {
                (MessageLevel.Info, text.Get("hud.orderBusy")),
                (MessageLevel.Warning, text.Get("hud.orderBattery")),
                (MessageLevel.Info, text.Get("hud.orderEmpty")),
                (MessageLevel.Info, text.Get("hud.orderFull")),
                (MessageLevel.Info, text.Get("hud.tankFull")),
                (MessageLevel.Info, text.Get("hud.needHabitat")),
                (MessageLevel.Info, text.Get("hud.emptyForRefit")),
                (MessageLevel.Info, text.Get("hud.refitDesign")),
                (MessageLevel.Error, text.Get("hud.noDepot")),
                (MessageLevel.Error, text.Get("hud.closed")),
                (MessageLevel.Error, text.Get("hud.unfit")),
                (MessageLevel.Error, $"{text.Get("hud.fuel")} · {text.Get("hud.onward")}: 100%")
            };
        }
    }
}
