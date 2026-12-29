using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using Unity.Entities;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator SecondShipIsBoughtInFlightAndEachIsHeardAndSeenOnItsOwn()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return LaunchMochi();
            var first = Ship(World);
            SetCash(850);
            yield return Wait(0.5f);
            Assert.IsFalse(Shown(_flight.Q("fleet-panel")), "Nobody needs a fleet before the first sale");
            SetCash(200);
            SetSale(first);
            yield return Within(5, () => Shown(_flight.Q("again")));
            var state = _flight.Q("fleet-state");
            Assert.AreEqual(("$800", false), (_flight.Q<Label>("again-price").text, _flight.Q("again").enabledSelf), "Too dear, but there");
            CheckMoney(false);
            yield return null;
            var coins = _flight.Q("again-state");
            var struck = coins.Q(className: "badge-sign").resolvedStyle;
            Assert.IsNotNull(struck.backgroundImage.texture, "Coins struck through");
            AssertReadable(struck.unityBackgroundImageTintColor, PaletteTests.Face(coins), "The coins");
            CollectionAssert.AreEqual(new[] { "Mochi" }, ShipTiles().Select(tile => tile.tooltip));
            Assert.IsFalse(Shown(state), "One ship, and no way to a second");
            SetCash(850);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            CheckMoney(true);
            Assert.IsTrue(Shown(state) && Says(state, "info", "more"), "A second ship is in reach");
            _heard.Clear();
            PressFlight("orbit-toggle");
            yield return Hear("the orbit", "Tap");

            yield return AskToBuy();
            yield return Hear("the question", "Tap");
            AnswerBuy();
            yield return Within(10, () => Ship(World) != first);
            var second = Ship(World);
            HoldBattery(first);
            HoldBattery(second);
            yield return Hear("a second ship", "Tap", "Launch");
            Assert.AreEqual(50, Cash(World));
            Assert.IsTrue(Shown(_flight.Q("again")) && _flight.Q("again").ClassListContains(ButtonLock.Locked), "Two are all there is room for");
            CheckMoney(true, false);
            Assert.AreEqual("2", _flight.Q("fleet-toggle").Q<Label>(className: "fold-value").text);
            CheckChosen("Mochi 2");
            Assert.IsTrue(Says(state, "info", "well"), "Nothing wrong with the other");
            Assert.AreEqual("Mochi 2", _flight.Q<Label>("ship-name").text);
            CheckOwnClay(first, second);
            Assert.IsTrue(Shown(_flight.Q("tracks")), "The orbit stays open");

            // An order given to one ship goes on while the other is in view.
            PressFlight("collect");
            yield return Hear("an order", "Tap");
            yield return Within(5, () => World.GetComponentData<Collector>(second).Target != Entity.Null);
            var target = World.GetComponentData<Collector>(second).Target;
            yield return Within(5, () => Says(Sign(1), "info", "flying"));
            foreach (var (ship, name) in new[] { (first, "Mochi"), (first, "Mochi"), (second, "Mochi 2"), (first, "Mochi") })
            {
                PressTile(name);
                yield return Within(5, () => _flight.Q<Label>("ship-name").text == name);
                Assert.AreEqual(ship, Ship(World));
                Assert.IsTrue(Shown(_flight.Q("tracks")), name);
                CheckChosen(name);
                yield return Hear(name, "Tap");
            }
            Assert.AreEqual(target, World.GetComponentData<Collector>(second).Target);
            Assert.AreEqual(Entity.Null, World.GetComponentData<Collector>(first).Target);

            // The ship out of view still warns, and so does the other one right after.
            Assert.IsTrue(Says(state, "info", "well"));
            yield return SetCharge(second, 0.1);
            yield return SetCharge(first, 0.1);
            yield return Hear("one is on its way and one at rest, so the dark does no harm");
            Assert.IsTrue(Says(Sign(0), "info", "idle") && Says(state, "info", "well"));
            yield return SetCharge(first, 0.9);
            Work(second);
            yield return Hear("the other ship runs low", "BatteryLow");
            Work(first);
            yield return SetCharge(first, 0.1);
            yield return Hear("and this one too", "BatteryLow");
            yield return SetCharge(second, 0);
            yield return Hear("the other ship is empty", "BatteryEmpty");
            Assert.IsTrue(Says(Sign(0), "warning", "energy") && Says(Sign(1), "warning", "energy"), "Each on its picture");
            Assert.IsTrue(Says(state, "warning", "energy"));
            var badge = Sign(1);
            var sign = badge.Q(className: "badge-sign");
            // Edges fall on whole pixels.
            Assert.AreEqual(16, badge.layout.width, 1);
            Assert.AreEqual(16, badge.layout.height, 1);
            Assert.AreEqual(12, sign.layout.width, 1.6f);
            Assert.IsNotNull(sign.resolvedStyle.backgroundImage.texture, "The warning has a sign");
            AssertReadable(sign.resolvedStyle.unityBackgroundImageTintColor, PaletteTests.Face(badge), "The badge");

            // At rest it still takes no orders, and says so without a beat.
            World.SetComponentData(second, default(OrbitTransfer));
            SetPhase(second, CollectionPhase.Idle);
            yield return Within(5, () => Says(Sign(1), "warning", "empty") && Says(state, "warning", "empty"));
            AssertColour(PaletteTests.Named("energy"), sign.resolvedStyle.unityBackgroundImageTintColor, "Empty");
            // The beat under way is finished first.
            yield return Within(5, () => !((PanelBadge)badge).Moving && !((PanelBadge)state).Moving);
            Assert.IsNotNull(badge.Q(className: "beat").resolvedStyle.backgroundImage.texture, "It kept its brighter sign to the end");
            Work(second);
            yield return Within(5, () => Says(state, "warning", "energy"));

            // The icon tells only of the ships out of view, the worst first.
            SetPhase(first, CollectionPhase.Idle);
            yield return SetCharge(first, 0.9);
            yield return Within(5, () => Says(Sign(0), "info", "idle"));
            Assert.IsTrue(Says(state, "warning", "energy"), "The other one is still empty");
            PressTile("Mochi 2");
            yield return Within(5, () => Says(state, "info", "well"));
            foreach (var phase in new[] { CollectionPhase.NoFuelRoute, CollectionPhase.NoBuyer })
            {
                SetPhase(first, phase);
                yield return Within(5, () => Says(state, "error") && Says(Sign(0), "error"));
                SetPhase(first, CollectionPhase.Idle);
                yield return Within(5, () => Says(state, "info", "well") && Says(Sign(0), "info", "idle"));
            }

            // Only the icon, with the number of ships and the sign.
            PressFlight("fleet-toggle");
            yield return LayoutSettles();
            Assert.IsFalse(ShipTiles().Any(Shown));
            Assert.AreEqual(48, _flight.Q("fleet-panel").layout.width, 1);
            Assert.IsTrue(Shown(state));

            yield return SceneManager.LoadSceneAsync(0);
            using var clay = World.CreateEntityQuery(typeof(OwnedClay));
            using var ships = World.CreateEntityQuery(typeof(ShipNumber));
            yield return Within(30, () => clay.IsEmpty && ships.IsEmpty);
        }

        [UnityTest]
        public IEnumerator PurchaseWaitsForItsAnswerAndSaysWhenItIsRefused()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return LaunchMochi();
            var world = Unity.Entities.World.DefaultGameObjectInjectionWorld;
            var ledger = world.GetExistingSystem<LedgerSystem>();
            SetSale(Ship(World));
            SetCash(900);
            yield return Within(5, () => Shown(_flight.Q("again")) && _flight.Q("again").enabledSelf);
            yield return Within(5, () => Count("Sale") == 1);
            world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = false;
            yield return AskToBuy();
            _heard.Clear();
            AnswerBuy();
            yield return Hear("the answer", "Tap");
            Assert.IsTrue(_flight.Q<WaitingDots>("again-buying").Moving, "Moving dots");
            Assert.AreEqual(0, _flight.Q("again-price").resolvedStyle.color.a, "In place of the price");
            Assert.IsFalse(_flight.Q("again").enabledSelf, "One at a time");
            CheckMoney(true, false);
            Assert.AreEqual(900, Cash(World));

            // The money went elsewhere in the meantime.
            SetCash(100);
            world.Unmanaged.ResolveSystemStateRef(ledger).Enabled = true;
            yield return Hear("a refusal", "Refuse");
            Assert.AreEqual("Not enough money for this ship", Refused());
            Assert.IsTrue(_flight.Q("refusal").Q(className: "message").ClassListContains("error"));
            yield return Within(5, () => !_flight.Q<WaitingDots>("again-buying").Moving);
            Assert.IsTrue(Shown(_flight.Q("again")) && !_flight.Q("again").enabledSelf, "Out of reach, but there");
            CheckMoney(false);
            Assert.AreEqual(100, Cash(World));
            Assert.AreEqual(0, Launches());

            // A sale in the meantime is about the ship, and shows there.
            var order = World.GetComponentData<Collector>(Ship(World));
            order.LastSale = new CargoSale { Number = 2, Cells = 7, Paid = 70 };
            World.SetComponentData(Ship(World), order);
            yield return null;
            yield return null;
            Assert.AreEqual(("Not enough money for this ship", "Cells sold: 7", "+$70"), (Refused(), Said(), Amount()));
            yield return Within(8, () => Said() == "");
            yield return Within(12, () => Refused() == "");
            // It came for a refit with an empty hold.
            order.LastSale = new CargoSale { Number = 3 };
            World.SetComponentData(Ship(World), order);
            yield return null;
            yield return null;
            Assert.AreEqual("", Said());
            using var ships = World.CreateEntityQuery(typeof(ShipNumber));
            Assert.AreEqual(1, ships.CalculateEntityCount());

            // Refused for another reason, with the money still there: the offer stands.
            HoldBattery(Ship(World));
            SetCash(900);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            yield return AskToBuy();
            _heard.Clear();
            AnswerBuy();
            yield return Hear("a copy that cannot fly", "Tap", "Refuse");
            Assert.AreEqual("The habitat could not build this ship", Refused());
            Assert.AreEqual((true, "$800"), (_flight.Q("again").enabledSelf, _flight.Q<Label>("again-price").text));
            Assert.AreEqual(900, Cash(World));
        }

        // On a small phone they share a column, and whichever came last has it.
        [UnityTest]
        public IEnumerator ARefusalAndTheMapNeverCoverEachOther()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var refusal = _root.Q<PopUp>("refusal");
            var map = _root.Q("orbit-panel");
            var words = LocalizerHost.Current.Get("tip.refused");
            HoldBattery(Ship(World));
            // The fleet is there from the first sale on, and the refusal stands on it.
            SetSale(Ship(World));
            yield return Within(5, () => Shown(_root.Q("fleet-panel")));
            refusal.Closable = false;
            try
            {
                var smallest = FlightScreens().Where(screen => screen.Cutout == 0).OrderBy(screen => screen.Height / screen.Dpi / screen.Size).First();
                yield return UseFlightScreen(smallest, resources);
                yield return Fold(resources, "orbit-toggle", PanelSize.Icon);
                refusal.Show(MessageLevel.Error, words);
                yield return LayoutSettles();
                Assert.Greater(refusal.worldBound.height, 20, "Something to measure");
                Assert.IsTrue(refusal.Shown && !refusal.worldBound.Overlaps(map.worldBound), "Beside the closed map");

                SpaceJunkyardTests.Submit(Icon(resources, "orbit-toggle"));
                yield return Within(2, () => !refusal.Shown);
                yield return Seconds(0.3f);
                yield return LayoutSettles();
                Assert.AreEqual((PanelSize.Open, false), (SizeOf(map), Shown(refusal)), "The map came last");

                refusal.Show(MessageLevel.Error, words);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return LayoutSettles();
                Assert.IsTrue(refusal.Shown && !refusal.worldBound.Overlaps(map.worldBound), "The refusal came last");

                // The same words again before the last ones are gone, so nothing changes its size.
                refusal.Leave(MessageEnd.Aside);
                Assert.AreEqual(PanelSize.Open, SizeOf(map), "It has its place back");
                refusal.Show(MessageLevel.Error, words);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return Seconds(0.5f);
                Assert.IsTrue(refusal.Shown && !refusal.worldBound.Overlaps(map.worldBound), "Once more");

                // A tap opens the map, and the next refusal comes at once: nobody has seen it yet, so it stays.
                SpaceJunkyardTests.Submit(Icon(resources, "orbit-toggle"));
                refusal.Show(MessageLevel.Error, words);
                yield return Holds(() => refusal.Shown, "Gone unseen");
                Assert.AreEqual(PanelSize.Icon, SizeOf(map));
                Assert.IsFalse(refusal.worldBound.Overlaps(map.worldBound), "It came last");

                // On a large screen a short one has room beside the open map, also right after a long one or in its place.
                refusal.Leave(MessageEnd.Aside, true);
                yield return UseFlightScreen(("Desktop", 1600, 900, 96f, 0f, 100), resources);
                yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                refusal.Show(MessageLevel.Error, "No");
                yield return Holds(() => SizeOf(map) == PanelSize.Open, "No room for a short one alone");
                Assert.Greater(refusal.worldBound.height, 20, "Something to measure on the large one");
                var tall = string.Concat(Enumerable.Repeat("money ", 120));
                refusal.Show(MessageLevel.Error, tall);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return Seconds(0.3f);
                refusal.Leave(MessageEnd.Aside);
                refusal.Show(MessageLevel.Error, "No");
                yield return Holds(() => SizeOf(map) == PanelSize.Open, "Folded for the words before");
                Assert.IsTrue(refusal.Shown && !refusal.worldBound.Overlaps(map.worldBound), "Room for both");
                refusal.Show(MessageLevel.Error, tall);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return Seconds(0.3f);
                refusal.Show(MessageLevel.Error, "No");
                yield return Within(2, () => SizeOf(map) == PanelSize.Open);
                yield return Holds(() => refusal.Shown && SizeOf(map) == PanelSize.Open, "Room again");
                Assert.IsFalse(refusal.worldBound.Overlaps(map.worldBound), "Room for both again");

                // Another layout opens its own map while the refusal still shows.
                refusal.Show(MessageLevel.Error, tall);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return UseFlightScreen(smallest, resources);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                yield return Holds(() => refusal.Shown && SizeOf(map) == PanelSize.Icon, "No room in the other layout");
                refusal.Leave(MessageEnd.Aside);
                Assert.AreEqual(PanelSize.Open, SizeOf(map), "It was open there");

                // Nothing changes its looks while the whole screen goes.
                refusal.Show(MessageLevel.Error, tall);
                yield return Within(2, () => SizeOf(map) == PanelSize.Icon);
                _flight.RemoveFromHierarchy();
                Assert.AreEqual((false, PanelSize.Icon), (refusal.Shown, SizeOf(map)), "The screen went");
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        // In every frame, for as long as a pop-up takes to leave and the next one to come.
        private static IEnumerator Holds(System.Func<bool> what, string otherwise)
        {
            for (var end = Time.realtimeSinceStartup + 0.8f; Time.realtimeSinceStartup < end;)
            {
                Assert.IsTrue(what(), otherwise);
                yield return null;
            }
        }

        // The row with one ship and one more in all its states, and a refusal, on every phone and at every size. What has words
        // is there in every language.
        [UnityTest]
        public IEnumerator FleetControlsFitPhonesAtEverySize()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var camera = Camera.main;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var again = _root.Q<Button>("again");
            var refusal = _root.Q<PopUp>("refusal");
            var price = _root.Q<Label>("again-price");
            var badge = _root.Q<PanelBadge>("again-state");
            var picture = _root.Q("again-picture");
            var dots = _root.Q<WaitingDots>("again-buying");
            // Each state is looked at once it is there.
            again.style.transitionDuration = new System.Collections.Generic.List<TimeValue> { 0 };
            var states = new[] { "again", "dear", "refused", "no berth", "buying", "no photo", "no photo, dear" };
            var checks = 0;
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            SetCash(1234567);
            yield return Within(5, () => Shown(again) && again.enabledSelf);
            // The receipt of that sale.
            yield return Within(8, () => Said() == "");
            var photo = picture.style.backgroundImage;
            // A phone has no x, so the words have its room.
            refusal.Closable = false;
            // A refusal is in its place at once.
            UiMotion.Reduced = true;
            try
            {
                foreach (var screen in FlightScreens())
                {
                    yield return UseFlightScreen(screen, resources);
                    yield return Within(10, () => camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
                    yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                    yield return OpenTime();
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        // Only a refusal has words, and only without one the ship's panel has its full height.
                        foreach (var state in states.Where(state => language == text.Source || state is "again" or "refused"))
                        {
                            var dear = state.EndsWith("dear");
                            var possible = !dear && state != "no berth" && state != "buying";
                            price.text = "$9999";
                            again.EnableInClassList("buying", state == "buying");
                            dots.Waiting = state == "buying";
                            ButtonRole.Give(again, dear ? ButtonRole.Refused : ButtonRole.Trade);
                            again.EnableInClassList("unknown", state.StartsWith("no photo"));
                            picture.style.backgroundImage = state.StartsWith("no photo") ? StyleKeyword.Null : photo;
                            badge.Show(dear ? MessageLevel.Error : possible ? MessageLevel.Info : null, dear ? BadgeSign.Money : BadgeSign.More);
                            again.SetEnabled(possible);
                            again.EnableInClassList(ButtonLock.Locked, !possible);
                            if (state == "refused")
                            {
                                refusal.Show(MessageLevel.Error, text.Get("tip.refused"));
                                refusal.Kept = true;
                                yield return null;
                                yield return null;
                            }
                            else
                            {
                                refusal.Leave(MessageEnd.Aside, true);
                            }
                            yield return null;
                            yield return null;
                            var where = $"{screen.Name} at {screen.Size}%, {language.Code}, {state}";
                            CheckFleetControls(resources, camera, tracker.TrackedEntity, state == "refused", where);
                            CheckOffer(possible, dear, where);
                            if (state == "refused")
                            {
                                yield return CheckToastBeside(refusal, text.Get("tip.refusedMoney"), where);
                            }
                            checks++;
                        }
                    }
                }
            }
            finally
            {
                UiMotion.Reduced = false;
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(FlightScreens().Count() * (2 * text.Set.All.Count + states.Length - 2), checks);
        }

        // Why the tile is grey can come while the late answer to a purchase still shows. Without room it waits.
        private IEnumerator CheckToastBeside(PopUp refusal, string words, string where)
        {
            var toast = FlightToast();
            toast.Say(MessageLevel.Error, words, () => true);
            yield return null;
            yield return null;
            var message = _root.Q<PopUp>("screen-toast");
            Assert.IsFalse(message.Shown && message.worldBound.Overlaps(refusal.worldBound), $"{where}: {message.worldBound} covers {refusal.worldBound}");
            toast.Hide();
        }

        // Whether a ship is wide, tall, small or has its hull at the edge of its photo, its picture on the tile for one more keeps
        // clear of the edges, the price and the badge.
        [UnityTest]
        public IEnumerator ShipsOfManyShapesFitTheTileForOneMore()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var photos = new System.Collections.Generic.List<(string Name, Texture2D Photo)>();
            foreach (var (name, design) in new[] { ("wide", LargerClayDesigns.LongShip()), ("tall", TallShip()), ("small", SmallShip()), ("front", FrontShip()) })
            {
                OpenDesign(design);
                yield return Settle();
                photos.Add((name, TakePhoto()));
                CheckPhoto(photos[^1].Photo);
            }
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            SetCash(2480);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            // The button is bright at once, and its picture comes back softly.
            yield return Within(5, () => _flight.Q("again-picture").resolvedStyle.opacity == 1);
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var picture = _root.Q("again-picture");
            photos.Add(("Mochi", Photo(Ship(World))));
            try
            {
                foreach (var screen in FlightScreens().Concat(UiSize.Choices.Select(size => ("Desktop", 1600, 900, 96f, 0f, size))))
                {
                    yield return UseFlightScreen(screen, resources);
                    foreach (var (name, photo) in photos)
                    {
                        picture.style.backgroundImage = Background.FromTexture2D(photo);
                        yield return LayoutSettles();
                        CheckOffer(true, false, $"{screen.Item1} at {screen.Item6}%, {name}");
                        var drawn = Drawn(picture).ToList();
                        var shape = (drawn.Max(at => at.x) - drawn.Min(at => at.x)) / (drawn.Max(at => at.y) - drawn.Min(at => at.y));
                        Assert.IsTrue(name != "wide" || shape > 1.5f, $"Not wide: {shape}");
                        Assert.IsTrue(name != "tall" || shape < 0.8f, $"Not tall: {shape}");
                    }
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
            foreach (var (_, photo) in photos.SkipLast(1))
            {
                Object.DestroyImmediate(photo);
            }
        }

        // The least that can fly has wings, or it would never charge.
        private static ShipBlueprint SmallShip()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command" && part.Id != ShipClay.Wing);
            return ship;
        }

        // All of it before the hull, so that the hull is at the edge of the picture.
        private static ShipBlueprint FrontShip()
        {
            var ship = Bare();
            ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(-2.4f, -0.15f, 0)));
            ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(-4.7f, -0.15f, 0)));
            return ship;
        }

        // From below in front to above behind, which is upright as the yard sees it.
        private static ShipBlueprint TallShip()
        {
            var ship = Bare();
            foreach (var side in new[] { -1, 1 })
            {
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(0, -0.15f, 2.3f * side), Quaternion.Euler(0, 90, 0)));
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(0, -0.15f, 4.6f * side), Quaternion.Euler(0, 90, 0)));
                // One on the other, as only what holds is in the picture.
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, 0.6f * side, 5 * side)));
                ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(0, 1.4f * side, 5 * side)));
            }
            return ship;
        }

        // What the ship is doing stays on one line.
        [UnityTest]
        public IEnumerator EveryStateFitsItsLine()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var panel = _root.Q("selection-panel");
            var status = _root.Q<Label>("status");
            var states = new[]
            {
                "idle", "search", "wait", "collecting", "matching", "depot", "refueling", "buyer", "noFuelRoute", "noBuyer", "noEnergy",
                "lowBattery"
            };
            var misfits = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var screen in Phones.Append(("Desktop", 1600, 900, 96f)))
                {
                    foreach (var size in UiSize.Choices)
                    {
                        UiSize.Choose(size);
                        yield return UsePanelScreen(commands.panelSettings, Camera.main, _root, screen.Item2, screen.Item3, screen.Item4);
                        foreach (var language in text.Set.All)
                        {
                            text.Use(language);
                            // The flight writes what the ship is really doing once more.
                            yield return null;
                            yield return null;
                            foreach (var state in states)
                            {
                                status.text = RoleText.Bare(text.Get("hud." + state));
                                yield return null;
                                var room = status.contentRect.width;
                                var wide = status.MeasureTextSize(status.text, 0, VisualElement.MeasureMode.Undefined, 0,
                                    VisualElement.MeasureMode.Undefined).x * 11 / status.resolvedStyle.fontSize;
                                if (wide > room + 0.5f || !Inside(panel.worldBound, status.worldBound))
                                {
                                    misfits.Add($"{screen.Item1} at {size}%, {language.Code}: '{status.text}' {wide:F0} in {room:F0}");
                                }
                            }
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
            Assert.AreEqual(0, misfits.Count, string.Join("\n", misfits.Take(60)));
        }

        // Struck coins for want of money. A plus only if one more can be had.
        private void CheckMoney(bool enough, bool possible = true)
        {
            var tile = _flight.Q("again");
            var badge = _flight.Q("again-state");
            Assert.AreEqual(!enough, tile.ClassListContains(ButtonRole.Refused), "The price");
            Assert.AreEqual(enough && !possible ? DisplayStyle.None : DisplayStyle.Flex, badge.style.display.value, "The badge");
            Assert.IsTrue(enough ? !possible || Says(badge, "info", "more") : Says(badge, "error", "money"));
        }

        // The badge hangs over the corner of the tile, as on an icon.
        private void CheckOffer(bool possible, bool dear, string where)
        {
            var offer = _root.Q("again-state");
            Assert.AreEqual(possible || dear, Shown(offer), $"{where}: the badge");
            var shape = _root.Q("again-picture");
            var picture = shape.worldBound;
            var tile = _root.Q("again").worldBound;
            Assert.IsNotNull(shape.resolvedStyle.backgroundImage.texture, $"{where}: no picture");
            // Only the photo fades, so that the price and its badge can be read. The sign in its place turns light, as on any grey
            // button, and on its way nothing fades.
            var whole = possible || new[] { "buying", "unknown" }.Any(_root.Q("again").ClassListContains);
            Assert.AreEqual((whole ? 1 : 0.5f, true), (shape.resolvedStyle.opacity, _root.Q("again").resolvedStyle.opacity > 0.99f),
                $"{where}: faded while it cannot be had");
            // Of the ship itself, as its photo leaves a rim.
            var drawn = Drawn(shape).ToList();
            var ship = Rect.MinMaxRect(drawn.Min(at => at.x), drawn.Min(at => at.y), drawn.Max(at => at.x), drawn.Max(at => at.y));
            Assert.LessOrEqual(Mathf.Max(ship.width, ship.height), 21.5f, $"{where}: too large");
            Assert.GreaterOrEqual(Mathf.Min(Mathf.Min(ship.xMin - tile.xMin, tile.xMax - ship.xMax), ship.yMin - tile.yMin), 3, $"{where}: {ship} is close to the edge of {tile}");
            Assert.AreEqual(tile.yMin + 14.5f, picture.center.y, 0.6f, $"{where}: its height");
            Assert.AreEqual(tile.center.x, picture.center.x, 0.51f, $"{where}: the picture is off the middle");
            Assert.Less(picture.width, ShipTiles().Single().Q(className: "tile-picture").worldBound.width - 5, $"{where}: as large as a ship there is");
            // The figures begin a fifth of their size below the top of their line.
            Assert.LessOrEqual(ship.yMax + 1, _root.Q("again-price").worldBound.yMin + 13 / 5f, $"{where}: {ship} is close to the price");
            if (!Shown(offer))
            {
                return;
            }
            var badge = offer.worldBound;
            Assert.AreEqual(tile.xMax + 3, badge.xMax, 1, $"{where}: its corner");
            Assert.AreEqual(tile.yMin - 3, badge.yMin, 1, $"{where}: its corner");
            Assert.Greater(Between(offer, _root.Q("fleet-toggle")), 0, $"{where}: the badge at {badge} is on the icon beside it");
            Assert.IsFalse(badge.Overlaps(_root.Q("again-price").worldBound), $"{where}: the badge covers the price");
            Assert.GreaterOrEqual(Gap(offer, shape), 1, $"{where}: the badge at {badge} is close to the ship at {ship}");
        }

        private void CheckFleetControls(VisualElement resources, Camera camera, Entity tracked, bool refused, string where)
        {
            var (ship, panels) = CheckFlightPanels(resources, camera, tracked, where);
            var fleet = _root.Q("fleet-panel");
            var at = fleet.worldBound;
            Assert.IsTrue(Inside(_root.panel.visualTree.worldBound, at), $"{where}: {at}");
            Assert.IsFalse(at.Overlaps(ship), $"{where}: {at} covers the ship at {ship}");
            foreach (var other in refused ? panels.Append(_root.Q("refusal")) : panels)
            {
                Assert.IsFalse(at.Overlaps(other.worldBound), $"{where}: {at} covers {other.name} at {other.worldBound}");
            }
            var buttons = fleet.Query<Button>().Where(button => Shown(button) && button.name != "pop-up-out").ToList();
            Assert.AreEqual(3, buttons.Count, $"{where}: the ship, one more and the icon");
            foreach (var button in buttons)
            {
                Assert.IsTrue(Inside(at, button.worldBound), $"{where}: {button.name} at {button.worldBound} leaves {at}");
                Assert.IsFalse(buttons.Any(other => other != button && other.worldBound.Overlaps(button.worldBound)), $"{where}: {button.name}");
            }
            Assert.IsTrue(Shown(_root.Q("again-price")), $"{where}: what does it cost?");
            CheckFit(fleet, where);
            if (refused)
            {
                CheckRefusal(_root.Q("refusal"), ship, panels, where);
            }
            CheckFingers(_root, where);
        }

        // One picture for all ships of a design. A refit makes a new design, and the other ship keeps the old one's.
        [UnityTest]
        public IEnumerator EachDesignHasOnePictureOfItsOwn()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            var first = Ship(World);
            SetSale(first);
            var picture = Photo(first);
            CheckPhoto(picture);
            SetCash(2000);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            Assert.AreSame(picture, Offered());
            // With room for a third, the offer stays beside two ships.
            using var slips = World.CreateEntityQuery(typeof(ShipSlip));
            var slip = slips.GetSingleton<ShipSlip>();
            slip.MostShips = 3;
            slips.SetSingleton(slip);
            yield return BuyAnother();
            yield return Within(10, () => Ship(World) != first);
            var second = Ship(World);
            // Not before: a copy of a ship that cannot charge is refused.
            HoldBattery(first);
            HoldBattery(second);
            Assert.AreSame(picture, Photo(second));
            yield return Within(5, () => ShipTiles().Count == 2);
            Assert.AreSame(picture, Shot(0));
            Assert.AreSame(picture, Shot(1));
            yield return Within(5, () => Shown(_flight.Q("again")));

            PressTile("Mochi");
            yield return Within(5, () => _flight.Q<Label>("ship-name").text == "Mochi");
            PressTile("Mochi 2");
            yield return Within(5, () => _flight.Q<Label>("ship-name").text == "Mochi 2" && _flight.Q("collect").enabledSelf);
            PressFlight("collect");
            PressTile("Mochi");
            yield return Within(5, () => Ship(World) == first && _flight.Q<Label>("ship-name").text == "Mochi");
            yield return Sell(first, 20);
            yield return OpenBay();
            Tap("tank.standard");
            yield return Settle();
            Press("launch");
            yield return LeaveBay();
            yield return null;
            var changed = Photo(first);
            CheckPhoto(changed);
            Assert.AreNotSame(picture, changed);
            Assert.AreSame(picture, Photo(second), "The other ship is as it was");
            Assert.AreSame(changed, Shot(0));
            Assert.AreSame(picture, Shot(1));
            CollectionAssert.AreEqual(new[] { "Mochi", "Mochi 2" }, ShipTiles().Select(tile => tile.tooltip), "The order never changes");

            // One more is always like the ship in view, from the very frame that this one is outlined.
            Assert.AreSame(changed, Offered());
            foreach (var (name, photo) in new[] { ("Mochi 2", picture), ("Mochi", changed) })
            {
                PressTile(name);
                yield return Within(5, () =>
                {
                    var chosen = ShipTiles().FindIndex(tile => tile.ClassListContains("chosen"));
                    Assert.AreSame(Shot(chosen), Offered(), name);
                    return ShipTiles()[chosen].tooltip == name;
                });
                Assert.AreSame(photo, Offered(), name);
            }

            // With the last ship of its design refitted, the old picture goes.
            PressTile("Mochi 2");
            World.SetComponentData(second, World.GetComponentData<ShipDesign>(first));
            PressTile("Mochi");
            yield return OpenBay();
            Tap("frame.beam");
            yield return Settle();
            Press("launch");
            yield return LeaveBay();
            yield return null;
            Assert.IsTrue(picture == null, "Nobody looks like that any more");
            Assert.IsTrue(changed != null, "The other ship still does");
            Assert.AreSame(Photo(first), Offered());
        }

        // Designs count from one again, so the ship of the last game must not lend its picture to one without.
        [UnityTest]
        public IEnumerator ANewGameNeverShowsAnOldShip()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var old = Photo(Ship(World));
            Assert.IsTrue(old != null);
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return EnterYard();
            LoadMochi();
            yield return Settle();
            Press("launch");
            using var sent = World.CreateEntityQuery(typeof(YardClay));
            var clay = sent.GetSingleton<YardClay>();
            Object.DestroyImmediate(clay.Picture.Value);
            clay.Picture = default;
            sent.SetSingleton(clay);
            yield return EnterFlight();
            Assert.AreEqual(1, World.GetComponentData<ShipDesign>(Ship(World)).Number);
            Assert.IsTrue(Photo(Ship(World)) == null, "That was another ship");
            Assert.IsTrue(old == null, "Nobody needs it any more");
            SetSale(Ship(World));
            yield return Within(5, () => ShipTiles().Count == 1 && ShipTiles()[0].ClassListContains("unknown"));
            yield return Within(5, () => Shown(_flight.Q("again")));
            Assert.AreSame(Shot(0), Offered(), "The rocket for one more, too");
            Assert.IsNotNull(Offered());
        }

        // However the player turned the ship, and with the handles around a part.
        [UnityTest]
        public IEnumerator ThePictureOfADesignIsTheSameFromEveryView()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            yield return Settle();
            var usual = TakePhoto();
            CheckPhoto(usual);
            Look(new Vector2(-50, 200));
            Press("turn");
            Select(1);
            yield return null;
            yield return null;
            var turn = ShipRoot.rotation;
            Assert.Greater(Quaternion.Angle(Quaternion.identity, turn), 30, "The ship is turned");
            Assert.IsTrue(Hidden<YardGizmo>("_gizmo").Visible);
            var turned = TakePhoto();
            Assert.AreEqual(turn, ShipRoot.rotation, "It is back as the player left it");
            var most = Difference(usual, turned);
            Object.DestroyImmediate(usual);
            Object.DestroyImmediate(turned);
            Assert.LessOrEqual(most, 3);
        }

        private static int Difference(Texture2D one, Texture2D another)
        {
            var other = Pixels(another);
            return Pixels(one).Select((pixel, i) => Mathf.Max(Mathf.Abs(pixel.a - other[i].a),
                pixel.a < 128 ? 0 : Mathf.Max(Mathf.Abs(pixel.r - other[i].r), Mathf.Abs(pixel.g - other[i].g), Mathf.Abs(pixel.b - other[i].b)))).Max();
        }

        // The start screen has no yard, only its light.
        [UnityTest]
        public IEnumerator TheStartScreenTakesTheSamePictureAsTheYard()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            yield return Settle();
            Assert.Less(Quaternion.Angle(Hidden<Quaternion>("_usual"), ShipPicture.Facing), 0.01f);
            var expected = TakePhoto();
            var design = _yard.Draft.Blueprint;
            var clay = Object.Instantiate(Hidden<Mesh>("_mesh"));
            clay.hideFlags = HideFlags.DontUnloadUnusedAsset;
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var launcher = Object.FindAnyObjectByType<Launcher>();
            var picture = (Texture2D)typeof(Launcher).GetMethod("Photograph", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(launcher, new object[] { design, clay });
            CheckPhoto(picture);
            var most = Difference(expected, picture);
            yield return null;
            Assert.IsNull(GameObject.Find("Ship for its picture"), "Nothing stays behind");
            Object.DestroyImmediate(expected);
            Object.DestroyImmediate(picture);
            Object.DestroyImmediate(clay);
            Assert.LessOrEqual(most, 3);
        }

        // The hull alone, one part close to it, and all parts on one side of it: nothing reaches past the edge of the picture.
        [UnityTest]
        public IEnumerator ThePictureShowsTheWholeHull()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            for (var parts = 1; parts <= 3; parts++)
            {
                if (parts == 2)
                {
                    Tap("tank.standard");
                }
                if (parts == 3)
                {
                    OpenDesign(FrontShip());
                }
                yield return Settle();
                Assert.AreEqual(parts, Count());
                var picture = TakePhoto();
                var pixels = Pixels(picture);
                var last = picture.width - 1;
                var edge = Enumerable.Range(0, pixels.Length).Where(i => i % (last + 1) == 0 || i % (last + 1) == last || i <= last || i / (last + 1) == last);
                Assert.AreEqual(0, edge.Max(i => pixels[i].a), $"{parts} parts: cut off");
                CheckPhoto(picture);
                Object.DestroyImmediate(picture);
            }
        }

        // No station has a berth for a new ship. The money is there, so the price does not blame it.
        [UnityTest]
        public IEnumerator WithoutAFreeBerthTheTileIsGreyButNotTooDear()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            using var builders = World.CreateEntityQuery(typeof(ShipBuilder));
            World.RemoveComponent<ShipBuilder>(builders);
            yield return Within(5, () => _flight.Q("again").ClassListContains(ButtonRole.Refused));
            CheckMoney(false);
            SetCash(2000);
            yield return Within(5, () => !_flight.Q("again").ClassListContains(ButtonRole.Refused));
            CheckMoney(true, false);
            Assert.IsTrue(_flight.Q("again").ClassListContains(ButtonLock.Locked), "Grey");
            Assert.IsTrue(Shown(_flight.Q("again")) && !_flight.Q("again").enabledSelf);
            Assert.IsFalse(Shown(_flight.Q("fleet-state")), "No second ship to be had now");
        }

        // The row is clay like every other button: one tick and one tap for a press, one thud and one sound for a refusal.
        [UnityTest]
        public IEnumerator TheRowGivesWayAndIsFeltOnce()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return LaunchMochi();
            _root = _flight;
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            SetCash(900);
            yield return Within(5, () => _flight.Q("again").enabledSelf);
            yield return Within(8, () => Count("Sale") == 1);
            yield return LayoutSettles();
            var motor = new ClayTouchTests.Motor();
            GameHaptics.Use(new Shared.Haptics.Haptics(motor, () => Time.realtimeSinceStartupAsDouble));
            var ledger = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystem<LedgerSystem>();
            foreach (var button in new[] { ShipTiles()[0], _flight.Q<Button>("again") })
            {
                var buys = button.name == "again";
                Unity.Entities.World.DefaultGameObjectInjectionWorld.Unmanaged.ResolveSystemStateRef(ledger).Enabled = !buys;
                yield return LayoutSettles();
                _heard.Clear();
                motor.Pulses.Clear();
                Touch(0, button.worldBound.center, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{button.name} gives way");
                Touch(0, button.worldBound.center, TouchPhase.Ended);
                yield return Hear(button.name, "Tap");
                Assert.AreEqual(Shared.Haptics.HapticPrimitive.LowTick, motor.Pulses.Single().Item1, button.name);
            }
            yield return Pass(Question.SettleSeconds);
            // By finger, or the refusal is not felt.
            Tap(Asked.Q("ask-do").worldBound.center);
            yield return Hear("the answer", "Tap");
            motor.Pulses.Clear();
            SetCash(100);
            Unity.Entities.World.DefaultGameObjectInjectionWorld.Unmanaged.ResolveSystemStateRef(ledger).Enabled = true;
            yield return Hear("a refusal", "Refuse");
            Assert.AreEqual(Shared.Haptics.HapticPrimitive.Thud, motor.Pulses.Single().Item1);
            yield return Pass(0.6f);
            Assert.AreEqual(StyleKeyword.Null, _flight.Q("again").style.scale.keyword, "It comes back");

            // The last berth goes while the finger is down, which the tile has not heard of. The answer comes within the press.
            SetCash(900);
            var again = _flight.Q<Button>("again");
            yield return Within(5, () => again.enabledSelf);
            yield return AskToBuy();
            var buy = Asked.Q("ask-do").worldBound.center;
            _heard.Clear();
            motor.Pulses.Clear();
            Touch(0, buy, TouchPhase.Began);
            yield return Pass(0.2f);
            using var builders = World.CreateEntityQuery(typeof(ShipBuilder));
            World.RemoveComponent<ShipBuilder>(builders);
            Touch(0, buy, TouchPhase.Ended);
            yield return Hear("no berth after all", "Refuse");
            CollectionAssert.AreEqual(new[] { Shared.Haptics.HapticPrimitive.LowTick, Shared.Haptics.HapticPrimitive.Thud },
                motor.Pulses.Select(pulse => pulse.Item1));
            Assert.AreEqual(900, Cash(World));
            Assert.AreEqual(0, Launches());
        }

        // Without a picture, as in a flight that starts without the yard, a rocket and the ship's number.
        [UnityTest]
        public IEnumerator AShipWithoutAPictureShowsItsNumber()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            SetSale(Ship(World));
            yield return Within(5, () => ShipTiles().Count == 1 && Shown(ShipTiles()[0]));
            var tile = ShipTiles()[0];
            yield return null;
            Assert.AreEqual("1", tile.Q<Label>(className: "tile-number").text);
            Assert.IsNotNull(Shot(0), "The rocket");
            var again = _flight.Q<Button>("again");
            Assert.AreEqual((true, false, ""), (Shown(again), again.enabledSelf, again.Q<Label>("again-price").text), "There is no design to build again");
        }

        [TestCase(CollectionPhase.NoFuelRoute, true, true, false, false, MessageLevel.Error, BadgeSign.Level)]
        [TestCase(CollectionPhase.NoBuyer, false, false, false, false, MessageLevel.Error, BadgeSign.Level)]
        [TestCase(CollectionPhase.Searching, true, false, false, false, MessageLevel.Warning, BadgeSign.Energy)]
        [TestCase(CollectionPhase.Collecting, true, true, false, false, MessageLevel.Warning, BadgeSign.Energy)]
        [TestCase(CollectionPhase.Collecting, false, true, false, false, MessageLevel.Warning, BadgeSign.Fuel)]
        [TestCase(CollectionPhase.Idle, false, true, false, false, MessageLevel.Warning, BadgeSign.Fuel)]
        [TestCase(CollectionPhase.NoBuyer, false, false, false, true, MessageLevel.Error, BadgeSign.Level)]
        [TestCase(CollectionPhase.Collecting, true, false, false, true, MessageLevel.Warning, BadgeSign.Energy)]
        [TestCase(CollectionPhase.Idle, false, false, false, true, MessageLevel.Warning, BadgeSign.Empty)]
        [TestCase(CollectionPhase.Idle, false, true, false, true, MessageLevel.Warning, BadgeSign.Empty)]
        [TestCase(CollectionPhase.WaitingForBurn, false, false, true, true, MessageLevel.Warning, BadgeSign.Empty)]
        [TestCase(CollectionPhase.FlyingToBuyer, false, true, true, true, MessageLevel.Warning, BadgeSign.Empty)]
        [TestCase(CollectionPhase.Collecting, false, false, false, false, MessageLevel.Info, BadgeSign.Collecting)]
        [TestCase(CollectionPhase.FlyingToBuyer, false, false, true, false, MessageLevel.Info, BadgeSign.Selling)]
        [TestCase(CollectionPhase.FlyingToDepot, false, false, true, false, MessageLevel.Info, BadgeSign.Flying)]
        [TestCase(CollectionPhase.FlyingToDepot, false, false, false, false, MessageLevel.Info, BadgeSign.Flying)]
        [TestCase(CollectionPhase.Refueling, false, false, false, false, MessageLevel.Info, BadgeSign.Refueling)]
        [TestCase(CollectionPhase.Searching, false, false, true, false, MessageLevel.Info, BadgeSign.Flying)]
        [TestCase(CollectionPhase.Idle, false, false, false, false, MessageLevel.Info, BadgeSign.Idle)]
        public void AShipsSignTellsTheWorstOrWhatItDoes(object phase, bool energy, bool fuel, bool flying, bool empty, object level, object doing)
        {
            Assert.AreEqual(((MessageLevel)level, (BadgeSign)doing),
                FleetShip.State((CollectionPhase)phase, energy, fuel, flying, empty));
        }

        [Test]
        public void AnEmptyBatteryStopsAShipUntilItsFirstBurn()
        {
            var waiting = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(44, 0.6), 59721, 8, 3);
            var underWay = OrbitTransfer.Plan(new Orbiter(26), new Orbiter(26, 0.6), 59721);
            Assert.IsTrue(waiting.Coasting);
            Assert.IsTrue(!underWay.Coasting && underWay.Remaining > 0);
            Assert.AreEqual((true, true, false), (FleetShip.Empty(false, default), FleetShip.Empty(false, waiting), FleetShip.Empty(false, underWay)));
            Assert.IsFalse(FleetShip.Empty(true, default) || FleetShip.Empty(true, waiting) || FleetShip.Empty(true, underWay));
        }

        [TestCase(MessageLevel.Warning, BadgeSign.Energy, BadgeSign.Fuel, BadgeSign.Empty, BadgeSign.Energy)]
        [TestCase(MessageLevel.Warning, BadgeSign.Empty, BadgeSign.Fuel, BadgeSign.Empty, BadgeSign.Idle)]
        [TestCase(MessageLevel.Warning, BadgeSign.Fuel, BadgeSign.Fuel, BadgeSign.Collecting, BadgeSign.Idle)]
        [TestCase(MessageLevel.Error, BadgeSign.Level, BadgeSign.Energy, BadgeSign.Level, BadgeSign.Fuel)]
        [TestCase(MessageLevel.Info, BadgeSign.Well, BadgeSign.Idle, BadgeSign.Flying, BadgeSign.Collecting)]
        public void TheFleetTellsTheWorstOutOfViewInAnyOrder(object level, object expected, object one, object two, object three)
        {
            var signs = new[] { (BadgeSign)one, (BadgeSign)two, (BadgeSign)three };
            foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
            {
                // The one in view is stuck, which its own panel says.
                var ships = order.Select(place => Showing(place + 2, signs[place])).Prepend(Showing(1, BadgeSign.Level)).ToList();
                Assert.AreEqual(((MessageLevel)level, (BadgeSign)expected), FleetControls.Worst(ships, ships[0].Ship), string.Join(", ", order));
            }
        }

        private static FleetShip Showing(int number, BadgeSign sign)
        {
            var level = sign switch
            {
                BadgeSign.Level => MessageLevel.Error,
                BadgeSign.Energy or BadgeSign.Fuel or BadgeSign.Empty => MessageLevel.Warning,
                _ => MessageLevel.Info
            };
            return new FleetShip(new Entity { Index = number, Version = 1 }, number, null, (level, sign));
        }

        private System.Collections.Generic.List<Button> ShipTiles()
        {
            return _flight.Query<Button>(className: "tile").Where(tile => tile.name != "again" && tile.style.display != DisplayStyle.None).ToList();
        }

        private void PressTile(string ship)
        {
            SpaceJunkyardTests.Submit(ShipTiles().Single(tile => tile.tooltip == ship));
        }

        private VisualElement Sign(int tile)
        {
            return ShipTiles()[tile].Q(className: "badge");
        }

        private Texture2D Shot(int tile)
        {
            return ShipTiles()[tile].Q(className: "tile-picture").resolvedStyle.backgroundImage.texture;
        }

        private Texture2D Offered()
        {
            return _flight.Q("again-picture").resolvedStyle.backgroundImage.texture;
        }

        private void CheckChosen(string name)
        {
            CollectionAssert.AreEqual(new[] { name }, ShipTiles().Where(tile => tile.ClassListContains("chosen")).Select(tile => tile.tooltip));
            CollectionAssert.AreEqual(new[] { "Mochi", "Mochi 2" }, ShipTiles().Select(tile => tile.tooltip), "The order never changes");
        }

        private static void SetSale(Entity ship, int number = 1)
        {
            var order = World.GetComponentData<Collector>(ship);
            order.LastSale = new CargoSale { Number = number, Cells = 7, Paid = 70 };
            World.SetComponentData(ship, order);
        }

        private static Texture2D Photo(Entity ship)
        {
            return Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<ClayShipSystem>()
                .Picture(World.GetComponentData<ShipDesign>(ship).Number);
        }

        private Texture2D TakePhoto()
        {
            return (Texture2D)typeof(Shipyard).GetMethod("Photograph", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(_yard, null);
        }

        // The whole ship, filling the square, on nothing.
        private static void CheckPhoto(Texture2D picture)
        {
            Assert.IsTrue(picture != null, "No picture");
            Assert.AreEqual((ShipPicture.Pixels, ShipPicture.Pixels), (picture.width, picture.height));
            var pixels = Pixels(picture);
            var size = picture.width;
            var solid = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].a > 200).ToList();
            var (left, right) = (solid.Min(i => i % size), solid.Max(i => i % size));
            var (low, high) = (solid.Min(i => i / size), solid.Max(i => i / size));
            Assert.Greater(Mathf.Max(right - left, high - low), 0.75f * size, "Too small");
            Assert.IsTrue(left > 0 && low > 0 && right < size - 1 && high < size - 1, $"Cut off: {left} to {right}, {low} to {high}");
            Assert.AreEqual(size / 2f, (left + right) / 2f, 0.1f * size, "Across the middle");
            Assert.That(solid.Count / (float)pixels.Length, Is.InRange(0.1f, 0.85f));
            foreach (var corner in new[] { 0, size - 1, pixels.Length - size, pixels.Length - 1 })
            {
                Assert.AreEqual(0, pixels[corner].a, "The sky is in the picture");
            }
            Assert.Greater(solid.Average(i => pixels[i].r + pixels[i].g + pixels[i].b), 150, "Too dark to see");
        }

        private static Color32[] Pixels(Texture2D picture)
        {
            var target = RenderTexture.GetTemporary(picture.width, picture.height, 0, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            Graphics.Blit(picture, target);
            RenderTexture.active = target;
            var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
            var pixels = copy.GetPixels32();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(copy);
            return pixels;
        }

        private IEnumerator LaunchMochi()
        {
            yield return OpenYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
        }

        // Two meshes, two paints, and nothing of the authored ship left on either.
        private static void CheckOwnClay(Entity first, Entity second)
        {
            using var shells = World.CreateEntityQuery(typeof(OwnedClay));
            using var worn = shells.ToComponentDataArray<OwnedClay>(Allocator.Temp);
            Assert.AreEqual(2, worn.Length);
            Assert.AreNotSame(worn[0].Mesh.Value, worn[1].Mesh.Value);
            Assert.AreNotSame(worn[0].Paint.Value, worn[1].Paint.Value);
            Assert.AreEqual(worn[0].Mesh.Value.bounds, worn[1].Mesh.Value.bounds);
            Assert.AreEqual(0, Launches());
            var pieces = new[] { first, second }.Select(ship =>
                World.GetBuffer<ReplacedClay>(ship).Reinterpret<Entity>().ToNativeArray(Allocator.Temp).ToArray()).ToArray();
            Assert.AreEqual(pieces[0].Length, pieces[1].Length);
            CollectionAssert.IsEmpty(pieces[0].Intersect(pieces[1]));
            foreach (var piece in pieces.SelectMany(piece => piece))
            {
                Assert.IsTrue(World.Exists(piece));
            }
            Assert.AreEqual(2, World.GetBuffer<ExhaustPlume>(second).Length);
        }
    }
}
