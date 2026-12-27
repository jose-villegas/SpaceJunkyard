using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using UnityEditor;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The ship, the map and the money shrink to their icons, and make room for each other.
    public partial class ShipyardTests
    {
        // What is not clear in each picture, from its top left corner, as a share of its size.
        private static readonly Dictionary<Texture, Vector2[]> Ink = new();
        private static readonly string[] FlightIcons = { "ship-toggle", "money-toggle", "orbit-toggle", "time-toggle", "fleet-toggle" };

        // On every screen: no icon moves in any size of its panel, closed there is nothing but the icon, and the corner at
        // the top left stays empty. The orders stand in the same place in the open ship panel and in its line.
        [UnityTest]
        public IEnumerator FlightShrinksToIconsThatNeverMove()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            yield return Within(5, () => Shown(_flight.Q("fleet-toggle")));
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var panels = FlightIcons.ToDictionary(name => name, name => Icon(resources, name).parent);
            var orders = new[] { _root.Q("collect"), _root.Q("sell") };
            try
            {
                foreach (var screen in FlightScreens().Append(("Desktop", 1600, 900, 96f, 0f, 100)))
                {
                    var where = $"{screen.Item1} at {screen.Item6}%";
                    yield return UseFlightScreen(screen, resources);
                    foreach (var name in FlightIcons)
                    {
                        yield return Fold(resources, name, PanelSize.Icon);
                    }
                    var places = FlightIcons.ToDictionary(name => name, name => Icon(resources, name).worldBound);
                    var area = _root.Q<SafeArea>().worldBound;
                    var edge = places["ship-toggle"].xMin - area.xMin;
                    var corner = new Rect(area.xMin, area.yMin, edge + 48, edge + 48);
                    foreach (var name in FlightIcons)
                    {
                        Assert.AreEqual(places[name], panels[name].worldBound, $"{where}: {name} is not alone");
                        var hit = _root.panel.Pick(places[name].center);
                        Assert.AreEqual(name, hit?.name, $"{where}: a finger on {name} hits {hit}");
                    }
                    Assert.AreEqual("$200", Icon(resources, "money-toggle").Q<Label>(className: "fold-value").text, where);

                    foreach (var name in FlightIcons)
                    {
                        foreach (var size in name == "ship-toggle" ? new[] { PanelSize.Open, PanelSize.Line } : new[] { PanelSize.Open })
                        {
                            yield return Fold(resources, name, size);
                            foreach (var other in FlightIcons)
                            {
                                var (was, now) = (places[other], Icon(resources, other).worldBound);
                                // Beside the rounding of its sums, far less than a pixel.
                                Assert.Less(Vector2.Distance(was.min, now.min) + Vector2.Distance(was.max, now.max), 0.01f, $"{where}: {name} moved {other}");
                                Assert.IsFalse(panels[other].worldBound.Overlaps(corner), $"{where}: {other} is in the corner of the menu");
                            }
                        }
                    }
                    var line = orders.Select(order => order.worldBound).ToArray();
                    Assert.AreEqual(48, panels["ship-toggle"].layout.height, 1, $"{where}: one line");
                    Assert.IsFalse(Shown(_root.Q("status")) || Shown(_root.Q("fuel-percent")), $"{where}: the line has no values");
                    CheckBadge(where);
                    yield return Fold(resources, "ship-toggle", PanelSize.Open);
                    CollectionAssert.AreEqual(line, orders.Select(order => order.worldBound).ToArray(), $"{where}: the orders moved");
                    Assert.AreEqual(line[0].yMin, line[1].yMin, $"{where}: side by side");
                    Assert.IsTrue(orders.All(Shown) && Shown(_root.Q("status")), where);
                    CheckBadge(where);
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        // Sign above word, both whole and in one ink, in buttons as large as ever. All words of a row have one size.
        [UnityTest]
        public IEnumerator Flight_OrdersCarryTheirSignInEveryLanguage()
        {
            yield return new EnterPlayMode();
            // Launched from the yard, so the ship has a berth to come back to.
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            Press("launch");
            yield return EnterFlight();
            _root = _flight;
            HoldBattery(Ship(World));
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                yield return CheckOrders("sell", "coins");
                yield return Sell(Ship(World), 5);
                yield return CheckOrders("refit", "pencil-ruler");
            }
            finally
            {
                var text = (Localizer)LocalizerHost.Current;
                text.Use(text.Source);
                settings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(saved);
            }
        }

        private IEnumerator CheckOrders(string second, string sign)
        {
            var text = (Localizer)LocalizerHost.Current;
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var orders = new[] { (Button: _root.Q<Button>("collect"), Sign: "magnet"), (Button: _root.Q<Button>(second), Sign: sign) };
            var sizes = new HashSet<float>();
            foreach (var screen in FlightScreens().Concat(UiSize.Choices.SelectMany(size => new[]
                         { ("Tablet", 2360, 1640, 264f, 0f, size), ("Desktop", 1600, 900, 96f, 0f, size) })))
            {
                yield return UseFlightScreen(screen, resources);
                yield return Fold(resources, "ship-toggle", PanelSize.Open);
                yield return LocksSettle(_root);
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    yield return null;
                    foreach (var (button, picture) in orders)
                    {
                        var where = $"{screen.Item1} at {screen.Item6}%, {language.Code}: '{button.text}'";
                        var (look, room) = (button.resolvedStyle, button.contentRect);
                        Assert.IsTrue(Shown(button), $"{where} is hidden");
                        Assert.AreEqual(44, button.layout.height, 0.6f, where);
                        Assert.AreEqual(picture, look.backgroundImage.texture?.name, where);
                        AssertColour(look.color, look.unityBackgroundImageTintColor, $"{where}: one ink");
                        var words = button.MeasureTextSize(button.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                        Assert.LessOrEqual(words.x, room.width + 0.5f, $"{where} is cut");
                        // Scripts with tall lines have as much air above their letters.
                        Assert.LessOrEqual(words.y, room.height + 1, $"{where} reaches into its sign");
                        Assert.GreaterOrEqual(look.fontSize * DpPerPoint, 10.95f, where);
                        Assert.AreEqual(orders[0].Button.resolvedStyle.fontSize, look.fontSize, $"{where}: one size");
                        sizes.Add(look.fontSize);
                    }
                }
                text.Use(text.Source);
            }
            CollectionAssert.AreEquivalent(new[] { 11f, 13f, 14f }, sizes, "One size to a layout");
        }

        // The badge is the same for every state and pinned over the corner of the icon.
        private void CheckBadge(string where)
        {
            var (badge, icon) = (_root.Q("ship-state").worldBound, _root.Q("ship-toggle").worldBound);
            Assert.IsTrue(Shown(_root.Q("ship-state")), where);
            Assert.AreEqual(icon.xMax + 3, badge.xMax, 1, where);
            Assert.AreEqual(icon.yMin - 3, badge.yMin, 1, where);
        }

        // The money at the top has a document of its own, which needs the palette too.
        [UnityTest]
        public IEnumerator TheMoneyIsGoldOpenAndClosed()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var closed = resources.Q(className: "closed-face");
            var gold = PaletteTests.Named("money");
            AssertColour(gold, resources.Q("cash").resolvedStyle.color, "The money");
            yield return Fold(resources, "money-toggle", PanelSize.Icon);
            AssertColour(gold, closed.Q(className: "fold-picture").resolvedStyle.unityBackgroundImageTintColor, "The coins on the closed panel");
            AssertColour(gold, closed.Q(className: "fold-value").resolvedStyle.color, "The money on the closed panel");
        }

        // Open and closed, on every screen: what an icon shows stands in its middle. So does the picture under every badge
        // there is, clear of it. A badge added later fails here until it shows.
        [UnityTest]
        public IEnumerator EveryPictureIsInTheMiddleAndClearOfItsBadge()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            HoldBattery(Ship(World));
            SetSale(Ship(World));
            // Something to say all the time.
            SetPhase(Ship(World), CollectionPhase.NoFuelRoute);
            SetCash(2480);
            _root = _flight;
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            yield return OpenTime();
            SpaceJunkyardTests.Submit(_root.Q<Button>("pause"));
            yield return Within(5, () => new[] { "ship-state", "fleet-state", "time-stopped" }.All(badge => Shown(_root.Q(badge))));
            try
            {
                foreach (var screen in FlightScreens().Concat(UiSize.Choices.Select(size => ("Desktop", 1600, 900, 96f, 0f, size))))
                {
                    yield return UseFlightScreen(screen, resources);
                    foreach (var size in new[] { PanelSize.Icon, PanelSize.Open })
                    {
                        foreach (var name in FlightIcons)
                        {
                            yield return Fold(resources, name, size);
                            yield return CheckIcon(Icon(resources, name), size, $"{screen.Item1} at {screen.Item6}%, {name} {size}");
                        }
                        ButtonRole.Give(_root.Q<Button>("again"), ButtonRole.Refused);
                        _root.Q<PanelBadge>("again-state").Show(MessageLevel.Error, BadgeSign.Money);
                        yield return LayoutSettles();
                        CheckBadges(size, $"{screen.Item1} at {screen.Item6}%, {size}");
                    }
                    // A ship without a photo, and one more like it.
                    var tiles = new[] { ShipTiles().Single(), _root.Q("again") };
                    var photo = tiles[0].Q(className: "tile-picture").style.backgroundImage;
                    foreach (var tile in tiles)
                    {
                        tile.Q(className: "tile-picture").style.backgroundImage = StyleKeyword.Null;
                        tile.AddToClassList("unknown");
                    }
                    yield return LayoutSettles();
                    CheckBadges(PanelSize.Open, $"{screen.Item1} at {screen.Item6}%, no photo");
                    foreach (var tile in tiles)
                    {
                        tile.RemoveFromClassList("unknown");
                        tile.Q(className: "tile-picture").style.backgroundImage = photo;
                    }
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                Camera.main.targetTexture = null;
                LeavePhone(null);
            }
        }

        private static IEnumerator CheckIcon(Button icon, PanelSize size, string where)
        {
            var face = icon.Q(className: size == PanelSize.Icon ? "closed-face" : "open-face");
            // It rolls to the front first.
            yield return Within(2, () => face.worldBound.height > face.layout.height * 0.99f);
            var middle = icon.worldBound.center.x;
            foreach (var part in face.Children().Where(Shown))
            {
                Assert.AreEqual(middle, part.worldBound.center.x, 0.51f, $"{where}: {part} is off the middle");
            }
            var picture = face.Q(className: "fold-picture").worldBound;
            foreach (var value in face.Children().Skip(1).Where(Shown))
            {
                // The box of a line begins above its digits.
                Assert.LessOrEqual(picture.yMax, value.worldBound.yMin + 1.51f, $"{where}: the picture covers its number");
            }
        }

        // The sign gives the picture and the level the colour, whichever two come together. Only what is short has its own
        // colour at every level, and shares its picture with another sign.
        [UnityTest]
        public IEnumerator EverySignHasItsPictureAtEveryLevel()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var badge = new PanelBadge();
            _root.Q<SafeArea>().Add(badge);
            var look = badge.Q(className: "badge-sign").resolvedStyle;
            var colours = new HashSet<Color>();
            var lacks = new Dictionary<BadgeSign, (string Colour, BadgeSign Like)>
            {
                [BadgeSign.Energy] = ("energy", BadgeSign.Empty), [BadgeSign.Empty] = ("energy", BadgeSign.Energy),
                [BadgeSign.Fuel] = ("fuel", BadgeSign.Refueling)
            };
            foreach (MessageLevel level in System.Enum.GetValues(typeof(MessageLevel)))
            {
                badge.Show(level);
                yield return LayoutSettles();
                var colour = look.unityBackgroundImageTintColor;
                Assert.IsTrue(colours.Add(colour), $"{level}: the colour of another level");
                var pictures = new Dictionary<BadgeSign, Texture>();
                foreach (BadgeSign sign in System.Enum.GetValues(typeof(BadgeSign)))
                {
                    badge.Show(level, sign);
                    yield return LayoutSettles();
                    var picture = look.backgroundImage.texture;
                    Assert.IsNotNull(picture, $"{sign} at {level}: no picture");
                    pictures.Add(sign, picture);
                    AssertColour(lacks.TryGetValue(sign, out var lack) ? PaletteTests.Named(lack.Colour) : colour, look.unityBackgroundImageTintColor, $"{sign} at {level}");
                }
                foreach (var (sign, lack) in lacks)
                {
                    Assert.AreSame(pictures[lack.Like], pictures[sign], $"{sign} at {level}: the picture of {lack.Like}");
                }
                Assert.AreEqual(pictures.Count - 2, pictures.Values.Distinct().Count(), $"{level}: a picture for every other sign");
            }
            badge.RemoveFromHierarchy();
        }

        private static void CheckBadges(PanelSize size, string where)
        {
            var badges = Object.FindObjectsByType<UIDocument>().Where(document => document.rootVisualElement != null)
                .SelectMany(document => document.rootVisualElement.Query<PanelBadge>().ToList()).ToList();
            Assert.IsNotEmpty(badges);
            foreach (var badge in badges)
            {
                var holder = badge.parent;
                var at = $"{where}, {holder.name}";
                // The messages open and close by themselves.
                var own = holder.name == "message-panel" ? SizeOf(holder) : size;
                if (!Shown(badge))
                {
                    Assert.AreEqual(PanelSize.Icon, size, $"{at}: a badge that this test never sees");
                    continue;
                }
                // A panel has its badge on its icon, of which one face shows.
                var icon = holder.ClassListContains("fold") ? holder.Q<Button>(className: "fold-icon") : holder;
                var face = holder == icon ? holder : icon.Q(className: own == PanelSize.Icon ? "closed-face" : "open-face");
                Assert.AreEqual(icon.worldBound.xMax + 3, badge.worldBound.xMax, 1, $"{at}: the one place of a badge");
                Assert.AreEqual(icon.worldBound.yMin - 3, badge.worldBound.yMin, 1, $"{at}: the one place of a badge");
                // It hangs over the corner, and over nothing else there is to press.
                foreach (var other in icon.panel.visualTree.Query<Button>().Where(button => Shown(button) && button != icon).ToList())
                {
                    Assert.Greater(Between(badge, other), 0, $"{at}: the badge at {badge.worldBound} is on {other.name} at {other.worldBound}");
                }
                var pictures = face.Query().Where(part => part.resolvedStyle.backgroundImage.texture != null && part.parent != badge && Shown(part)).ToList();
                Assert.IsNotEmpty(pictures, $"{at}: no picture");
                foreach (var picture in pictures)
                {
                    Assert.AreEqual(icon.worldBound.center.x, picture.worldBound.center.x, 0.51f, $"{at}: {picture} is off the middle");
                    Assert.Greater(Gap(badge, picture), 0, $"{at}: {picture} touches its badge at {badge.worldBound}");
                }
            }
        }

        // From the round badge to a button with round corners.
        private static float Between(VisualElement badge, VisualElement button)
        {
            var (plate, box) = (badge.worldBound, button.worldBound);
            var round = Mathf.Min(button.resolvedStyle.borderTopLeftRadius, Mathf.Min(box.width, box.height) / 2);
            var beyond = plate.center - box.center;
            beyond = new Vector2(Mathf.Abs(beyond.x), Mathf.Abs(beyond.y)) - box.size / 2 + round * Vector2.one;
            return Vector2.Max(beyond, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(beyond.x, beyond.y), 0) - round - plate.width / 2;
        }

        // From the round badge to the nearest that is drawn of a picture. A ship's photo lies under its badge.
        private static float Gap(VisualElement badge, VisualElement picture)
        {
            if (picture.name != "again-picture" && AssetDatabase.GetAssetPath(picture.resolvedStyle.backgroundImage.texture) == "")
            {
                return float.PositiveInfinity;
            }
            var plate = badge.worldBound;
            return Drawn(picture).Min(point => Vector2.Distance(plate.center, point)) - plate.width / 2;
        }

        // Where a picture is not clear, on the screen.
        private static IEnumerable<Vector2> Drawn(VisualElement picture)
        {
            var texture = (Texture2D)picture.resolvedStyle.backgroundImage.texture;
            if (!Ink.TryGetValue(texture, out var points))
            {
                var path = AssetDatabase.GetAssetPath(texture);
                var (width, height) = (texture.width, texture.height);
                Color32[] pixels;
                if (path == "")
                {
                    pixels = Pixels(texture);
                }
                else
                {
                    var copy = new Texture2D(2, 2);
                    copy.LoadImage(System.IO.File.ReadAllBytes(path));
                    (width, height) = (copy.width, copy.height);
                    pixels = copy.GetPixels32();
                    Object.DestroyImmediate(copy);
                }
                points = pixels.Select((colour, i) => (colour.a, new Vector2((i % width + 0.5f) / width, 1 - (i / width + 0.5f) / height)))
                    .Where(pixel => pixel.a > 127).Select(pixel => pixel.Item2).ToArray();
                Ink.Add(texture, points);
            }
            var at = picture.worldBound;
            return points.Select(point => at.position + point * at.size);
        }

        // Whatever unfolds in flight: a panel that is added later and forgets its size fails here.
        [UnityTest]
        public IEnumerator EveryFlightPanelComesBackAsItWasLeft()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var before = Folds();
            CollectionAssert.AreEquivalent(new[] { "selection-panel:Open", "resources-panel:Open", "orbit-panel:Open", "simulation-panel:Icon", "fleet-panel:Open" }, before,
                "A new game, with the orbit opened");
            // The ship becomes a line, and the others change to what they were not.
            foreach (var panel in FoldPanels())
            {
                SpaceJunkyardTests.Submit(panel.Q<Button>(className: "fold-icon"));
            }
            yield return null;
            var left = Folds();
            CollectionAssert.IsEmpty(before.Intersect(left));
            CollectionAssert.Contains(left, "selection-panel:Line");
            yield return FlyWithOrbit(false);
            CollectionAssert.AreEquivalent(left, Folds(), "In the next game");
        }

        // The messages are there only with something to say, and have a test of their own.
        private static List<VisualElement> FoldPanels()
        {
            return new[] { "Commands", "Resources" }.SelectMany(name => GameObject.Find(name).GetComponent<UIDocument>().rootVisualElement
                .Query(className: "panel").Where(panel => panel.ClassListContains("fold") && panel.name != "message-panel").ToList()).ToList();
        }

        private static List<string> Folds()
        {
            return FoldPanels().Select(panel => $"{panel.name}:{SizeOf(panel)}").ToList();
        }

        private static void CheckLeftColumn(VisualElement resources, VisualElement messages, VisualElement ship, string where)
        {
            var money = resources.Q("resources-panel").worldBound;
            Assert.GreaterOrEqual(messages.worldBound.yMin, money.yMax, $"{where}: the messages cover the money");
            Assert.LessOrEqual(messages.worldBound.yMax, ship.worldBound.yMin, $"{where}: the messages cover the ship's panel");
        }

        // From a warning up the level decides the sign, below that what the ship is doing. The closed map tells the arrival.
        [UnityTest]
        public IEnumerator TheShipsIconShowsItsState()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            var badge = _flight.Q("ship-state");
            var arrival = _flight.Q("folded-clock");
            yield return Within(5, () => Says(badge, "info", "idle"));
            Assert.IsFalse(Shown(arrival));
            foreach (var phase in new[] { CollectionPhase.NoFuelRoute, CollectionPhase.NoBuyer })
            {
                SetPhase(ship, phase);
                yield return Within(5, () => Says(badge, "error"));
            }
            // What does not work comes before what is low.
            foreach (var charge in new[] { 0.1, 0 })
            {
                yield return SetCharge(ship, charge);
                Assert.IsTrue(Says(badge, "error"), $"At {charge:P0}");
            }
            // It takes no order until it has charged a little. Nothing waits for that, so the sign keeps still.
            SetPhase(ship, CollectionPhase.Idle);
            yield return Within(5, () => Says(badge, "warning", "empty"));
            AssertColour(PaletteTests.Named("energy"), badge.Q(className: "badge-sign").resolvedStyle.unityBackgroundImageTintColor, "Empty");
            Assert.IsFalse(((PanelBadge)badge).Moving, "No work waits");
            Assert.IsFalse(_flight.Q("collect").enabledSelf);
            yield return SetCharge(ship, 0.005);
            yield return Within(5, () => Says(badge, "info", "idle"));
            Assert.IsTrue(_flight.Q("collect").enabledSelf, "Gone as soon as it takes orders");
            // Energy first, which stops the work at once.
            SetFuel(ship, 0.1);
            Work(ship);
            yield return Within(5, () => Says(badge, "warning", "energy"));
            yield return SetCharge(ship, 0.9);
            yield return Within(5, () => Says(badge, "warning", "fuel"));
            SetFuel(ship, 1);
            SetPhase(ship, CollectionPhase.Idle);
            yield return Within(5, () => Says(badge, "info", "idle"));
            // Too little for the burns of an order, however full the battery looks.
            var energy = World.GetComponentData<ShipEnergy>(ship);
            var ignition = energy.Ignition;
            energy.Ignition = energy.Capacity;
            World.SetComponentData(ship, energy);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            Assert.AreEqual("", Said(), "Nobody is told what to do next");
            SetPhase(ship, CollectionPhase.Searching);
            yield return Within(5, () => Says(badge, "warning", "energy") && Said() == "");
            Assert.AreEqual("Low battery", _flight.Q<Label>("status").text);
            Assert.IsFalse(_flight.Q("collect").enabledSelf);
            _root = _flight;
            foreach (var size in new[] { PanelSize.Line, PanelSize.Icon, PanelSize.Open })
            {
                yield return Fold(null, "ship-toggle", size);
                Assert.IsTrue(Shown(badge) && Says(badge, "warning", "energy"), $"{size}: why does it stay?");
                Assert.AreEqual("", Said(), $"{size}: said once");
            }
            SetPhase(ship, CollectionPhase.Idle);
            energy.Ignition = ignition;
            World.SetComponentData(ship, energy);
            yield return Within(5, () => Says(badge, "info", "idle"));
            var sign = badge.Q(className: "badge-sign").resolvedStyle.backgroundImage.texture;
            PressFlight("collect");
            yield return Within(10, () => Says(badge, "info", "flying"));
            yield return null;
            Assert.AreNotSame(sign, badge.Q(className: "badge-sign").resolvedStyle.backgroundImage.texture, "Another sign");
            StringAssert.IsMatch(@"^\d+:\d{2}$", Figures(arrival));
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            bridge.RequestPause(true);
            yield return Within(5, () => bridge.Paused);
            var seconds = (int)System.Math.Ceiling(World.GetComponentData<OrbitTransfer>(ship).UntilArrival);
            var hidden = $"{seconds / 60}:{seconds % 60:00}";
            Assert.AreEqual(hidden, Figures(arrival), "The closed icon counts down to the meeting");
            yield return Fold(null, "orbit-toggle", PanelSize.Open);
            Assert.AreEqual(hidden, Figures(_flight.Q("map-clock")));
            bridge.RequestPause(false);
            yield return Wait(1.5f);
            Assert.AreEqual(hidden, Figures(arrival));
            yield return Fold(null, "orbit-toggle", PanelSize.Icon);
            yield return Within(2, () => Figures(arrival) != hidden);
        }

        [UnityTest]
        public IEnumerator TheReaderFollowsTheMapUntilFlightEnds()
        {
            yield return new EnterPlayMode();
            var previous = AssistiveSupport.screenReaderStatusOverride;
            try
            {
                AssistiveSupport.screenReaderStatusOverride = AssistiveSupport.ScreenReaderStatusOverride.ForceEnabled;
                yield return FlyWithOrbit(false);
                var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
                yield return Within(60, () => bridge.CanCollect && AssistiveSupport.activeHierarchy != null);
                yield return Fold(null, "orbit-toggle", PanelSize.Icon);
                Assert.IsTrue(bridge.RequestCollection());
                yield return Within(10, () => Shown(_root.Q("folded-clock")));
                bridge.RequestPause(true);
                yield return Within(5, () => bridge.Paused);
                var ship = bridge.Selected;
                var flight = World.GetComponentData<OrbitTransfer>(ship);
                yield return ReadAndToggleMap((int)System.Math.Ceiling(flight.UntilArrival), bridge.Exposure.Ends);

                // Pause after the meeting, while the second burn is still running.
                var orbit = World.GetComponentData<Orbiter>(ship);
                var mass = World.GetComponentData<Orbitable>(World.GetComponentData<OrbiterPoint>(ship).Body).Mass;
                flight.Advance(ref orbit, mass, (flight.UntilArrival + flight.Remaining) / 2);
                Assert.IsTrue(flight.Circularizing && flight.Remaining > 0 && flight.UntilArrival < 0);
                World.SetComponentData(ship, orbit);
                World.SetComponentData(ship, flight);
                yield return Within(5, () => !Shown(_root.Q("map-clock")));
                yield return Fold(null, "orbit-toggle", PanelSize.Icon);
                Assert.IsFalse(Shown(_root.Q("folded-clock")));
                Assert.AreEqual(LocalizerHost.Current.Get("hud.orbit"), AssistiveSupport.activeHierarchy.rootNodes[0].label);
                yield return Fold(null, "orbit-toggle", PanelSize.Open);
                Assert.IsFalse(Shown(_root.Q("map-clock")));
                yield return OpenYard();
                Assert.IsNull(AssistiveSupport.activeHierarchy);
            }
            finally
            {
                AssistiveSupport.screenReaderStatusOverride = previous;
            }
        }

        [UnityTest]
        public IEnumerator TheReaderLeavesTheMapDuringRefitAndReturnsWithFlight()
        {
            yield return new EnterPlayMode();
            var previous = AssistiveSupport.screenReaderStatusOverride;
            try
            {
                AssistiveSupport.screenReaderStatusOverride = AssistiveSupport.ScreenReaderStatusOverride.ForceEnabled;
                yield return LaunchMochi();
                yield return Sell(Ship(World), 10);
                yield return Within(5, () => AssistiveSupport.activeHierarchy != null);
                var state = AssistiveSupport.activeHierarchy.rootNodes[0].state;
                yield return OpenBay();
                Assert.IsNull(AssistiveSupport.activeHierarchy, "The flight is still loaded under the refit");
                Press("cancel");
                yield return LeaveBay();
                yield return Within(5, () => AssistiveSupport.activeHierarchy != null);
                var restored = AssistiveSupport.activeHierarchy.rootNodes[0];
                Assert.AreEqual(AccessibilityRole.Button, restored.role);
                Assert.AreEqual(LocalizerHost.Current.Get("hud.orbit"), restored.label);
                Assert.AreEqual(state, restored.state);
                Assert.IsTrue(Field<System.Func<bool>>(restored, "invoked")());
                yield return Within(5, () => restored.state != state);
            }
            finally
            {
                AssistiveSupport.screenReaderStatusOverride = previous;
            }
        }

        private IEnumerator ReadAndToggleMap(int seconds, MapEnds ends)
        {
            var text = (Localizer)LocalizerHost.Current;
            var toggle = _root.Q<Button>("orbit-toggle");
            var expected = $"{seconds / 60}:{seconds % 60:00}";
            foreach (var open in new[] { false, true, false })
            {
                text.Use(text.Set.Find(open ? "de" : "ja"));
                yield return LayoutSettles();
                var rows = AssistiveSupport.activeHierarchy.rootNodes.Where(row => row.isActive).ToArray();
                Assert.AreEqual(open ? 3 : 1, rows.Length);
                var button = rows[0];
                Assert.AreEqual(AccessibilityRole.Button, button.role);
                StringAssert.StartsWith(text.Get("hud.orbit"), button.label);
                Assert.AreEqual(open ? AccessibilityState.Expanded : AccessibilityState.None, button.state);
                StringAssert.Contains(text.Format("map.arrival", "m", seconds / 60, "s", seconds % 60),
                    open ? rows[1].label : button.label);
                if (open)
                {
                    StringAssert.Contains(text.Format("map.pe", "p", ends.Low.Value / 10.0), rows[2].label);
                    StringAssert.Contains(text.Format("map.ap", "a", ends.High.Value / 10.0), rows[2].label);
                }
                Assert.AreEqual(expected, Figures(_root.Q(open ? "map-clock" : "folded-clock")));
                // Unity exposes the events but only the device can send them.
                Field<System.Action<AccessibilityNode, bool>>(button, "focusChanged")(button, true);
                Assert.AreSame(toggle, toggle.panel.focusController.focusedElement);
                Assert.IsTrue(Field<System.Func<bool>>(button, "invoked")());
                yield return Within(5, () => Shown(_root.Q("map-clock")) != open);
                Assert.AreEqual(expected, Figures(_root.Q(open ? "folded-clock" : "map-clock")));
            }
            text.Use(text.Source);
        }

        private static bool Says(VisualElement badge, params string[] looks)
        {
            return badge.GetClasses().Except(new[] { "badge" }).OrderBy(name => name).SequenceEqual(looks.OrderBy(name => name));
        }

        [TestCase(0, "$0")]
        [TestCase(999, "$999")]
        [TestCase(1000, "$1k")]
        [TestCase(2480, "$2.4k")]
        [TestCase(9999, "$9.9k")]
        [TestCase(12999, "$12k")]
        [TestCase(999999, "$999k")]
        [TestCase(1250000, "$1.2M")]
        [TestCase(45600000, "$45M")]
        public void MoneyIsShortOnItsIcon(long cash, string words)
        {
            Assert.AreEqual(words, SalvageHud.Short(cash));
        }

        private Button Icon(VisualElement resources, string name)
        {
            return _root.Q<Button>(name) ?? resources.Q<Button>(name);
        }

        private static PanelSize SizeOf(VisualElement panel)
        {
            return panel.ClassListContains("line") ? PanelSize.Line : panel.ClassListContains("open") ? PanelSize.Open : PanelSize.Icon;
        }

        // Taps an icon until its panel has this size.
        private IEnumerator Fold(VisualElement resources, string name, PanelSize size)
        {
            var icon = Icon(resources, name);
            for (var taps = 0; SizeOf(icon.parent) != size; taps++)
            {
                Assert.Less(taps, 3, $"{name} never gets {size}");
                SpaceJunkyardTests.Submit(icon);
            }
            yield return LayoutSettles();
            Assert.AreEqual(size, SizeOf(icon.parent), $"{name} did not stay {size}");
        }

        private static IEnumerator LayoutSettles()
        {
            for (var i = 0; i < 4; i++)
            {
                yield return null;
            }
            // A button just pressed is a little larger until it has come back.
            var buttons = Object.FindObjectsByType<UIDocument>().Where(document => document.rootVisualElement != null)
                .SelectMany(document => document.rootVisualElement.Query<Button>().ToList()).ToList();
            yield return Within(2, () => buttons.All(button => button.style.scale.keyword == StyleKeyword.Null));
        }
    }
}
