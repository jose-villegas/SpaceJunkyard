using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // A value has the colour of what it counts, its sign, its label and its number alike, wherever it stands.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator Yard_EachValueHasTheColourOfItsKind()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var kinds = new Dictionary<string, (string Sign, string Number)>
            {
                ["cost-row"] = ("money", "money"), ["left-row"] = ("money", "money"), ["cargo-row"] = ("cargo", "cargo"),
                ["collect-row"] = ("collect", "collect"), ["flights-row"] = ("fuel", "fuel"), ["weight-row"] = ("weight", "weight"),
                ["burn-row"] = ("text", "text"), ["energy-row"] = ("energy", "energy"), ["charge-row"] = ("sunlight", "energy")
            };
            CollectionAssert.AreEquivalent(kinds.Keys, _root.Q("design").Query(className: "spec").ToList().Select(row => row.name));
            foreach (var (name, (sign, number)) in kinds)
            {
                AssertKind(_root.Q(name), sign, number);
                // Only the neutral ones tell the label from the number by its colour.
                AssertColour(PaletteTests.Named(number is "text" or "collect" ? "text-quiet" : number), _root.Q(name).Q(className: "caption").resolvedStyle.color, $"{name}: its label");
            }

            // What is wrong comes before the kind, for as long as it is wrong.
            LoadMochi();
            Tap("hold.large");
            yield return null;
            yield return null;
            Assert.AreEqual("-$50", _root.Q<Label>("left").text);
            AssertKind(_root.Q("left-row"), "over", "over");
            AssertColour(PaletteTests.Named("over"), _root.Q("left-row").Q(className: "caption").resolvedStyle.color, "Its label too");
            AssertKind(_root.Q("cost-row"), "money", "money");
            Press("undo");
            yield return null;
            yield return null;
            AssertKind(_root.Q("left-row"), "money", "money");
        }

        [UnityTest]
        public IEnumerator Yard_WhatAPartAddsLiesInAHollow()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            foreach (var (id, sign, number) in new[]
                {
                    ("drive.booster", "text", "text"), ("tank.standard", "fuel", "fuel"), ("solar.wing", "sunlight", "energy"),
                    ("collector.scoop", "collect", "collect"), ("hold.standard", "cargo", "cargo"), ("hold.large", "cargo", "cargo"),
                    ("frame.beam", "text", "text")
                })
            {
                var label = _root.Q(id).Q<Label>("effect");
                var effect = label.resolvedStyle;
                AssertColour(PaletteTests.Named(sign), effect.unityBackgroundImageTintColor, $"{id}: the sign");
                AssertColour(PaletteTests.Named(number), effect.color, $"{id}: the number");
                if (id == "frame.beam")
                {
                    Assert.AreEqual(0, PaletteTests.Face(label).a, "A word, no value");
                }
                else
                {
                    AssertColour(PaletteTests.Named("hollow"), PaletteTests.Face(label), $"{id}: the hollow");
                }
            }
        }

        // Picture, value and price stand under each other inside the card, whole, on a phone and a desktop.
        [UnityTest]
        public IEnumerator Yard_EveryValueFitsItsCardInEveryLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            var layouts = new HashSet<bool>();
            try
            {
                UiSize.Choose(100);
                foreach (var (width, height, dpi) in new[] { (1334, 750, 326f), (1600, 900, 96f) })
                {
                    yield return UseScreen(width, height, dpi);
                    layouts.Add(_root.Q("yard").ClassListContains("compact"));
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        yield return null;
                        yield return null;
                        foreach (var card in Cards())
                        {
                            var where = $"{language.Code} at {width}x{height}: {card.name}";
                            var (picture, value, price) = (card.Q("thumb"), card.Q<Label>("effect"), card.Q<Label>("price"));
                            var words = value.MeasureTextSize(value.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                            Assert.LessOrEqual(words.x, value.contentRect.width + 1, $"{where}: '{value.text}'");
                            Assert.LessOrEqual(value.layout.width, card.contentRect.width + 0.1f, $"{where}: '{value.text}'");
                            Assert.LessOrEqual(picture.layout.yMax, value.layout.yMin + 1, $"{where}: the picture");
                            Assert.LessOrEqual(value.layout.yMax, price.layout.yMin + 1, $"{where}: the price");
                            Assert.LessOrEqual(price.layout.yMax, card.contentRect.yMax + 1, $"{where}: the edge of the card");
                        }
                    }
                }
                Assert.AreEqual(2, layouts.Count, "Small cards and large ones");
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator Flight_EachValueHasTheColourOfItsKind()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            foreach (var (name, number, bar) in new[] { ("fuel", "fuel-value", "fuel-bar"), ("energy", "energy-value", "energy"), ("cargo", "cargo-value", "cargo") })
            {
                AssertColour(PaletteTests.Named(name), _flight.Q(number).resolvedStyle.color, $"{name}: the number");
                AssertColour(PaletteTests.Named(bar), PaletteTests.Face(_flight.Q($"{name}-fill")), $"{name}: the bar");
                AssertColour(PaletteTests.Named(name), _flight.Q($"{name}-label").resolvedStyle.color, $"{name}: its label");
            }
            foreach (var (sign, colour) in new[]
                {
                    ("reading-fuel", "fuel"), ("reading-cargo", "cargo"), ("reading-sun", "sunlight"), ("reading-shadow", "shadow")
                })
            {
                AssertColour(PaletteTests.Named(colour), _flight.Q(className: sign).resolvedStyle.unityBackgroundImageTintColor, sign);
            }
            foreach (var (sign, colour) in new[] { ("sun-icon", "sunlight"), ("shadow-icon", "shadow") })
            {
                AssertColour(PaletteTests.Named(colour), _flight.Q(sign).resolvedStyle.unityBackgroundImageTintColor, sign);
            }
            foreach (var (word, colour) in new[]
                {
                    ("arrival-time", "text"), ("pe", "text"), ("current", "text"), ("target", "text"), ("sun-key", "sunlight"), ("shadow-key", "shadow")
                })
            {
                AssertColour(PaletteTests.Named(colour), _flight.Q(word).resolvedStyle.color, word);
            }

            // Closed, the orbit tells the time of arrival. Time has no colour.
            AssertColour(PaletteTests.Named("text"), _flight.Q("orbit-toggle").Q(className: "closed-face").Q(className: "fold-picture")
                .resolvedStyle.unityBackgroundImageTintColor, "the sign of the arrival");
        }

        // Every state there is, against the badge beside it: with any charge, enough fuel or too little, at rest and on its way.
        [Test]
        public void OnlyWhatStopsTheShipColoursItsState()
        {
            foreach (CollectionPhase phase in System.Enum.GetValues(typeof(CollectionPhase)))
            {
                foreach (var (percent, stranded) in new[] { (90, false), (90, true), (15, false), (6, true), (0, true) })
                {
                    foreach (var (flying, coasting) in new[] { (false, false), (true, true), (true, false) })
                    {
                        foreach (var thirsty in new[] { false, true })
                        {
                            var low = stranded && phase == CollectionPhase.Searching;
                            var empty = percent == 0 && (!flying || coasting);
                            var badge = FleetShip.State(phase, RunningLow.Energy(phase, flying, percent, low, false), thirsty, flying, empty);
                            var state = SalvageHud.Activity(true, empty, low, flying, false, phase);
                            // A battery or a tank that only runs low has its badge, and the line goes on telling what the ship does.
                            var expected = phase != CollectionPhase.Idle &&
                                (badge.Doing == BadgeSign.Empty || badge.Doing == BadgeSign.Energy && (empty || low)) ? SalvageHud.OutOfEnergy : null;
                            var where = $"{phase} at {percent}%, stranded {low}, flying {flying}, coasting {coasting}: {state} beside {badge}";
                            Assert.AreEqual(expected, SalvageHud.Trouble(state), where);
                            Assert.IsFalse(phase != CollectionPhase.Idle && (empty || low) && expected == null, where);
                        }
                    }
                }
            }
            Assert.IsNull(SalvageHud.Trouble(SalvageHud.Activity(false, false, false, false, false, CollectionPhase.Idle)), "No ship");
        }

        [UnityTest]
        public IEnumerator Flight_TheStateHasTheColourOfItsBadge()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            var ship = Ship(World);
            HoldBattery(ship);
            var state = _flight.Q<Label>("status");
            var badge = _flight.Q("ship-state");
            yield return Within(5, () => state.text is "In orbit" or "Docked");
            var parked = state.text;
            foreach (var (phase, charge, words, colour, trouble) in new[]
                {
                    (CollectionPhase.Idle, 0.9, parked, "sign", false), (CollectionPhase.Idle, 0, parked, "sign", false),
                    (CollectionPhase.Collecting, 0, "No energy", "energy", true),
                    (CollectionPhase.Collecting, 0.9, "Collecting", "sign", false)
                })
            {
                SetPhase(ship, phase);
                yield return SetCharge(ship, charge);
                yield return Within(5, () => state.text == words);
                yield return Seconds(0.4f);
                AssertColour(PaletteTests.Named(colour), state.resolvedStyle.color, words);
                Assert.IsTrue(Shown(badge), $"{words}: never by colour alone");
                if (trouble)
                {
                    AssertColour(PaletteTests.Named(colour), badge.Q(className: "badge-sign").resolvedStyle.unityBackgroundImageTintColor, $"{words}: its badge");
                }
            }
        }

        [Test]
        public void WorkWordsOnlyAppearForTheWorkTheyName()
        {
            Assert.AreEqual("hud.buyer", SalvageHud.Activity(true, false, false, true, false, CollectionPhase.FlyingToBuyer));
            Assert.AreEqual("hud.selling", SalvageHud.Activity(true, false, false, false, false, CollectionPhase.FlyingToBuyer,
                docked: true, detail: (true, false)));
            Assert.AreEqual("hud.wait", SalvageHud.Activity(true, false, false, false, false, CollectionPhase.WaitingForDebris));
            Assert.AreEqual("hud.preparing", SalvageHud.Activity(true, false, false, false, false, CollectionPhase.PausedPickup,
                detail: (false, true)));
            Assert.AreEqual("hud.matching", SalvageHud.Activity(true, false, false, true, false, CollectionPhase.WaitingForBurn));
            Assert.AreEqual("hud.docked", SalvageHud.Activity(true, false, false, false, false, CollectionPhase.Idle, docked: true));
            Assert.AreEqual("hud.needsRefit", SalvageHud.Activity(true, false, false, false, false, CollectionPhase.Idle,
                docked: true, needsRefit: true));
        }

        [UnityTest]
        public IEnumerator AShipThatCannotFlyShowsNeedsRefitInItsBerth()
        {
            yield return new EnterPlayMode();
            yield return LaunchMochi();
            _root = _flight;
            var ship = Ship(World);
            yield return Sell(ship, 20);
            var status = _flight.Q<Label>("status");
            yield return Within(5, () => status.text == "Docked");
            HoldBattery(ship);
            yield return SetCharge(ship, 0.9);
            World.AddComponent<Grounded>(ship);
            yield return Within(5, () => status.text == "Needs refit");
            Assert.IsTrue(_flight.Q("refit").enabledSelf);

            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var active = RenderTexture.active;
            Texture2D picture = null;
            try
            {
                yield return UseFlightScreen(("Pixel 9 Pro", 2142, 960, 371, 66, 100), resources);
                yield return null;
                RenderTexture.active = _screen;
                picture = new Texture2D(_screen.width, _screen.height, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, _screen.width, _screen.height), 0, 0);
                File.WriteAllBytes(Path.Combine("Library", "ship-state-needs-refit.png"), picture.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = active;
                Object.DestroyImmediate(picture);
                LeaveFlightScreen(settings, saved);
            }
        }

        private static void AssertKind(VisualElement row, string sign, string number)
        {
            AssertColour(PaletteTests.Named(sign), row.Q(className: "icon").resolvedStyle.unityBackgroundImageTintColor, $"{row.name}: the sign");
            AssertColour(PaletteTests.Named(number), row.Q(className: "value").resolvedStyle.color, $"{row.name}: the number");
        }
    }
}
