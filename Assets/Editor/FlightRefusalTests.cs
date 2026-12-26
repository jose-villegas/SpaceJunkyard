using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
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
        [TestCase(4.1, false)]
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
        [UnityTest]
        public IEnumerator Flight_LockedSellPulsesAndTheSecondTouchOnlyKeepsOneAnswer()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            HoldBattery(ship);
            var sell = _flight.Q<Button>("sell");
            yield return Within(5, () => Shown(sell) && !sell.enabledSelf);
            yield return LayoutSettles();
            var cargo = PulseOf("_cargoBeat");
            var toast = _flight.Q<PopUp>("screen-toast");
            var clicks = 0;
            sell.clicked += () => clicks++;

            TapRefusal(sell);
            Assert.IsTrue(cargo.Moving);
            TapRefusal(sell);
            Assert.IsTrue(toast.Shown);
            Assert.AreEqual("Collect cells before selling", toast.Q<RoleText>(className: "words").Words);
            Assert.AreEqual(1, _flight.Query<PopUp>(name: "screen-toast").ToList().Count);
            Assert.AreEqual(0, clicks);
            Assert.IsFalse(World.GetComponentData<CollectRequest>(ship).Pending);
            yield return Within(5, () => !cargo.Moving);
            Assert.AreEqual(StyleKeyword.Null, _flight.Q("package").parent.style.scale.keyword);
        }

        [UnityTest]
        public IEnumerator Flight_AStoppedShipExplainsItsGreyOrdersAndRefitWithoutOpeningTheYard()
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
                SetPhase(ship, CollectionPhase.NoBuyer);
                var collect = _flight.Q<Button>("collect");
                yield return Within(5, () => Shown(collect) && !collect.enabledSelf);
                yield return LayoutSettles();
                TapRefusal(collect);
                Assert.AreEqual("No buyer. The ship keeps trying", toast.Q<RoleText>(className: "words").Words);
                Assert.IsFalse(PulseOf("_statusBeat").Moving);

                SetPhase(ship, CollectionPhase.Idle);
                yield return SetCharge(ship, 0);
                TapRefusal(collect);
                Assert.AreEqual("The battery recharges in sunlight", toast.Q<RoleText>(className: "words").Words);
                Assert.IsFalse(PulseOf("_lowEnergy").Moving);

                toast.Leave(MessageEnd.SentAway, true);
                world.Unmanaged.ResolveSystemStateRef(collection).Enabled = false;
                var order = World.GetComponentData<Collector>(ship);
                order.Berthed = true;
                World.SetComponentData(ship, order);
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
        public IEnumerator Flight_AnswersReplaceTipsAndFitTheSmallestPhoneInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var screen = FlightScreens().Single(each => each.Name == "iPhone SE" && each.Size == 130);
            var text = (Localizer)LocalizerHost.Current;
            var savedSize = Preferences.Store.GetInt(SizePreference, 100);
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = true;
                yield return UseFlightScreen(screen, resources);
                yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                yield return OpenTime();
                var hud = GameObject.Find("Commands").GetComponent<SalvageHud>();
                var field = typeof(SalvageHud).GetField("_toast", BindingFlags.Instance | BindingFlags.NonPublic);
                var presenter = (ScreenToast)field.GetValue(hud);
                var message = _flight.Q<PopUp>("screen-toast");
                var panels = new[] { resources.Q("resources-panel"), _flight.Q("simulation-panel"), _flight.Q("orbit-panel"),
                    _flight.Q("selection-panel"), _flight.Q("message-panel"), _flight.Q("fleet-panel") };
                const string tip = "test-seat";
                var tips = new TipRules(new[] { new TipEntry(tip, MessageLevel.Info) }, Preferences.Store);
                Assert.IsTrue(tips.Happen(tip));
                Assert.IsTrue(presenter.Say(MessageLevel.Info, "Look here", false, tips.Leave));
                tips.Show(tip);
                Assert.AreEqual(1, Preferences.Store.GetInt(TipRules.Memory + tip, 0));

                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    foreach (var words in FlightRefusalWords(text))
                    {
                        Assert.IsTrue(presenter.Say(MessageLevel.Warning, words, true), $"{language.Code}: {words}");
                        Assert.IsTrue(message.Shown);
                        yield return null;
                        yield return null;
                        foreach (var panel in panels.Where(ReasonLink.Visible))
                        {
                            Assert.IsFalse(message.worldBound.Overlaps(panel.worldBound), $"{language.Code}: {words} covers {panel.name}");
                        }
                        var line = message.Q<Label>(className: "words");
                        Assert.Greater(line.layout.width, 0, $"{language.Code}: {words}");
                        Assert.AreEqual(RoleText.Bare(words), ((RoleText)line).Words);
                    }
                }
                Assert.IsNull(tips.Current);
                Assert.AreEqual(0, Preferences.Store.GetInt(TipRules.Memory + tip, 0));
            }
            finally
            {
                text.Use(text.Set.Source);
                UiSize.Choose(savedSize);
                UiMotion.Reduced = reduced;
            }
        }

        private void TapRefusal(VisualElement control)
        {
            var at = control.worldBound.center;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at, TouchPhase.Ended);
        }

        private static string[] FlightRefusalWords(ILocalizer text)
        {
            return new[]
            {
                text.Get("hud.orderBusy"), text.Get("hud.orderBattery"), text.Get("hud.orderEmpty"),
                text.Format("hud.orderRetries", "reason", text.Get("hud.noBuyer")),
                text.Format("hud.orderRetries", "reason", text.Get("hud.noFuelRoute"))
            };
        }
    }
}
