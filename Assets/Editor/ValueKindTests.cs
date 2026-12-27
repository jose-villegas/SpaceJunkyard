using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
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
                    ("drive.booster", "text", "text"), ("tank.standard", "fuel", "fuel"), ("solar.wings", "sunlight", "energy"),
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
            foreach (var (name, number, bar) in new[] { ("fuel", "fuel-percent", "fuel-bar"), ("energy", "energy-percent", "energy"), ("cargo", "cargo-count", "cargo") })
            {
                AssertColour(PaletteTests.Named(name), _flight.Q(number).resolvedStyle.color, $"{name}: the number");
                AssertColour(PaletteTests.Named(bar), PaletteTests.Face(_flight.Q($"{name}-fill")), $"{name}: the bar");
                AssertColour(PaletteTests.Named(name), _flight.Q($"{name}-label").resolvedStyle.color, $"{name}: its label");
            }
            foreach (var (sign, colour) in new[]
                {
                    ("tank", "fuel"), ("package", "cargo"), ("sun", "sunlight"), ("eclipse", "shadow"), ("sun-icon", "sunlight"), ("shadow-icon", "shadow")
                })
            {
                AssertColour(PaletteTests.Named(colour), _flight.Q(sign).resolvedStyle.unityBackgroundImageTintColor, sign);
            }
            foreach (var (word, colour) in new[]
                {
                    ("arrival-time", "text"), ("radii", "text"), ("current", "text"), ("target", "text"), ("sun-key", "sunlight"), ("shadow-key", "shadow")
                })
            {
                AssertColour(PaletteTests.Named(colour), _flight.Q(word).resolvedStyle.color, word);
            }

            // Closed, the orbit tells the time of arrival. Time has no colour.
            AssertColour(PaletteTests.Named("text"), _flight.Q("orbit-toggle").Q(className: "closed-face").Q(className: "fold-picture")
                .resolvedStyle.unityBackgroundImageTintColor, "the sign of the arrival");

            // In the sun and out of it, only the sign changes.
            foreach (var sunlit in new[] { true, false })
            {
                _flight.Q("energy").EnableInClassList("sunlit", sunlit);
                yield return null;
                AssertColour(PaletteTests.Named("energy"), _flight.Q("energy-percent").resolvedStyle.color, $"sunlit {sunlit}: the number");
                AssertColour(PaletteTests.Named("energy"), _flight.Q("energy-label").resolvedStyle.color, $"sunlit {sunlit}: the label");
                AssertColour(PaletteTests.Named("energy"), PaletteTests.Face(_flight.Q("energy-fill")), $"sunlit {sunlit}: the bar");
            }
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
                            var state = SalvageHud.Activity(true, badge.Level, empty, low, flying, phase);
                            // A battery or a tank that only runs low has its badge, and the line goes on telling what the ship does.
                            var expected = badge.Level == MessageLevel.Error ? SalvageHud.Stuck :
                                badge.Doing == BadgeSign.Empty || badge.Doing == BadgeSign.Energy && (empty || low) ? SalvageHud.OutOfEnergy : null;
                            var where = $"{phase} at {percent}%, stranded {low}, flying {flying}, coasting {coasting}: {state} beside {badge}";
                            Assert.AreEqual(expected, SalvageHud.Trouble(state), where);
                            Assert.IsFalse((empty || low) && expected == null, where);
                        }
                    }
                }
            }
            Assert.IsNull(SalvageHud.Trouble(SalvageHud.Activity(false, MessageLevel.Info, false, false, false, CollectionPhase.Idle)), "No ship");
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
            foreach (var (phase, charge, words, colour, trouble) in new[]
                {
                    (CollectionPhase.Idle, 0.9, "In orbit", "sign", false), (CollectionPhase.Idle, 0, "No energy", "energy", true),
                    (CollectionPhase.NoFuelRoute, 0.9, "No fuel route", "error-text", true), (CollectionPhase.Idle, 0.9, "In orbit", "sign", false),
                    (CollectionPhase.NoFuelRoute, 0, "No fuel route", "error-text", true), (CollectionPhase.NoBuyer, 0, "No buyer", "error-text", true),
                    (CollectionPhase.NoBuyer, 0.9, "No buyer", "error-text", true), (CollectionPhase.Collecting, 0.9, "Collecting", "sign", false)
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

        private static void AssertKind(VisualElement row, string sign, string number)
        {
            AssertColour(PaletteTests.Named(sign), row.Q(className: "icon").resolvedStyle.unityBackgroundImageTintColor, $"{row.name}: the sign");
            AssertColour(PaletteTests.Named(number), row.Q(className: "value").resolvedStyle.color, $"{row.name}: the number");
        }
    }
}
