using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        private static readonly string[] Essentials =
        {
            "drive.booster", "drive.booster", "tank.standard", "solar.wing", "solar.wing", "collector.scoop", "hold.standard"
        };

        private string _folder;
        private Shipyard _yard;
        private VisualElement _root;
        private Camera _camera;
        private ShipSpecs _specs;

        [UnityTearDown]
        public IEnumerator LeaveYard()
        {
            if (_yard != null)
            {
                _yard.FrameAtOnce = false;
            }
            _choicesTakeTime?.Invoke();
            _choicesTakeTime = null;
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            PressesTakeTime();
            DataParts.TakeOut();
            // Only now, as leaving Play Mode may save once more.
            while (_own.Count > 0)
            {
                RestoreSettings();
            }
            RemoveDraftFolder(ref _folder);
        }

        [UnityTest]
        public IEnumerator TappingPartsBuildsTwoDifferentAffordableShips()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            AssertSpecs("$0", "$1000", "0", "0");
            Assert.IsFalse(_root.Q("undo").enabledSelf);
            Assert.IsFalse(_root.Q("remove").enabledSelf);
            StringAssert.Contains("Missing: Booster, Fuel tank, Solar wing, Collector, Hold", Status());
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.vertexCount > 0);
            var bare = mesh.bounds.size;

            foreach (var id in Essentials)
            {
                Assert.IsFalse(_yard.Draft.Specs.Flightworthy, id);
                Tap(id);
            }
            AssertSpecs("$800", "$200", "24", "3");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            Assert.AreEqual("info", Levels());
            Assert.AreEqual(8, UnityEngine.Object.FindObjectsByType<SolarLeafAuthoring>().Length);
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.bounds.size.z > bare.z + 1);

            Tap("tank.standard");
            AssertSpecs("$950", "$50", "24", "6");
            Assert.IsTrue(_yard.Draft.Specs.Flightworthy);
            Press("undo");
            AssertSpecs("$800", "$200", "24", "3");

            // Trade the small hold for the large one.
            Press("undo");
            Tap("hold.large");
            AssertSpecs("$950", "$50", "40", "2");
            Assert.IsTrue(_yard.Draft.Specs.Flightworthy);

            yield return StartOver();
            AssertSpecs("$0", "$1000", "0", "0");
            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<SolarLeafAuthoring>().Length);
            Press("undo");
            AssertSpecs("$950", "$50", "40", "2");
            LoadMochi();
            AssertSpecs("$800", "$200", "24", "3");
            Assert.AreEqual("Mochi", _root.Q<TextField>("ship-name").value);
            Assert.AreEqual(JsonUtility.ToJson(ShipBlueprintTests.Mochi()), JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator HandsDragLiftTurnAndReturnParts()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var parts = _yard.Draft.Blueprint.Parts;
            var card = _root.Q("drive.booster").worldBound.center;
            var spot = new Vector3(0.4f, -0.13f, -1.8f);
            Touch(0, card, TouchPhase.Began);
            Touch(0, card + Vector2.right * 20, TouchPhase.Moved);
            Assert.AreEqual(1, parts.Count, "Still inside the tray");
            Touch(0, At(Vector3.zero), TouchPhase.Moved);
            Assert.AreEqual(2, parts.Count);
            Touch(0, At(spot), TouchPhase.Moved);
            Touch(0, At(spot), TouchPhase.Ended);
            Assert.AreEqual(2, parts.Count, "Dropping a part must not also tap its card");
            AssertUnder(At(spot), 1, "From the tray");
            spot = parts[1].Position;
            Assert.AreEqual("$125", _root.Q<Label>("cost").text);

            var goal = new Vector3(-0.6f, -0.13f, -1.5f);
            Drag(At(spot), At(goal));
            AssertUnder(At(goal), 1, "Along the hull");
            goal = parts[1].Position;
            var turned = parts[1].Rotation;
            Assert.Greater(Vector3.Distance(spot, goal), 0.5f);
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("tag").resolvedStyle.display);
            Press("offset");
            yield return null;
            yield return null;
            var start = Arrow(1);
            Drag(start, start + Vector2.down * 40);
            Assert.Greater(parts[1].Position.y, goal.y + 0.1f);
            Assert.AreEqual(goal.x, parts[1].Position.x, 0.02f);
            Press("turn");
            yield return DragRing(1, 20, 60);
            Assert.Greater(Quaternion.Angle(turned, parts[1].Rotation), 30);
            Press("undo");
            parts = _yard.Draft.Blueprint.Parts;
            Assert.AreEqual(turned, parts[1].Rotation, "A turn is one step");
            Press("undo");
            parts = _yard.Draft.Blueprint.Parts;
            AssertNear(goal, parts[1].Position);

            var before = Eye.rotation;
            var size = _camera.orthographicSize;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Drag(empty, empty + Vector2.right * 60);
            Assert.Greater(Quaternion.Angle(before, Eye.rotation), 10);
            AssertNear(goal, parts[1].Position);

            // A second finger ends the drag and zooms. The lifted finger must not move anything after that.
            Press("place");
            start = At(goal);
            Touch(0, start, TouchPhase.Began);
            Touch(1, start + Vector2.right * 100, TouchPhase.Began);
            Touch(1, start + Vector2.right * 160, TouchPhase.Moved);
            Touch(1, start + Vector2.right * 160, TouchPhase.Ended);
            Touch(0, start + Vector2.up * 50, TouchPhase.Moved);
            Touch(0, start + Vector2.up * 50, TouchPhase.Ended);
            yield return null;
            Assert.Less(_camera.orthographicSize, size * 0.8f);
            AssertNear(goal, parts[1].Position);

            // The system can take a touch away. The next one must start clean.
            Touch(0, At(goal), TouchPhase.Began);
            Touch(0, At(goal), TouchPhase.Canceled);
            Touch(0, At(goal) + Vector2.up * 50, TouchPhase.Moved);
            AssertNear(goal, parts[1].Position);

            parts = _yard.Draft.Blueprint.Parts;
            Drag(At(goal), card);
            parts = _yard.Draft.Blueprint.Parts;
            Assert.AreEqual(1, parts.Count, "Dropping a part on the tray returns it");
            Assert.AreEqual("$0", _root.Q<Label>("cost").text);
            Press("undo");
            Assert.AreEqual(2, _yard.Draft.Blueprint.Parts.Count);
        }

        [UnityTest]
        public IEnumerator DraftsSurviveProblemsWithMoneySpaceAndFiles()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            // Nothing saved yet: Open lists only Mochi.
            Press("open");
            Assert.IsNull(_root.Q("design-saved"));
            Press("designs-cancel");
            LoadMochi();
            Tap("hold.large");
            AssertSpecs("$1050", "-$50", "64", "2");
            Assert.AreEqual("$50 over budget", Status());
            Assert.IsTrue(_root.Q("left-row").ClassListContains("over"));
            var name = _root.Q<TextField>("ship-name");
            name.value = "  Heavy Mochi ";
            Assert.AreEqual("Heavy Mochi", name.value);
            name.value = "   ";
            Assert.AreEqual("Heavy Mochi", name.value);
            Press("blend");
            Assert.IsFalse(_root.Q("blend").ClassListContains("active"));
            Press("save");
            Assert.AreEqual("Design saved", Status());
            var saved = JsonUtility.ToJson(_yard.Draft.Blueprint);
            yield return StartOver();
            Press("open");
            Assert.AreEqual("Heavy Mochi", _root.Q<Label>("design-saved-name").text);
            Press("design-saved");
            Assert.AreEqual(saved, JsonUtility.ToJson(_yard.Draft.Blueprint));
            AssertSpecs("$1050", "-$50", "64", "2");
            Assert.AreEqual("Heavy Mochi", name.value);

            yield return StartOver();
            File.WriteAllText(_yard.DraftPath, "{\"Version\":2");
            Press("open");
            Assert.IsFalse(_root.Q("design-saved").enabledInHierarchy, "Nothing in it to open");
            Press("designs-cancel");
            Press("save");
            Assert.AreEqual("Design saved", Status());
            CollectionAssert.AreEqual(new[] { _yard.DraftPath }, Directory.GetFiles(_folder), "No copy of the broken one");
            File.Delete(_yard.DraftPath);
            Directory.CreateDirectory(_yard.DraftPath + ".tmp");
            LogAssert.Expect(LogType.Warning, new Regex("Could not save the draft"));
            Press("save");
            Assert.AreEqual("Could not save the design", Status());
            Press("undo");
            Assert.AreEqual(saved, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator EveryLanguageFitsThePanels()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var text = (Localizer)LocalizerHost.Current;
            var previous = text.Language;
            try
            {
                // All that does not fit anywhere, and only then the verdict.
                var misses = new List<string>();
                var languages = 0;
                foreach (var shape in new[] { new Vector2Int(1600, 900), new Vector2Int(1600, 720) })
                {
                    var screen = new RenderTexture(shape.x, shape.y, 24);
                    try
                    {
                        yield return UsePhone(screen);
                        foreach (var language in text.Set.All)
                        {
                            languages++;
                            text.Use(language);
                            // The bare hull lists every missing part; wings add a charge to the sunlight tile.
                            foreach (var winged in new[] { false, true })
                            {
                                if (winged)
                                {
                                    Tap("solar.wing");
                                }
                                SettleYardNumbers();
                                yield return null;
                                yield return null;
                                yield return Rolled();
                                var where = $"{language.Code} at {shape}{(winged ? " with wings" : "")}";
                                foreach (var panel in new[] { "tray", "design", "build", "history", "modes", "launch" })
                                {
                                    CheckFit(_root.Q(panel), where, misses);
                                }
                                CheckTiles(where, misses);
                                CheckCards(where, misses);
                                Check(misses, () => Assert.Less(_root.Q("tray").worldBound.xMax, _root.Q("design").worldBound.xMin, where));
                                Check(misses, () => Assert.LessOrEqual(_root.Q("modes").worldBound.xMax, _root.Q("tray").worldBound.xMax + 0.5f, where));
                                Check(misses, () => Assert.GreaterOrEqual(_root.Q("launch").worldBound.xMin, _root.Q("design").worldBound.xMin - 0.5f, where));
                            }
                            yield return CheckNames(language.Code, misses);
                            Press("undo");
                        }
                    }
                    finally
                    {
                        PutPhoneAway(screen);
                    }
                }
                Assert.AreEqual(2 * text.Set.All.Count, languages);
                AssertNone(misses);
                text.Use(text.Source);
                yield return null;
                Tap("drive.booster");
                Assert.IsTrue(_root.Q("blend").enabledSelf);
                text.Use(text.Set.Find("ja"));
                Assert.AreEqual("保存", _root.Q<Button>("save").text);
                StringAssert.Contains("燃料タンク", Status());
            }
            finally
            {
                text.Use(previous);
            }
        }

        [UnityTest]
        public IEnumerator EditsByASecondFingerFinishTheHeldDragFirst()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(Boosters(2));
            var other = Part(1).Position;
            var home = Part(2).Position;
            var aim = home + new Vector3(-0.5f, 0, 0.2f);

            // After an undo nothing is chosen, so not here either: a chosen part leaves out the way that could be a tap.
            Hold(-1);
            HoldAndMove(home, aim);
            var goal = Part(2).Position;
            var turned = Part(2).Rotation;
            Assert.Greater(Vector3.Distance(home, goal), 0.3f);
            TapButton("remove", 1);
            Assert.AreEqual(2, Count());
            FinishFirstFinger(goal);
            Assert.AreEqual(2, Count());
            AssertNear(other, Part(1).Position);
            Press("undo");
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            HoldAndMove(home, aim);
            Tap("tank.standard", 1);
            Assert.AreEqual(4, Count());
            var tank = Part(3).Position;
            FinishFirstFinger(goal);
            AssertNear(tank, Part(3).Position);
            AssertNear(goal, Part(2).Position);
            Press("undo");
            Assert.AreEqual(3, Count());
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            // Pulling a new part out hands the drag over to the second finger.
            HoldAndMove(home, aim);
            var spot = new Vector3(-1.2f, -0.3f, -1.1f);
            Touch(1, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(1, At(spot), TouchPhase.Moved);
            Assert.AreEqual(4, Count());
            FinishFirstFinger(goal);
            Touch(1, At(spot), TouchPhase.Moved);
            Touch(1, At(spot), TouchPhase.Ended);
            AssertUnder(At(spot), 3, "The new part");
            AssertNear(goal, Part(2).Position);
            Press("undo");
            Assert.AreEqual(3, Count());
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            foreach (var button in new[] { "blend", "offset", "turn", "place" })
            {
                HoldAndMove(home, aim);
                TapButton(button, 1);
                FinishFirstFinger(goal);
                AssertNear(goal, Part(2).Position);
                Assert.Less(Quaternion.Angle(turned, Part(2).Rotation), 0.1f, button);
                if (button == "blend")
                {
                    Assert.AreEqual(ClayJoin.Hard, Part(2).Join);
                    Assert.IsTrue(_root.Q("remove").enabledSelf, "Still selected");
                    Press("undo");
                    Assert.AreEqual(ClayJoin.Soft, Part(2).Join);
                    AssertNear(goal, Part(2).Position);
                }
                Press("undo");
                AssertNear(home, Part(2).Position);
                Press("place");
            }

            HoldAndMove(home, aim);
            _root.Q<TextField>("ship-name").value = "Comet";
            FinishFirstFinger(goal);
            Press("undo");
            Assert.AreEqual("My ship", _yard.Draft.Blueprint.Name);
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            // Text still being typed is committed before the drag that interrupts it.
            _root.Q("ship-name").Q<TextElement>(className: "unity-text-element--inner-input-field-component").text = "Nova";
            Drag(At(home), At(aim));
            Assert.AreEqual("Nova", _yard.Draft.Blueprint.Name);
            Press("undo");
            AssertNear(home, Part(2).Position);
            Assert.AreEqual("Nova", _yard.Draft.Blueprint.Name);

            var size = _camera.orthographicSize;
            Touch(0, At(home), TouchPhase.Began);
            Touch(1, At(home) + Vector2.right * 100, TouchPhase.Began);
            Touch(1, At(home) + Vector2.right * 150, TouchPhase.Moved);
            Touch(1, At(home) + Vector2.right * 150, TouchPhase.Ended);
            Touch(0, At(home), TouchPhase.Ended);
            yield return null;
            Assert.Less(_camera.orthographicSize, size * 0.8f);
            AssertNear(home, Part(2).Position);
        }

        [UnityTest]
        public IEnumerator ReopenedPartListedBeforeTheHullCanBeEdited()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var home = new Vector3(0.55f, -0.13f, -1.84f);
            var goal = home + new Vector3(-0.5f, 0, 0.2f);
            var design = ShipBlueprintTests.Mochi();
            design.Parts.RemoveAll(part => part.Id != "hull.command" && part.Position != home);
            design.Parts.Reverse();
            Assert.AreEqual("drive.booster", design.Parts[0].Id);
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, design, ShipBlueprintTests.Catalog(), out var error), error);
            OpenSaved();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));

            Drag(At(home), At(goal));
            AssertUnder(At(goal), 0, "The part before the hull");
            goal = Part(0).Position;
            Assert.Greater(Vector3.Distance(home, goal), 0.3f);
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("tag").resolvedStyle.display);
            Press("remove");
            Assert.AreEqual(1, Count());
            Assert.AreEqual("hull.command", Part(0).Id);
            Assert.IsFalse(_root.Q("remove").enabledSelf);
            Press("undo");
            AssertNear(goal, Part(0).Position);
            Press("undo");
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            Drag(At(home), _root.Q("drive.booster").worldBound.center);
            Assert.AreEqual(1, Count(), "Dropping it on the tray returns it");
            Press("undo");
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator OnlyShapeChangesRebuildTheClay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(Boosters(2));
            Hold(2);
            var home = Part(2).Position;
            yield return SpaceJunkyardTests.AwaitChange(() => !Waiting());

            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            // With a part chosen the finger would move that.
            Tap(empty);
            Drag(empty, empty + Vector2.right * 20);
            Assert.IsFalse(Waiting(), "Camera");
            Touch(0, At(home), TouchPhase.Began);
            Touch(0, At(home), TouchPhase.Ended);
            Assert.IsTrue(_root.Q("remove").enabledSelf);
            Assert.IsFalse(Waiting(), "Selection");
            _root.Q<TextField>("ship-name").value = "Comet";
            Assert.AreEqual("Comet", _yard.Draft.Blueprint.Name);
            Press("undo");
            Assert.AreEqual("My ship", _yard.Draft.Blueprint.Name);
            Assert.IsFalse(Waiting(), "Name");

            Drag(At(home), At(home + Vector3.left * 0.3f));
            Assert.IsTrue(Waiting(), "Move");
            yield return SpaceJunkyardTests.AwaitChange(() => !Waiting());
            Press("blend");
            Assert.IsTrue(Waiting(), "Blend");
            yield return SpaceJunkyardTests.AwaitChange(() => !Waiting());
            Press("undo");
            Assert.IsTrue(Waiting(), "Undo");
        }

        [UnityTest]
        public IEnumerator DesignsWithinTheBudgetCanBeTappedTogetherAndLaunched()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return AssertTapped("$675", "24", 1, 1, "hold.standard");
            yield return AssertTapped("$800", "24", 2, 1, "hold.standard");
            yield return AssertTapped("$900", "48", 2, 1, "hold.standard", "hold.standard");
            yield return AssertTapped("$950", "40", 2, 1, "hold.large");
            yield return AssertTapped("$950", "24", 2, 2, "hold.standard");
            yield return AssertTapped("$925", "48", 1, 2, "hold.standard", "hold.standard");
            yield return AssertTapped("$975", "40", 1, 2, "hold.large");
            yield return AssertTapped("$925", "64", 1, 1, "hold.standard", "hold.large");
        }

        [UnityTest]
        public IEnumerator OneTappedBoosterLaunchesFromTheTailAndIsRefusedAtTheSide()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return AssertTapped("$675", "24", 1, 1, "hold.standard");
            var design = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var turning = JsonUtility.FromJson<ShipBlueprint>(design);
            (turning.Parts[1].Position, turning.Parts[1].Rotation) = (Boosters(1).Parts[1].Position, Boosters(1).Parts[1].Rotation);
            OpenDesign(turning);
            yield return AssertRejected("Push misses the centre of mass");
            Assert.AreEqual(0, Launches());
            OpenDesign(JsonUtility.FromJson<ShipBlueprint>(design));
            yield return Settle();
            AssertShown("ready", "info", "All systems fitted");
            Press("launch");
            yield return SpaceJunkyardTests.AwaitChange(() => Launches() == 1);
            yield return EnterOrbit();
        }

        [UnityTest]
        public IEnumerator RejectedLaunchExplainsWhyAndKeepsTheDesignAndFunds()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return AssertRejected("Drag parts onto the hull, or open Mochi\nMissing: Booster, Fuel tank, Solar wing, Collector, Hold");
            LoadMochi();
            Tap("hold.large");
            yield return AssertRejected("$50 over budget");
            AssertSpecs("$1050", "-$50", "64", "2");

            var loose = ShipBlueprintTests.LooseTank();
            OpenDesign(loose);
            yield return AssertRejected("Not attached: Fuel tank");
            var blocked = ShipBlueprintTests.Mochi();
            blocked.Parts[1].Position = new Vector3(-0.14f, 0.5f, 2.75f);
            OpenDesign(blocked);
            yield return Settle();
            StringAssert.Contains("The solar wings need room to unfold", Status());
            Press("save");
            Assert.AreEqual("Design saved\nNot attached: Booster", Status(), "Saved, but it still cannot fly");
            Press("launch");
            StringAssert.Contains("The solar wings need room to unfold", Status());

            yield return null;
            yield return null;
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
            Assert.IsTrue(_root.enabledInHierarchy);
            Press("undo");
            Assert.AreEqual(JsonUtility.ToJson(loose), JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator HiddenGapsAndSwingingPanelsNeverCostMoney()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipLaunchTests.CollectorBesideTheDeck());
            yield return AssertRejected("Not attached: Collector");
            OpenDesign(ShipLaunchTests.WingsAlongTheShip(true));
            yield return AssertRejected("The solar wings need room to unfold");
            OpenDesign(ShipLaunchTests.WingsAlongTheShip(false));
            AssertSpecs("$800", "$200", "24", "3");
            yield return AssertRejected("The solar wings need room to unfold");
            yield return null;
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
        }

        [UnityTest]
        public IEnumerator EditsDuringACheckDiscardItAndTheLaunchThatWaits()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return Settle();
            var ready = ShipLaunchTests.SideBySide(3, 1.58f, 0, true);
            OpenDesign(ready);
            Assert.IsTrue(_yard.Checking, "The check must not hold up the edit");
            Assert.AreEqual("Checking", Status());
            Assert.AreEqual("info", Levels());
            Assert.AreEqual("checking", Look());
            var text = (Localizer)LocalizerHost.Current;
            foreach (var language in text.Set.All)
            {
                text.Use(language);
                Assert.AreEqual(text.Get("yard.checking"), Status(), language.Code);
                Assert.IsTrue(Regex.IsMatch(Status(), @"^[\p{L}\p{M} ]+$"), $"{language.Code}: no punctuation");
            }
            text.Use(text.Source);
            Press("launch");
            Assert.AreEqual(0, Launches());

            // The design that was launched is fine. The one now on the bench is not.
            OpenDesign(ShipLaunchTests.WingsAlongTheShip(false));
            yield return Settle();
            yield return null;
            Assert.AreEqual(0, Launches());
            yield return AssertRejected("The solar wings need room to unfold");

            // A check that ends keeps the notice on screen.
            OpenDesign(ready);
            Press("save");
            yield return Settle();
            Assert.AreEqual("Design saved", Status());
            Assert.IsTrue(_root.Q("launch").ClassListContains("ready"));

            // Pressing again while the check runs still pays once.
            _root.Q<TextField>("ship-name").value = "Comet";
            Press("launch");
            Press("launch");
            yield return Settle();
            Assert.AreEqual(1, Launches());
            yield return EnterOrbit();
            Assert.AreEqual(25, Cash(Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager));
        }

        [UnityTest]
        public IEnumerator PinchDuringADragChecksTheMovedPartBeforeLaunch()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            var hold = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
            var home = Part(hold).Position;
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Assert.IsTrue(_yard.Checking);
            Press("launch");
            Touch(0, At(home), TouchPhase.Began);
            var goal = CarryOff();
            var place = Part(hold).Position;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Touch(1, empty, TouchPhase.Began);

            // Both fingers stay down. It stays in the air, where they let go of it.
            Assert.AreEqual(place, Part(hold).Position);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            yield return Settle();
            yield return null;
            Assert.AreEqual(0, Launches(), "The launch was called off as the part was moved");
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
            StringAssert.StartsWith("Not attached: Hold", Status());

            Touch(1, empty, TouchPhase.Ended);
            Touch(0, goal, TouchPhase.Ended);
            Press("launch");
            yield return Settle();
            Assert.AreEqual(0, Launches(), "Not with a part in the air");
            Press("undo");
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            AssertSpecs("$800", "$200", "24", "3");
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Press("launch");
            yield return Settle();
            Assert.AreEqual(1, Launches());
            // Leaving Play Mode while the flight loads finds no world.
            yield return EnterOrbit();
        }

        [UnityTest]
        public IEnumerator CameraMovesKeepTheCheckAndTheWaitingLaunch()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            yield return Settle();
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Drag(empty, empty + Vector2.right * 20);
            Assert.IsFalse(_yard.Checking, "Camera");
            // The hull hides the middle of the booster on the far side.
            Touch(0, At(Part(2).Position), TouchPhase.Began);
            Touch(1, empty, TouchPhase.Began);
            Touch(1, empty + Vector2.right * 20, TouchPhase.Moved);
            Touch(1, empty + Vector2.right * 20, TouchPhase.Ended);
            Touch(0, At(Part(2).Position), TouchPhase.Ended);
            Assert.IsTrue(_root.Q("remove").enabledSelf);
            Assert.IsFalse(_yard.Checking, "Pinch that starts on a part");

            OpenDesign(ShipLaunchTests.SideBySide(3, 1.58f, 0, true));
            Press("launch");
            Drag(empty, empty + Vector2.right * 20);
            Assert.AreEqual(0, Launches());
            yield return Settle();
            Assert.AreEqual(1, Launches());
            yield return EnterOrbit();
        }

        [UnityTest]
        public IEnumerator LaunchedDesignFliesSellsAndLeavesNothingForTheNextGame()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var design = ShipLaunchTests.Traveller();
            OpenDesign(design);
            AssertSpecs("$925", "$75", "48", "5");
            // Launch right away. The clay of the last edit must still reach orbit.
            Press("launch");
            Assert.AreEqual(0, Launches(), "Nothing is paid before the check is done");
            yield return Settle();
            _specs = _yard.Draft.Specs;
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            var vertices = 0;
            ClayMeshTests.WithLight(ShipClay.Build(design), light => vertices = light.vertexCount);
            Assert.Greater(mesh.vertexCount, 0);
            Assert.AreEqual(1, Launches(), "Paid for");
            Assert.IsFalse(_root.Q("launch").enabledInHierarchy);
            SpaceJunkyardTests.Submit(_root.Q<Button>("launch"));
            Assert.AreEqual(1, Launches());

            yield return EnterOrbit();
            var manager = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            var ship = Ship(manager);
            Assert.AreEqual("Traveller", manager.GetComponentData<ShipName>(ship).Value.ToString());
            ShipBlueprintTests.AssertFliesLike(_specs, manager, ship);
            Assert.AreEqual(75, Cash(manager));
            Assert.IsTrue(mesh != null, "Leaving the yard must not unload the clay");
            // The lighter clay of the last edit reaches the ship on its way.
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.vertexCount == vertices);
            CheckAssembly(manager, ship, design, mesh);
            yield return SpaceJunkyardTests.AwaitChange(() => Anchors(manager).Count == FirstTrip.Stations.Length);
            CheckFirstTrip(manager, ship);

            // Give the ship a whole trip: collect, then sell.
            Clock(manager).ValueRW.RequestedSpeed = 120;
            manager.SetComponentData(ship, new CollectRequest { Pending = true });
            yield return TestClock.Trip(30, () => manager.GetComponentData<OrbitTransfer>(ship).Burning);
            yield return Within(5, () => manager.GetComponentData<EngineExhaust>(ship).Visible);
            yield return TestClock.Trip(60, () => manager.GetComponentData<ShipCargo>(ship).Count > 0 &&
                manager.GetComponentData<Collector>(ship).Phase == CollectionPhase.Idle);
            var count = manager.GetComponentData<ShipCargo>(ship).Count;
            manager.SetComponentData(ship, new CollectRequest { Pending = true, Action = OrderAction.Sell });
            yield return TestClock.Trip(60, () => Cash(manager) > 75);
            Assert.AreEqual(75 + count * 10, Cash(manager));
            Assert.Greater(manager.GetComponentData<ShipFuel>(ship).Remaining, 0);

            // A second game starts from its own design, money and speed.
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return EnterYard();
            yield return SpaceJunkyardTests.AwaitChange(() => mesh == null);
            AssertSpecs("$0", "$1000", "0", "0");
            LoadMochi();
            Press("launch");
            yield return EnterOrbit();
            ship = Ship(manager);
            Assert.AreEqual("Mochi", manager.GetComponentData<ShipName>(ship).Value.ToString());
            Assert.AreEqual(200, Cash(manager));
            Assert.AreEqual(1, Clock(manager).ValueRO.RequestedSpeed);
            Assert.AreEqual(2, manager.GetBuffer<EngineNozzle>(ship).Length);

            // Opening the scene directly still gives the authored Mochi.
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            using var owned = manager.CreateEntityQuery(typeof(OwnedClay));
            yield return Within(30, () => owned.IsEmpty);
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return Within(120, () => Ship(manager) != Entity.Null);
            Assert.IsTrue(owned.IsEmpty);
            ship = Ship(manager);
            Assert.Greater(manager.GetBuffer<ReplacedClay>(ship).Length, 0);
            foreach (var part in manager.GetBuffer<ReplacedClay>(ship).ToNativeArray(Allocator.Temp))
            {
                Assert.IsTrue(manager.Exists(part.Value));
            }
        }

        private void SettleYardNumbers()
        {
            var hud = Hidden<ShipyardHud>("_hud");
            var budget = Hidden<YardBudget>("_budget");
            var cost = _yard.Draft.Specs.Price;
            Assert.AreEqual(ShipyardHud.Dollars(budget.Cost(cost)), _root.Q<Label>("cost").text);
            Assert.AreEqual(ShipyardHud.Dollars(budget.Left(cost)), _root.Q<Label>("left").text);
            foreach (var figure in new[] { "cost", "left", "cargo", "flights" })
            {
                Field<NumberDrum>(hud, "_" + figure).Show(_root.Q<Label>(figure).text, direction: 0);
            }
        }

        // A rolling number keeps its old digits in an extra label until the turn ends. The words of a message are no number.
        private IEnumerator Rolled(VisualElement panel = null)
        {
            panel ??= _root.Q("design");
            yield return Within(5, () => panel.Query<Label>().Where(item =>
                string.IsNullOrEmpty(item.name) && !item.ClassListContains("fold-value") && !item.ClassListContains("words") &&
                item.resolvedStyle.position == Position.Absolute &&
                item.resolvedStyle.display != DisplayStyle.None).ToList().Count == 0);
        }

        // Every number, old value and caption of the design panel stays inside its own tile.
        private void CheckTiles(string where, List<string> misses = null)
        {
            foreach (var tile in _root.Q("design").Query(className: "spec").ToList())
            {
                // A rolling number's old digits sit in an extra label for a moment.
                foreach (var label in tile.Query<Label>().ToList().Where(item => item.resolvedStyle.display != DisplayStyle.None &&
                    item.resolvedStyle.position != Position.Absolute))
                {
                    Check(misses, () => Assert.LessOrEqual(label.worldBound.xMax, tile.worldBound.xMax + 0.5f, $"{where}: {tile.name} '{label.text}'"));
                    Check(misses, () => Assert.GreaterOrEqual(label.worldBound.xMin, tile.worldBound.xMin - 0.5f, $"{where}: {tile.name} '{label.text}'"));
                    Check(misses, () => Assert.LessOrEqual(label.worldBound.yMax, tile.worldBound.yMax + 0.5f, $"{where}: {tile.name} '{label.text}'"));
                }
            }
        }

        // Every part fits in the tray, and its name fits on the screen beside the tray.
        private IEnumerator CheckNames(string where, List<string> misses)
        {
            var tray = _root.Q("tray").worldBound;
            var screen = _root.panel.visualTree.worldBound;
            var tip = _root.Q<Label>("card-name");
            // The sign and the name together.
            var label = tip.parent;
            foreach (var item in Cards())
            {
                Check(misses, () => Assert.IsTrue(tray.Contains(item.worldBound.min) && tray.Contains(item.worldBound.max),
                    $"{where}: {item.name} is cut off"));
                Point(EventType.MouseMove, item.Q("thumb").worldBound.center);
                yield return null;
                // It cannot be seen until it has a place, and is laid out there a frame later.
                var patience = new Patience(1);
                while (label.style.opacity.value <= 0 && !patience.IsOver())
                {
                    yield return null;
                }
                yield return null;
                Check(misses, () => Assert.AreEqual(item.tooltip, tip.text, $"{where}: {item.name}"));
                Check(misses, () => Assert.Greater(label.resolvedStyle.opacity, 0, $"{where}: {tip.text} has no place"));
                Check(misses, () => Assert.LessOrEqual(label.worldBound.xMax, screen.xMax, $"{where}: {tip.text}"));
                Check(misses, () => Assert.GreaterOrEqual(label.worldBound.xMin, tray.xMax - 0.5f, $"{where}: {tip.text} covers the tray"));
            }
            Point(EventType.MouseMove, screen.center);
        }

        // Fails at once, or notes what is wrong and goes on. Written down right away, should the test end before its verdict.
        private static void Check(List<string> misses, Action check)
        {
            if (misses == null)
            {
                check();
                return;
            }
            try
            {
                check();
            }
            catch (AssertionException miss)
            {
                misses.Add(string.Join(" ", miss.Message.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)));
                TestContext.WriteLine(misses[^1]);
            }
        }

        private static void AssertNone(List<string> misses)
        {
            Assert.AreEqual(0, misses.Count, string.Join("\n", misses));
        }

        // The text fits with the air around it. Where a box is lower than its one line on purpose, the letters themselves fit
        // the whole box, with its padding.
        private static void CheckHeight(TextElement label, float line, float spare, float size, string where)
        {
            var room = label.contentRect.height;
            if (line <= room + spare)
            {
                return;
            }
            Assert.IsTrue(OneLine(label), $"{where}: {line} high in a box of {room}");
            var (top, bottom) = Letters(label, line, size);
            var start = label.contentRect.yMin - label.resolvedStyle.borderTopWidth;
            var box = label.layout.height - label.resolvedStyle.borderTopWidth - label.resolvedStyle.borderBottomWidth;
            Assert.IsTrue(start + top >= 0 && start + bottom <= box, $"{where}: its letters go from {start + top} to {start + bottom} in a box of {box}");
        }

        private static bool OneLine(TextElement label)
        {
            return label.resolvedStyle.whiteSpace is WhiteSpace.NoWrap or WhiteSpace.Pre && !label.text.Contains('\n');
        }

        // From where to where the letters of a single line reach, below the top of the room for them.
        private static (float Top, float Bottom) Letters(TextElement label, float line, float size)
        {
            const int Points = 100;
            var style = label.resolvedStyle;
            var font = style.unityFontDefinition.font;
            Assert.IsNotNull(font, $"{label.name}: no font");
            Assert.AreEqual(FontEngineError.Success, FontEngine.LoadFontFace(font, Points), font.name);
            var ascent = FontEngine.GetFaceInfo().ascentLine;
            var (high, low) = (float.MinValue, float.MaxValue);
            foreach (var letter in label.text.Where(letter => !char.IsWhiteSpace(letter)))
            {
                Assert.IsTrue(FontEngine.TryGetGlyphWithUnicodeValue(letter, GlyphLoadFlags.LOAD_NO_BITMAP | GlyphLoadFlags.LOAD_NO_HINTING, out var glyph),
                    $"{label.name}: '{letter}' is not in {font.name}");
                high = Mathf.Max(high, glyph.metrics.horizontalBearingY);
                low = Mathf.Min(low, glyph.metrics.horizontalBearingY - glyph.metrics.height);
            }
            var air = label.contentRect.height - line;
            var top = style.unityTextAlign switch
            {
                TextAnchor.UpperLeft or TextAnchor.UpperCenter or TextAnchor.UpperRight => 0,
                TextAnchor.MiddleLeft or TextAnchor.MiddleCenter or TextAnchor.MiddleRight => air / 2,
                _ => air
            };
            return (top + (ascent - high) * size / Points, top + (ascent - low) * size / Points);
        }

        private static void CheckFit(VisualElement panel, string language, List<string> misses = null)
        {
            var screen = panel.panel.visualTree.worldBound;
            Check(misses, () => Assert.LessOrEqual(panel.worldBound.xMax, screen.xMax, language));
            Check(misses, () => Assert.LessOrEqual(panel.worldBound.yMax, screen.yMax, language));
            // Words that run on one line are longer than what shows them.
            foreach (var label in panel.Query<TextElement>().Where(item => !string.IsNullOrEmpty(item.text) && Displayed(item) &&
                         !item.parent.ClassListContains("window")).ToList())
            {
                var where = $"{language}: {label.name} '{label.text}'";
                Check(misses, () => Assert.IsFalse(label.text.StartsWith("yard.") || label.text.StartsWith("module."), where));
                Check(misses, () => Assert.LessOrEqual(label.worldBound.xMax, panel.worldBound.xMax + 1, where));
                Check(misses, () => Assert.LessOrEqual(label.worldBound.yMax, panel.worldBound.yMax + 1, where));
                var room = label.contentRect;
                var wraps = label.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                var size = label.MeasureTextSize(label.text, room.width,
                    wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0,
                    VisualElement.MeasureMode.Undefined);
                // Single-line buttons may shrink from 15 to 11 points, and so may what a ship is doing. A word below its sign keeps its size.
                var shrink = label is Button && !label.ClassListContains("sign-above") ? 11f / 15
                    : label.name == "status" && panel.name == "selection-panel" ? 11 / label.resolvedStyle.fontSize : 1;
                Check(misses, () => Assert.LessOrEqual(size.x * shrink, room.width + 1, where));
                Check(misses, () => CheckHeight(label, size.y * shrink, 2, label.resolvedStyle.fontSize * shrink, where));
            }
        }

        // Neither the element nor a row that holds it is hidden.
        private static bool Displayed(VisualElement element)
        {
            for (var item = element; item != null; item = item.parent)
            {
                if (item.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }
            return true;
        }

        private IEnumerator AssertTapped(string cost, string cargo, int boosters, int tanks, params string[] holds)
        {
            yield return StartOver();
            TapAll("drive.booster", boosters);
            for (var i = 0; i < tanks; i++)
            {
                Tap("tank.standard");
            }
            Tap("solar.wing");
            Tap("solar.wing");
            Tap("collector.scoop");
            foreach (var hold in holds)
            {
                Tap(hold);
            }
            yield return Settle();
            var design = $"{boosters} boosters, {tanks} tanks, {string.Join(" + ", holds)}";
            // A single booster pushes from the tail, and a large hold goes in line with it.
            Assert.AreEqual("All systems fitted", Status(), design);
            Assert.AreEqual("ready", Look(), design);
            Assert.AreEqual(cost, _root.Q<Label>("cost").text, design);
            Assert.AreEqual(cargo, _root.Q<Label>("cargo").text, design);
        }

        // Copies around the ship with one tap, as with that count above the list.
        private void TapAll(string id, int count)
        {
            Hands("Count", count);
            Tap(id);
            Hands("Count", 1);
        }

        // The hull with this many of Mochi's boosters, each a part of its own. The first one is behind the hull.
        private static ShipBlueprint Boosters(int count)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = "My ship";
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull && (part.Id != "drive.booster" || count-- <= 0));
            return ship;
        }

        // As far along the ship as the finger, and around it on the step next to the finger.
        private static void AssertStepped(Vector3 aim, Vector3 actual, string what)
        {
            Assert.AreEqual(aim.x, actual.x, 0.05f, what);
            Assert.Less(Vector3.Distance(aim, actual), 0.15f, what);
        }

        private IEnumerator AssertRejected(string reason)
        {
            yield return Settle();
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            var left = _root.Q<Label>("left").text;
            Assert.IsFalse(_root.Q("launch").ClassListContains("ready"));
            Press("launch");
            Assert.AreEqual(reason, Status());
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
            Assert.AreEqual(left, _root.Q<Label>("left").text);
            Assert.AreEqual(0, Launches());
        }

        private IEnumerator Settle()
        {
            // The check, and the lighter clay, which follows a ship that left.
            yield return SpaceJunkyardTests.AwaitChange(() => _yard.Settled);
        }

        private void OpenDesign(ShipBlueprint design)
        {
            Assert.IsTrue(ShipBlueprintFile.TrySave(_yard.DraftPath, design, ShipBlueprintTests.Catalog(), out var error), error);
            OpenSaved();
            _specs = _yard.Draft.Specs;
        }

        private static int Launches()
        {
            var manager = Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
            using var query = manager.CreateEntityQuery(typeof(ShipLaunch), typeof(YardClay));
            return query.CalculateEntityCount();
        }

        private static IEnumerator EnterOrbit()
        {
            yield return Within(60, () => SceneManager.GetActiveScene().name == SceneNames.SampleScene);
            yield return Within(120, () => Launches() == 0);
            // Let transforms and exhaust see the new parts.
            yield return null;
            yield return null;
        }

        private static IEnumerator Within(float seconds, Func<bool> done, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            return Patience.Until(seconds, done, file, line);
        }

        private static Entity Ship(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(ShipSelection));
            return query.IsEmpty ? Entity.Null : query.GetSingleton<ShipSelection>().Resolve(manager);
        }

        private static long Cash(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(GameResources));
            return query.GetSingleton<GameResources>().Cash;
        }

        private static RefRW<GameDynamics> Clock(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(GameDynamics));
            return query.GetSingletonRW<GameDynamics>();
        }

        // Everything the yard showed is in the same place on the ship in orbit.
        private static void CheckAssembly(EntityManager manager, Entity ship, ShipBlueprint design, Mesh mesh)
        {
            var frame = manager.GetComponentData<LocalToWorld>(manager.GetComponentData<ClayShip>(ship).Frame).Value;
            using var shells = manager.CreateEntityQuery(typeof(OwnedClay), typeof(LocalToWorld));
            var shell = shells.GetSingletonEntity();
            Assert.AreEqual(mesh, manager.GetComponentData<OwnedClay>(shell).Mesh.Value);
            AssertSame(frame, manager.GetComponentData<LocalToWorld>(shell).Value);
            foreach (var part in manager.GetBuffer<ReplacedClay>(ship, true))
            {
                Assert.IsTrue(manager.Exists(part.Value), "Only parts of this design are left to replace");
            }

            var boosters = design.Parts.FindAll(part => part.Id == "drive.booster");
            var plumes = manager.GetBuffer<EngineNozzle>(ship, true);
            Assert.AreEqual(boosters.Count, plumes.Length);
            for (var i = 0; i < plumes.Length; i++)
            {
                var direction = boosters[i].Rotation * Vector3.right;
                AssertNear(boosters[i].Position + direction * 1.05f, plumes[i].Root);
                AssertNear(direction, plumes[i].Direction);
            }

            var wings = design.Parts.FindAll(part => part.Id == ShipClay.Wing);
            var leavesOf = new int[wings.Count];
            using var query = manager.CreateEntityQuery(typeof(SolarLeaf), typeof(LocalToWorld));
            using var leaves = query.ToEntityArray(Allocator.Temp);
            Assert.AreEqual(4 * wings.Count, leaves.Length, "The authored wings are gone");
            foreach (var entity in leaves)
            {
                Assert.AreEqual(ship, manager.GetComponentData<SolarLeaf>(entity).Ship);
                var hinge = manager.GetComponentData<LocalToWorld>(manager.GetComponentData<Parent>(entity).Value).Position;
                var side = math.transform(math.inverse(frame), hinge);
                for (var i = 0; i < wings.Count; i++)
                {
                    leavesOf[i] += math.distance(side, ShipLaunchTests.Mast(wings[i]).Hinge.pos) < 0.02f ? 1 : 0;
                }
            }
            Assert.That(leavesOf, Is.All.EqualTo(4), "Panels hang from their own wing");
            AssertFacesSun(manager, ship, leaves);
        }

        private static void AssertFacesSun(EntityManager manager, Entity ship, NativeArray<Entity> leaves)
        {
            using var lights = manager.CreateEntityQuery(typeof(World.Astronomical.Sunlight), typeof(LocalToWorld));
            var sun = lights.GetSingleton<LocalToWorld>().Position;
            var direction = math.normalize(sun - manager.GetComponentData<LocalToWorld>(ship).Position);
            var judged = 0;
            foreach (var entity in leaves)
            {
                judged += AssertRolledToSun(manager.GetComponentData<LocalToWorld>(entity), direction, 0.999f) ? 1 : 0;
            }
            Assert.Greater(judged, 0, "The Sun is in line with every arm, so this says nothing");
        }

        // Open panels only roll about their arm, so the blue faces look to the Sun as far as it stands beside the arm.
        // Close to the arm they rest, and soon after they may still be rolling over. Says whether there was anything to check.
        internal static bool AssertRolledToSun(LocalToWorld panel, float3 direction, float least)
        {
            var across = direction - math.project(direction, panel.Forward);
            if (math.length(across) <= 0.2f)
            {
                return false;
            }
            Assert.Greater(math.dot(math.normalize(panel.Up), math.normalize(across)), least, "A turned mount must still face the Sun");
            return true;
        }

        private static void AssertSame(float4x4 expected, float4x4 actual)
        {
            for (var i = 0; i < 4; i++)
            {
                Assert.Less(math.distance(expected[i], actual[i]), 0.001f);
            }
        }

        private static List<Entity> Anchors(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(GarbagePatch), typeof(GarbageSpawnControl), typeof(Orbiter));
            using var entities = query.ToEntityArray(Allocator.Temp);
            var anchors = new List<Entity>();
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<GarbagePatch>(entity).IsActive)
                {
                    anchors.Add(entity);
                }
            }
            anchors.Sort((a, b) => manager.GetComponentData<GarbagePatch>(a).PatchIndex
                .CompareTo(manager.GetComponentData<GarbagePatch>(b).PatchIndex));
            return anchors;
        }

        // The yard plans with its own list of the stations. It must match the scene.
        private static void CheckFirstTrip(EntityManager manager, Entity ship)
        {
            var planet = manager.GetComponentData<OrbiterPoint>(ship).Body;
            var mass = (double)manager.GetComponentData<Orbitable>(planet).Mass;
            Assert.AreEqual(FirstTrip.Mass, mass, FirstTrip.Mass * 1e-5);
            Assert.AreEqual(FirstTrip.ParkingRadius, manager.GetComponentData<Orbiter>(ship).Radius, 1e-4);
            var anchors = Anchors(manager);
            var first = manager.GetComponentData<Orbiter>(anchors[0]).CurrentAngle;
            Assert.AreEqual(FirstTrip.Stations.Length, anchors.Count);
            for (var i = 0; i < anchors.Count; i++)
            {
                var orbit = manager.GetComponentData<Orbiter>(anchors[i]);
                Assert.AreEqual(FirstTrip.Stations[i].Radius, orbit.Radius, 1e-4);
                var pocket = manager.GetComponentData<GarbagePatch>(anchors[i]).PocketOrbit(orbit);
                AssertAngle(FirstTrip.Pocket(i).CurrentAngle, pocket.CurrentAngle - first);
                var station = manager.GetComponentData<GarbageSpawnControl>(anchors[i]).Station;
                var roles = manager.HasComponent<ShipBuilder>(station) ? StationRoles.Refits : StationRoles.None;
                if (manager.HasComponent<FuelDepot>(station))
                {
                    roles |= StationRoles.Refuels;
                    Assert.AreEqual(600, manager.GetComponentData<FuelDepot>(station).Price, "What the depot charges");
                    AssertAngle(FirstTrip.Berth(i).CurrentAngle,
                        manager.GetComponentData<FuelDepot>(station).Berth(orbit).CurrentAngle - first);
                }
                if (manager.HasComponent<CargoBuyer>(station))
                {
                    roles |= StationRoles.Buys;
                    AssertAngle(FirstTrip.Berth(i).CurrentAngle,
                        manager.GetComponentData<CargoBuyer>(station).Berth(orbit).CurrentAngle - first);
                }
                Assert.AreEqual(FirstTrip.Stations[i].Roles, roles, $"Station {i}");
            }
        }

        private static void AssertAngle(double expected, double actual)
        {
            Assert.Greater(math.cos(expected - actual), 1 - 1e-6, $"Expected {expected}, got {actual}");
        }

        private IEnumerator EnterYard()
        {
            yield return SpaceJunkyardTests.AwaitChange(() => GameObject.Find("Shipyard") != null);
            var host = GameObject.Find("Shipyard");
            _yard = host.GetComponent<Shipyard>();
            _camera = host.GetComponent<Camera>();
            _root = host.GetComponent<UIDocument>().rootVisualElement;
            UseDraftFolder(_yard, ref _folder);
            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Source);
            yield return SpaceJunkyardTests.AwaitChange(() => _root.Q("hold.large").worldBound.width > 0);
        }

        internal static void UseDraftFolder(Shipyard yard, ref string folder)
        {
            folder ??= Path.Combine(Path.GetTempPath(), "sj-yard-" + Guid.NewGuid().ToString("N"));
            yard.DraftPath = Path.Combine(folder, "draft.json");
        }

        internal static void RemoveDraftFolder(ref string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
            folder = null;
        }

        private void AssertSpecs(string cost, string left, string cargo, string flights)
        {
            Assert.AreEqual(cost, _root.Q<Label>("cost").text);
            Assert.AreEqual(left, _root.Q<Label>("left").text);
            Assert.AreEqual(cargo, _root.Q<Label>("cargo").text);
            Assert.AreEqual(flights, _root.Q<Label>("flights").text);
        }

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 0.02f, $"Expected {expected}, got {actual}");
        }

        private string Status()
        {
            return Words(_root);
        }

        // The messages in the design panel, a line for each.
        internal static string Words(VisualElement yard)
        {
            return string.Join("\n", yard.Query<RoleText>(className: "words").ToList().Select(words => words.Words).Where(text => text != ""));
        }

        // The levels of those messages, in the same order.
        private string Levels()
        {
            return string.Join(" ", _root.Query(className: "message").Where(row => row.Q<Label>(className: "words").text != "").ToList()
                .Select(row => new[] { "info", "warning", "error" }.Single(row.ClassListContains)));
        }

        // What Launch looks like.
        private string Look()
        {
            return new[] { "checking", "wrong", "over", "unfinished", "ready" }.Single(_root.Q("launch").ClassListContains);
        }

        private void Press(string button)
        {
            Assert.IsTrue(_root.Q(button).enabledInHierarchy, button);
            SpaceJunkyardTests.Submit(_root.Q<Button>(button));
        }

        private ShipPart Part(int index)
        {
            return _yard.Draft.Blueprint.Parts[index];
        }

        private int Count()
        {
            return _yard.Draft.Blueprint.Parts.Count;
        }

        // True from a shape change until the next frame hands it to the surface jobs.
        private bool Waiting()
        {
            var field = typeof(Shipyard).GetField("_dirty", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            return (bool)field.GetValue(_yard);
        }

        private void HoldAndMove(Vector3 from, Vector3 to)
        {
            Touch(0, At(from), TouchPhase.Began);
            Touch(0, At(to), TouchPhase.Moved);
        }

        private void FinishFirstFinger(Vector3 from)
        {
            var end = At(from) + new Vector2(40, 30);
            Touch(0, end, TouchPhase.Moved);
            Touch(0, end, TouchPhase.Ended);
        }

        private void TapButton(string button, int finger)
        {
            Assert.IsTrue(_root.Q(button).enabledInHierarchy, button);
            Tap(button, finger);
        }

        private void Tap(string module, int finger = 0)
        {
            var center = _root.Q(module).worldBound.center;
            Touch(finger, center, TouchPhase.Began);
            Touch(finger, center, TouchPhase.Ended);
            // Only tests about waiting parts wait for them.
            _yard.FinishTaps();
        }

        // The ship as a whole, which turns while the camera stands still.
        private Transform ShipRoot => Hidden<MeshFilter>("_shell").transform.parent;
        // Where the camera is, as seen from the ship.
        private Pose Eye => new(ShipRoot.InverseTransformPoint(_camera.transform.position),
            Quaternion.Inverse(ShipRoot.rotation) * _camera.transform.rotation);

        // Where a place on the ship shows.
        private Vector2 At(Vector3 point)
        {
            return Drawn(ShipRoot.TransformPoint(point));
        }

        // Where a place in the room shows.
        private Vector2 Drawn(Vector3 point)
        {
            var view = _camera.WorldToViewportPoint(point);
            return new Vector2(view.x, 1 - view.y) * _root.panel.visualTree.layout.size;
        }

        private void Drag(Vector2 from, Vector2 to)
        {
            Touch(0, from, TouchPhase.Began);
            Touch(0, Vector2.Lerp(from, to, 0.4f), TouchPhase.Moved);
            Touch(0, to, TouchPhase.Moved);
            Touch(0, to, TouchPhase.Ended);
        }

        // Batch mode has no focused window, so deliver touches to the panel the way its input module does.
        private void Touch(int finger, Vector2 position, TouchPhase phase)
        {
            var touch = new Touch { fingerId = finger, position = position, rawPosition = position, phase = phase };
            using EventBase pointer = phase switch
            {
                TouchPhase.Began => PointerDownEvent.GetPooled(touch, EventModifiers.None),
                TouchPhase.Moved => PointerMoveEvent.GetPooled(touch, EventModifiers.None),
                TouchPhase.Canceled => PointerCancelEvent.GetPooled(touch, EventModifiers.None),
                _ => PointerUpEvent.GetPooled(touch, EventModifiers.None)
            };
            _root.panel.visualTree.SendEvent(pointer);
        }
    }
}
