using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.UI.Skin;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Launch and the messages tell the state of the design by colour and icon.
    public partial class ShipyardTests
    {
        [Test]
        public void TheWorstProblemDecidesWhatLaunchLooksLike()
        {
            // From the worst to the least, each alone and with every other.
            var problems = new (LaunchState State, Func<ShipInspection, ShipInspection> With)[]
            {
                (LaunchState.Wrong, Loosened),
                (LaunchState.Wrong, ship => { ship.WingsBlocked = true; return ship; }),
                (LaunchState.Over, ship => { ship.Over = 1; return ship; }),
                (LaunchState.Unfinished, ship => { ship.Missing = ShipNeeds.Drive; return ship; }),
                (LaunchState.Unfinished, ship => { ship.Stranded = true; return ship; }),
                (LaunchState.Unfinished, ship => { ship.Dry = true; return ship; }),
                (LaunchState.Checking, ship => { ship.Checking = true; return ship; })
            };
            Assert.AreEqual(LaunchState.Ready, new ShipInspection().State);
            Assert.IsTrue(new ShipInspection().Ready);
            for (var i = 0; i < problems.Length; i++)
            {
                for (var j = i; j < problems.Length; j++)
                {
                    var ship = problems[i].With(problems[j].With(new ShipInspection()));
                    Assert.AreEqual(problems[i].State, ship.State, $"{i} with {j}");
                    Assert.IsFalse(ship.Ready, $"{i} with {j}");
                }
            }

            // Engines that cannot push in balance are wrong on a complete ship, whatever else is the matter with it.
            foreach (var (_, with) in problems)
            {
                var ship = with(new ShipInspection());
                var complete = ship.Missing == ShipNeeds.None;
                var state = complete ? LaunchState.Wrong : ship.State;
                ship.Missing |= ShipNeeds.Balance;
                Assert.AreEqual(state, ship.State);
                Assert.AreEqual(complete, ship.Unbalanced);
            }
        }

        [UnityTest]
        public IEnumerator MessagesPutErrorsFirst()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            yield return Settle();
            Assert.AreEqual("info warning", Levels(), "A bare hull is not wrong, only unfinished");
            Assert.AreEqual("refused", Look());
            var hud = Hidden<ShipyardHud>("_hud");
            hud.Notify("yard.saved", MessageLevel.Info);
            Assert.AreEqual("Design saved", Toast());
            Assert.AreEqual("info warning", Levels(), "An answer pushes nothing away");
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            AssertShown("ready", "", "");

            Judge(new ShipInspection { Missing = ShipNeeds.Drive });
            AssertShown("refused", "warning", "Missing: Booster");
            Judge(new ShipInspection { Missing = ShipNeeds.Balance });
            AssertShown("refused", "error", "No balanced push");
            Judge(new ShipInspection { Missing = ShipNeeds.Balance, Over = 150 });
            AssertShown("refused", "error warning", "No balanced push\n$150 over budget");
            Judge(new ShipInspection { Missing = ShipNeeds.Balance, WingsBlocked = true, Over = 150 });
            AssertShown("refused", "error error warning", "The solar wings need room to unfold\nNo balanced push\n$150 over budget");
            Judge(new ShipInspection { Missing = ShipNeeds.Balance | ShipNeeds.Hold });
            AssertShown("refused", "warning", "Missing: Hold");
            Judge(new ShipInspection { Stranded = true });
            AssertShown("refused", "warning", "Not enough fuel for a first trip");
            Judge(new ShipInspection { Dry = true });
            AssertShown("refused", "warning", "Not enough fuel to reach a depot");
            Judge(new ShipInspection { Over = 150 });
            AssertShown("refused", "warning", "$150 over budget");
            Judge(new ShipInspection { WingsBlocked = true });
            AssertShown("refused", "error", "The solar wings need room to unfold");
            Judge(Loosened(new ShipInspection()));
            AssertShown("refused", "error", "Not attached: Fuel tank");

            var all = Loosened(new ShipInspection { WingsBlocked = true, Over = 150, Missing = ShipNeeds.Drive });
            Judge(all);
            AssertShown("refused", "error error warning warning", "Not attached: Fuel tank\nThe solar wings need room to unfold\n$150 over budget\nMissing: Booster");
            all.Loose = default;
            Judge(all);
            AssertShown("refused", "error warning warning", "The solar wings need room to unfold\n$150 over budget\nMissing: Booster");

            // What failed is red in words. The ship itself is fine, and so is Launch.
            Judge(new ShipInspection());
            foreach (var key in new[] { "yard.saveFailed", "yard.openFailed", "yard.refused" })
            {
                hud.Notify(key, MessageLevel.Error);
                AssertShown("ready", "", "");
                Assert.AreEqual(LocalizerHost.Current.Get(key), Toast());
            }
        }

        // With the messages put away, Launch alone has to say it.
        [UnityTest]
        public IEnumerator LaunchShowsThatAShipHasNoBalancedPushWhileItsPanelIsFolded()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAt(1);
            ship.Parts.RemoveAll(part => part.Id == "tank.standard");
            OpenDesign(ship);
            yield return Settle();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Shut("messages");
                AssertShown("refused", "warning", "Missing: Fuel tank");
                Tap("tank.standard");
                yield return Settle();
                yield return null;
                Assert.IsFalse(IsOpen("messages"), "Still put away");
                Assert.AreEqual("refused", Look());
                Assert.IsTrue(Shown(_root.Q("messages-state")), "Its badge");
                Press("launch");
                yield return Settle();
                Assert.AreEqual(0, Launches());
                Assert.IsTrue(IsOpen("messages"), "Shows the reason");
                AssertShown("refused", "error", "Push misses the centre of mass");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        // One number for the yard, the launch and the ship: worked out once a part is let go of, and the old one until then.
        [UnityTest]
        public IEnumerator TheBalanceSetsTheBurnTimeOfTheYardAndTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(2000);
            OpenDesign(ShipBlueprintTests.Mochi());
            Assert.AreEqual("-", _root.Q<Label>("burn").text, "Not known yet");
            yield return Settle();
            Assert.AreEqual(8, _yard.Draft.Specs.BurnSeconds);
            var usual = _root.Q<Label>("burn").text;

            try
            {
                HoldCheck(true);
                SelectPart("drive.booster");
                Press("remove");
                Assert.AreEqual(8, _yard.Draft.Specs.BurnSeconds, "The old one until the next is known");
                Assert.AreEqual(usual, _root.Q<Label>("burn").text, "Although the ship is lighter");
                yield return Within(5, () => Look() == "checking");
                Assert.AreEqual(usual, _root.Q<Label>("burn").text);
                Gate.Set();
                yield return Settle();
                AssertShown("refused", "error", "Push misses the centre of mass");
                Assert.AreEqual("-", _root.Q<Label>("burn").text);
                Press("launch");
                Assert.AreEqual(0, Launches());

                HoldCheck(true);
                SelectPart("hold.standard");
                Press("remove");
                Assert.IsTrue(_yard.Checking);
                AssertShown("refused", "warning", "Missing: Hold");
                Assert.AreEqual("-", _root.Q<Label>("burn").text);
            }
            finally
            {
                Gate.Set();
            }
            yield return Settle();
            AssertShown("refused", "warning", "Missing: Hold");
            Press("undo");
            Press("undo");
            yield return Settle();
            AssertShown("ready", "", "");
            Assert.AreEqual(usual, _root.Q<Label>("burn").text);

            // In the hand a part changes nothing yet.
            Look(FromHigher);
            yield return null;
            var booster = _yard.Draft.Blueprint.Parts.FindLastIndex(part => part.Id == "drive.booster");
            var home = Part(booster).Position;
            // A wing hangs in front of its middle.
            var grip = SpotOn(booster, 0);
            var goal = grip + At(home + new Vector3(-0.5f, 0, 0.2f)) - At(home);
            Touch(0, grip, TouchPhase.Began);
            Touch(0, goal, TouchPhase.Moved);
            Assert.Greater(Vector3.Distance(home, Part(booster).Position), 0.3f);
            yield return Wait(0.5f);
            Assert.AreEqual(8, _yard.Draft.Specs.BurnSeconds);
            Touch(0, goal, TouchPhase.Ended);
            yield return Settle();
            Assert.AreEqual(Balanced(_yard.Draft.Blueprint), _yard.Draft.Specs.BurnSeconds);

            // Both boosters push a little aside, so the ship burns longer. Launch waits for the number.
            var ship = ShipBlueprintTests.Mochi();
            var boosters = ship.Parts.FindAll(part => part.Id == "drive.booster");
            // Their front ends turn inwards, clear of the panels.
            foreach (var turned in boosters)
            {
                var side = Mathf.Sign(turned.Position.z);
                turned.Position.z = 1.7f * side;
                turned.Rotation = Quaternion.Euler(0, -15 * side, 0);
            }
            Assert.IsTrue(ShipLaunchTests.Inspect(ship).Ready);
            OpenDesign(ship);
            Press("launch");
            yield return EnterFlight();
            Assert.AreEqual(8 / Mathf.Cos(Mathf.PI / 12), World.GetComponentData<Collector>(Ship(World)).BurnSeconds, 0.02f);
            Assert.AreEqual(World.GetComponentData<Collector>(Ship(World)).BurnSeconds,
                World.GetComponentData<ShipDesign>(Ship(World)).BurnSeconds, "Saved with its design");
        }

        // A hard design keeps the search busy. The design after it does not wait for that, nor ever shows its number.
        [UnityTest]
        public IEnumerator AChangeStopsTheCheckOfTheDesignBefore()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            var hard = ShipBlueprintTests.Mochi();
            var random = new Unity.Mathematics.Random(5);
            while (hard.Parts.Count < ShipBlueprint.MaxParts)
            {
                hard.Parts.Add(ShipLaunchTests.Part("drive.booster", random.NextFloat3(-ShipBlueprint.Reach, ShipBlueprint.Reach),
                    random.NextQuaternionRotation()));
            }
            OpenDesign(hard);
            Assert.IsTrue(_yard.Checking);
            Press("undo");
            Press("launch");
            Assert.IsTrue(_yard.Checking);
            yield return Within(60, () =>
            {
                if (!_yard.Checking)
                {
                    return true;
                }
                Assert.AreEqual(8, _yard.Draft.Specs.BurnSeconds);
                Assert.AreEqual(0, Launches());
                return false;
            });
            yield return Within(10, () => Launches() == 1);
            Assert.AreEqual(8, _yard.Draft.Specs.BurnSeconds);
            yield return EnterOrbit();

            var check = new ShipCheck(hard, ShipBlueprintTests.Catalog());
            var inspection = new ShipInspection();
            check.Stop();
            Assert.Throws<InvalidOperationException>(() => check.Finish(hard, ref inspection));
            check.Dispose();
        }

        private static float Balanced(ShipBlueprint ship)
        {
            var job = new ShipBalanceJob(ship, ShipBlueprintTests.Catalog());
            try
            {
                job.Execute();
                return job.Result.BurnSeconds;
            }
            finally
            {
                job.Dispose(default);
            }
        }

        // The last verdict stays for a moment while the next is worked out. It never lets a ship go.
        [UnityTest]
        public IEnumerator AQuickCheckDoesNotFlicker()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            Assert.AreEqual("ready", Look());
            try
            {
                HoldCheck(true);
                SelectPart("hold.standard");
                Press("blend");
                AssertShown("ready", "", "");
                Assert.IsTrue(_yard.Checking);
                var edited = Time.realtimeSinceStartup;
                yield return null;
                // Further edits do not put it off, however quickly they follow each other.
                yield return Within(5, () =>
                {
                    Press("blend");
                    return Look() == "checking";
                });
                Assert.Greater(Time.realtimeSinceStartup - edited, 0.25f, "Kept for a moment");
                AssertShown("checking", "", "");
                Gate.Set();
                yield return Settle();
                AssertShown("ready", "", "");

                // Another design says nothing about the last one, so nothing is kept.
                HoldCheck(true);
                OpenDesign(ShipBlueprintTests.Mochi());
                AssertShown("checking", "", "");
                Gate.Set();
                yield return Settle();

                // The button still looks ready when it is pressed, but the ship waits for its own verdict.
                HoldCheck(true);
                SelectPart("hold.standard");
                Press("blend");
                Assert.AreEqual("ready", Look());
                Press("launch");
                AssertShown("checking", "", "");
                yield return null;
                Assert.AreEqual(0, Launches());
                // Changed again, so that nothing leaves.
                Press("blend");
                Gate.Set();
                yield return Settle();
                Assert.AreEqual(0, Launches());

                // A part from the tray is checked once it is dropped, however long it is held.
                HoldCheck(true);
                Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
                var spot = CarryUntil(() => !ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
                Assert.AreEqual(ShipBlueprintTests.Mochi().Parts.Count + 1, Count());
                yield return Wait(0.6f);
                Assert.AreEqual("ready", Look(), "While it is held");
                Touch(0, spot, TouchPhase.Ended);
                Assert.AreEqual("ready", Look(), "Just dropped");
                yield return Within(5, () => Look() == "checking");
                Gate.Set();
                yield return Settle();
                AssertShown("ready", "", "");

                // The same goes for a part held by its arrow.
                OpenDesign(ShipBlueprintTests.Mochi());
                yield return Settle();
                HoldCheck(true);
                SelectPart("drive.booster");
                Press("offset");
                yield return null;
                yield return null;
                Press("blend");
                var arrow = Arrow(0);
                Touch(0, arrow, TouchPhase.Began);
                Assert.IsTrue(Hidden<bool>("_holding"), "The arrow is taken");
                yield return Wait(0.6f);
                Assert.AreEqual("ready", Look(), "While its arrow is held");
                Touch(0, arrow, TouchPhase.Ended);
                yield return Within(5, () => Look() == "checking");
                Gate.Set();
                yield return Settle();
            }
            finally
            {
                Gate.Set();
            }
        }

        // Taking back an edit is still about the same ship. Undo after Open brings another one back.
        [UnityTest]
        public IEnumerator UndoKeepsTheVerdictOnlyForTheSameDesign()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            yield return Settle();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            try
            {
                HoldCheck(true);
                SelectPart("hold.standard");
                Press("blend");
                Press("undo");
                AssertShown("ready", "", "");
                Press("undo");
                Assert.AreEqual(1, Count(), "The bare hull is back");
                // What it lacks is known without the check.
                Assert.IsTrue(_yard.Checking);
                Assert.AreEqual("refused", Look());
                Gate.Set();
                yield return Settle();
                Assert.AreEqual("refused", Look());
            }
            finally
            {
                Gate.Set();
            }
        }

        // Saved while Launch waits for the check: the refusal still says why.
        [UnityTest]
        public IEnumerator ARefusalAfterSavingShowsItsReason()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            yield return Settle();
            try
            {
                HoldCheck(true);
                var loose = ShipBlueprintTests.LooseTank();
                OpenDesign(loose);
                Press("launch");
                Press("save");
                AssertShown("checking", "", "");
                Assert.AreEqual("Design saved", Toast());
                Gate.Set();
                yield return Settle();
                yield return null;
                Assert.AreEqual(0, Launches());
                AssertShown("refused", "error", "Not attached: Fuel tank");
            }
            finally
            {
                Gate.Set();
            }
        }

        // Launch keeps its size and its word whole, in every language and state.
        [UnityTest]
        public IEnumerator LaunchKeepsItsPlaceInEveryStateAndLanguage()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                foreach (var size in new[] { 100, 130 })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                    yield return Open("design");
                    foreach (var language in text.Set.All)
                    {
                        text.Use(language);
                        Rect? place = null;
                        // As much as the largest ship can be short of.
                        foreach (var ship in States(20000))
                        {
                            Judge(ship);
                            yield return null;
                            yield return null;
                            var where = $"{language.Code} at {size} %, {ship.State}";
                            place ??= _root.Q("launch").worldBound;
                            Assert.AreEqual(place.Value, _root.Q("launch").worldBound, where);
                            CheckLaunch(where);
                        }
                    }
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        // Words and icons read on what is behind them, and nothing is brighter than white.
        [UnityTest]
        public IEnumerator StateColoursAreReadable()
        {
            yield return new EnterPlayMode();
            yield return OpenRichYard(1000);
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            var launch = _root.Q("launch");
            var faces = new HashSet<Color>();
            foreach (var ship in States(150))
            {
                Judge(ship);
                yield return null;
                yield return null;
                var face = PaletteTests.Face(launch.Q(className: "cell-face"));
                faces.Add(face);
                AssertReadable(launch.Q(className: "cell-word").resolvedStyle.color, face, $"{ship.State}: the word");
                if (ship.Checking)
                {
                    Assert.IsTrue(_root.Q<WaitingDots>("launch-checking").Moving, "Dots while it is checked");
                    AssertReadable(_root.Q("launch-checking").Q(className: "dot").resolvedStyle.backgroundColor, face, "The dots");
                }
                if (ship.Ready || ship.Checking)
                {
                    Assert.IsFalse(Shown(_root.Q("messages")), $"{ship.State}: nothing to say");
                    continue;
                }
                var hollow = PaletteTests.Face(_root.Q("news"));
                var said = _root.Q("status").Q(className: "message");
                AssertReadable(said.Q(className: "words").resolvedStyle.color, hollow, $"{ship.State}: the message");
                AssertReadable(said.Q(className: "mark").resolvedStyle.unityBackgroundImageTintColor, hollow, $"{ship.State}: its icon");
                Assert.IsNotNull(said.Q(className: "mark").resolvedStyle.backgroundImage.texture, $"{ship.State}: no icon before the message");
            }
            Assert.AreEqual(3, faces.Count, "Green, dry and the usual blue");
        }

        // One design of each state, with the amount it is over budget.
        private static ShipInspection[] States(long over)
        {
            return new[]
            {
                new ShipInspection(), new ShipInspection { WingsBlocked = true }, new ShipInspection { Over = over },
                new ShipInspection { Missing = ShipNeeds.Drive }, new ShipInspection { Checking = true }
            };
        }

        // As if the fuel tank of Mochi floated beside it.
        private static ShipInspection Loosened(ShipInspection ship)
        {
            ship.Loose.Add(ShipBlueprintTests.Mochi().Parts.FindIndex(part => part.Id == "tank.standard"));
            return ship;
        }

        private void Judge(ShipInspection ship)
        {
            Hidden<ShipyardHud>("_hud").Judge(_yard.Draft, ship);
        }

        private void AssertShown(string look, string levels, string words)
        {
            Assert.AreEqual((look, levels, words), (Look(), Levels(), Status()));
        }

        private void CheckLaunch(string where)
        {
            var face = _root.Q("launch").Q(className: "cell-face");
            var word = face.Q<Label>();
            var needs = word.MeasureTextSize(word.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            Assert.LessOrEqual(needs.x, word.contentRect.width + 1, $"{where}: the word is whole");
            Assert.IsTrue(Inside(face.worldBound, word.worldBound), $"{where}: {word.worldBound} in {face.worldBound}");
        }

        private static void AssertReadable(Color ink, Color paper, string what)
        {
            Assert.LessOrEqual(Mathf.Max(ink.maxColorComponent, paper.maxColorComponent), 1, $"{what} is brighter than white");
            var (light, dark) = (Luminance(ink), Luminance(paper));
            var contrast = (Mathf.Max(light, dark) + 0.05f) / (Mathf.Min(light, dark) + 0.05f);
            Assert.GreaterOrEqual(contrast, 4.5f, what);
        }

        private static float Luminance(Color color)
        {
            var linear = color.linear;
            return 0.2126f * linear.r + 0.7152f * linear.g + 0.0722f * linear.b;
        }
    }
}
