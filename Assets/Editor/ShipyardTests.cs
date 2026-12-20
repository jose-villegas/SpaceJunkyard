using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public class ShipyardTests
    {
        private static readonly string[] Essentials =
        {
            "drive.booster", "drive.booster", "tank.standard", "solar.wings", "collector.scoop", "hold.standard"
        };

        private string _folder;
        private Shipyard _yard;
        private VisualElement _root;
        private Camera _camera;

        [UnityTearDown]
        public IEnumerator LeaveYard()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            if (_folder != null && Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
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
            StringAssert.Contains("Missing: Booster, Fuel tank, Solar wings, Collector, Hold", Status());
            var mesh = GameObject.Find("SDF shell").GetComponent<MeshFilter>().sharedMesh;
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.vertexCount > 0);
            var bare = mesh.bounds.size;

            foreach (var id in Essentials)
            {
                Assert.IsFalse(_yard.Draft.Specs.Flightworthy, id);
                Tap(id);
            }
            AssertSpecs("$800", "$200", "24", "4");
            Assert.AreEqual("All systems fitted", Status());
            Assert.IsTrue(_root.Q("status").ClassListContains("done"));
            Assert.AreEqual(8, UnityEngine.Object.FindObjectsByType<SolarLeafAuthoring>().Length);
            yield return SpaceJunkyardTests.AwaitChange(() => mesh.bounds.size.z > bare.z + 1);

            Tap("tank.standard");
            AssertSpecs("$950", "$50", "24", "8");
            Assert.IsTrue(_yard.Draft.Specs.Flightworthy);
            Press("undo");
            AssertSpecs("$800", "$200", "24", "4");

            // Trade the small hold for the large one.
            Press("undo");
            Tap("hold.large");
            AssertSpecs("$950", "$50", "40", "4");
            Assert.IsTrue(_yard.Draft.Specs.Flightworthy);

            Press("reset");
            AssertSpecs("$0", "$1000", "0", "0");
            Assert.AreEqual(0, UnityEngine.Object.FindObjectsByType<SolarLeafAuthoring>().Length);
            Press("undo");
            AssertSpecs("$950", "$50", "40", "4");
            Press("example");
            AssertSpecs("$800", "$200", "24", "4");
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
            AssertNear(spot, parts[1].Position);
            Assert.AreEqual("$125", _root.Q<Label>("cost").text);

            var goal = new Vector3(-0.6f, -0.13f, -1.5f);
            Drag(At(spot), At(goal));
            AssertNear(goal, parts[1].Position);
            yield return null;
            yield return null;
            Assert.AreEqual(DisplayStyle.Flex, _root.Q("tag").resolvedStyle.display);
            Press("lift");
            var start = At(goal);
            Drag(start, start + Vector2.down * 40);
            Assert.Greater(parts[1].Position.y, 0.1f);
            Assert.AreEqual(goal.x, parts[1].Position.x, 0.02f);
            Press("turn");
            start = At(parts[1].Position);
            Drag(start, start + new Vector2(90, 30));
            Assert.Greater(Quaternion.Angle(Quaternion.identity, parts[1].Rotation), 30);
            Press("undo");
            parts = _yard.Draft.Blueprint.Parts;
            Assert.AreEqual(Quaternion.identity, parts[1].Rotation, "A turn is one step");
            Press("undo");
            parts = _yard.Draft.Blueprint.Parts;
            AssertNear(goal, parts[1].Position);

            var before = _camera.transform.rotation;
            var size = _camera.orthographicSize;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            Drag(empty, empty + Vector2.right * 60);
            Assert.Greater(Quaternion.Angle(before, _camera.transform.rotation), 10);
            AssertNear(goal, parts[1].Position);

            // A second finger ends the drag and zooms. The lifted finger must not move anything after that.
            Press("move");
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

            Drag(At(goal), card);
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
            Press("open");
            Assert.AreEqual("No saved design yet", Status());
            Press("example");
            Tap("hold.large");
            AssertSpecs("$1050", "-$50", "64", "4");
            Assert.AreEqual("$50 over budget", Status());
            Assert.IsTrue(_root.Q("left").ClassListContains("over"));
            Tap("hold.large");
            Assert.AreEqual(8, _yard.Draft.Blueprint.Parts.Count);
            Assert.AreEqual("No room for more parts", Status());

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
            Press("reset");
            Press("open");
            Assert.AreEqual(saved, JsonUtility.ToJson(_yard.Draft.Blueprint));
            AssertSpecs("$1050", "-$50", "64", "4");
            Assert.AreEqual("Heavy Mochi", name.value);

            Press("reset");
            File.WriteAllText(_yard.DraftPath, "{\"Version\":1");
            LogAssert.Expect(LogType.Warning, new Regex("Could not open the draft"));
            Press("open");
            Assert.AreEqual("Could not open the design", Status());
            Assert.AreEqual(1, _yard.Draft.Blueprint.Parts.Count);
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
                foreach (var language in text.Set.All)
                {
                    text.Use(language);
                    yield return null;
                    yield return null;
                    foreach (var panel in new[] { "tray", "design", "edits", "tools" })
                    {
                        CheckFit(_root.Q(panel), language.Code);
                    }
                    Assert.Less(_root.Q("tray").worldBound.xMax, _root.Q("tools").worldBound.xMin, language.Code);
                    Assert.Less(_root.Q("tools").worldBound.xMax, _root.Q("design").worldBound.xMin, language.Code);
                }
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
            Tap("drive.booster");
            Tap("drive.booster");
            var other = Part(1).Position;
            var home = Part(2).Position;
            var goal = home + new Vector3(-0.5f, 0, 0.2f);

            HoldAndMove(home, goal);
            TapButton("remove", 1);
            Assert.AreEqual(2, Count());
            FinishFirstFinger(goal);
            Assert.AreEqual(2, Count());
            AssertNear(other, Part(1).Position);
            Press("undo");
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            HoldAndMove(home, goal);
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
            HoldAndMove(home, goal);
            var spot = new Vector3(0, -0.75f, -2);
            Touch(1, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(1, At(spot), TouchPhase.Moved);
            Assert.AreEqual(4, Count());
            FinishFirstFinger(goal);
            Touch(1, At(spot), TouchPhase.Moved);
            Touch(1, At(spot), TouchPhase.Ended);
            AssertNear(spot, Part(3).Position);
            AssertNear(goal, Part(2).Position);
            Press("undo");
            Assert.AreEqual(3, Count());
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            foreach (var button in new[] { "blend", "lift", "turn", "move" })
            {
                HoldAndMove(home, goal);
                TapButton(button, 1);
                FinishFirstFinger(goal);
                AssertNear(goal, Part(2).Position);
                Assert.AreEqual(Quaternion.identity, Part(2).Rotation, button);
                if (button == "blend")
                {
                    Press("undo");
                    Assert.AreEqual(ShipBlueprint.SoftBlend, _yard.Draft.Blueprint.Blend);
                    AssertNear(goal, Part(2).Position);
                }
                Press("undo");
                AssertNear(home, Part(2).Position);
                Press("move");
            }

            HoldAndMove(home, goal);
            _root.Q<TextField>("ship-name").value = "Comet";
            FinishFirstFinger(goal);
            Press("undo");
            Assert.AreEqual("My ship", _yard.Draft.Blueprint.Name);
            AssertNear(goal, Part(2).Position);
            Press("undo");
            AssertNear(home, Part(2).Position);

            // Text still being typed is committed before the drag that interrupts it.
            _root.Q("ship-name").Q<TextElement>(className: "unity-text-element--inner-input-field-component").text = "Nova";
            Drag(At(home), At(goal));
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
            Press("open");
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));

            Drag(At(home), At(goal));
            AssertNear(goal, Part(0).Position);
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
            Tap("drive.booster");
            Tap("drive.booster");
            var home = Part(2).Position;
            yield return SpaceJunkyardTests.AwaitChange(() => !Waiting());

            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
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
        private static void CheckFit(VisualElement panel, string language)
        {
            var screen = panel.panel.visualTree.worldBound;
            Assert.LessOrEqual(panel.worldBound.xMax, screen.xMax, language);
            Assert.LessOrEqual(panel.worldBound.yMax, screen.yMax, language);
            foreach (var label in panel.Query<TextElement>().Where(item => !string.IsNullOrEmpty(item.text)).ToList())
            {
                var where = $"{language}: {label.name} '{label.text}'";
                Assert.IsFalse(label.text.StartsWith("yard.") || label.text.StartsWith("module."), where);
                Assert.LessOrEqual(label.worldBound.xMax, panel.worldBound.xMax + 1, where);
                Assert.LessOrEqual(label.worldBound.yMax, panel.worldBound.yMax + 1, where);
                var room = label.contentRect;
                var wraps = label.resolvedStyle.whiteSpace == WhiteSpace.Normal;
                var size = label.MeasureTextSize(label.text, room.width,
                    wraps ? VisualElement.MeasureMode.AtMost : VisualElement.MeasureMode.Undefined, 0,
                    VisualElement.MeasureMode.Undefined);
                // Single-line buttons may shrink from 15 to 11 points.
                var shrink = label is Button ? 11f / 15 : 1;
                Assert.LessOrEqual(size.x * shrink, room.width + 1, where);
                Assert.LessOrEqual(size.y * shrink, room.height + 2, where);
            }
        }

        private IEnumerator EnterYard()
        {
            yield return SpaceJunkyardTests.AwaitChange(() => GameObject.Find("Shipyard") != null);
            var host = GameObject.Find("Shipyard");
            _yard = host.GetComponent<Shipyard>();
            _camera = host.GetComponent<Camera>();
            _root = host.GetComponent<UIDocument>().rootVisualElement;
            // Never touch the design saved by someone playing on this machine.
            _folder = Path.Combine(Path.GetTempPath(), "sj-yard-" + Guid.NewGuid().ToString("N"));
            _yard.DraftPath = Path.Combine(_folder, "draft.json");
            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Source);
            yield return SpaceJunkyardTests.AwaitChange(() => _root.Q("hold.large").worldBound.width > 0);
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
            return _root.Q<Label>("status").text;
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
        }

        private Vector2 At(Vector3 point)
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
