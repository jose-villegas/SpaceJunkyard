using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TouchAndMouseChooseAJoinForEachPart()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            AssertJoin(null);
            OpenDesign(Boosters(2));
            Hold(2);
            AssertJoin(true);
            yield return Settle();
            var revision = _yard.Draft.Revision;
            TapButton("blend", 0);
            Assert.AreEqual(revision + 1, _yard.Draft.Revision);
            Assert.IsTrue(_yard.Checking, "A join can let go of a part");
            AssertJoin(false);
            Assert.IsTrue(_root.Q("remove").enabledSelf, "Still selected");
            Assert.AreEqual(ClayJoin.Soft, Part(1).Join);
            Assert.AreEqual(ClayJoin.Hard, Part(2).Join);
            yield return Settle();
            yield return null;
            Assert.IsFalse(_yard.Checking, "One check is enough");

            // The same with a mouse, on the other booster. The hull hides that, so the first click only lets go.
            Click(At(Part(1).Position));
            AssertJoin(null);
            Click(At(Part(1).Position));
            AssertJoin(true);
            Click(_root.Q("blend").worldBound.center);
            AssertJoin(false);
            Assert.AreEqual(ClayJoin.Hard, Part(1).Join);
            Press("undo");
            Assert.AreEqual(ClayJoin.Soft, Part(1).Join);
            Assert.AreEqual(ClayJoin.Hard, Part(2).Join);

            // Nothing is selected after an undo, so there is nothing to change.
            AssertJoin(null);
            var before = JsonUtility.ToJson(_yard.Draft.Blueprint);
            Click(_root.Q("blend").worldBound.center);
            Tap("blend");
            Assert.AreEqual(before, JsonUtility.ToJson(_yard.Draft.Blueprint));
        }

        [UnityTest]
        public IEnumerator NewPartsStartWithTheJoinThatWasChosenLast()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            Tap("drive.booster");
            AssertJoin(true);
            Press("blend");
            AssertJoin(false);
            Tap("tank.standard");
            AssertJoin(false);
            // The same for a part pulled out of the tray.
            Drag(_root.Q("hold.standard").worldBound.center, At(new Vector3(-1.2f, 0, -1.5f)));
            AssertJoin(false);
            Assert.AreEqual(ClayJoin.Hard, Part(3).Join);

            // The foot of a wing is clay like any other. The hull has no join.
            Tap("solar.wing");
            AssertJoin(false);
            Assert.AreEqual(ClayJoin.Hard, Part(4).Join);
            Assert.AreEqual(ClayJoin.Soft, Part(0).Join);
            Tap("collector.scoop");
            AssertJoin(false);

            // One undo brings back the part and the choice.
            Press("blend");
            AssertJoin(true);
            Assert.AreEqual(ClayJoin.Soft, _yard.Draft.Blueprint.Join);
            Press("undo");
            Assert.AreEqual(ClayJoin.Hard, Part(5).Join);
            Assert.AreEqual(ClayJoin.Hard, _yard.Draft.Blueprint.Join);

            Press("save");
            SelectPart("hold.standard");
            Press("blend");
            yield return StartOver();
            Tap("tank.standard");
            AssertJoin(true);
            OpenSaved();
            AssertJoin(null);
            Tap("tank.standard");
            AssertJoin(false);
            yield return StartOver();
            Tap("tank.standard");
            AssertJoin(false);
            LoadMochi();
            Assert.AreEqual(ClayJoin.Soft, Part(1).Join, "Mochi looks the way it always did");
            Tap("tank.standard");
            AssertJoin(false);

            // A launch or an undo in between still counts as an edit.
            OpenDesign(ShipBlueprintTests.Mochi());
            SelectPart("drive.booster");
            Press("blend");
            Press("launch");
            Press("undo");
            Assert.IsTrue(_yard.Checking);
            yield return Settle();
            yield return null;
            Assert.AreEqual(0, Launches(), "Undo cancels a waiting launch");
            Assert.AreEqual("All systems fitted", Status());
        }

        [UnityTest]
        public IEnumerator JoinsChangedWithOtherFingersDownAreSafe()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipBlueprintTests.Mochi());
            Press("launch");
            SelectPart("drive.booster");
            var home = Part(1).Position;
            var empty = _root.panel.visualTree.layout.size * new Vector2(0.5f, 0.8f);
            var size = _camera.orthographicSize;
            Touch(0, At(home), TouchPhase.Began);
            Touch(1, empty, TouchPhase.Began);
            TapButton("blend", 2);
            Assert.AreEqual(ClayJoin.Hard, Part(1).Join);
            AssertJoin(false);
            Touch(1, empty + Vector2.right * 80, TouchPhase.Moved);
            Touch(0, At(home) + Vector2.right * 80, TouchPhase.Moved);
            Touch(1, empty, TouchPhase.Ended);
            Touch(0, At(home), TouchPhase.Ended);
            yield return null;
            AssertNear(home, Part(1).Position);
            Assert.AreEqual(size, _camera.orthographicSize, 1e-4f);
            yield return Settle();
            yield return null;
            Assert.AreEqual(0, Launches(), "The launch was for the soft ship");
            Assert.AreEqual("All systems fitted", Status());
            Press("undo");
            Assert.AreEqual(ClayJoin.Soft, Part(1).Join, "One step");

            // A part on its way out of the tray.
            Press("undo");
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(0, At(new Vector3(-1.2f, 0, -1.5f)), TouchPhase.Moved);
            var held = Count() - 1;
            var spot = Part(held).Position;
            TapButton("blend", 1);
            Assert.AreEqual(ClayJoin.Hard, Part(held).Join);
            FinishFirstFinger(spot);
            AssertNear(spot, Part(held).Position);
            Press("undo");
            Assert.AreEqual(held + 1, Count());
            Assert.AreEqual(ClayJoin.Soft, Part(held).Join);
            Press("undo");
            Assert.AreEqual(held, Count());
        }

        [UnityTest]
        public IEnumerator AHardPartAcrossASoftGapNeitherLaunchesNorCostsAnything()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAt(1);
            // Behind the hold, where it pushes in balance.
            ship.Parts.Find(part => part.Id == "drive.booster").Position = new Vector3(3.2f, -0.14f, 0.22f);
            ship.Parts.Find(part => part.Id == "tank.standard").Position =
                new Vector3(0.5f, -0.14f, 1.27f + 0.55f + PartJoinTests.Gap);
            OpenDesign(ship);
            yield return Settle();
            Assert.AreEqual("All systems fitted", Status());
            SelectPart("tank.standard");
            Press("blend");
            yield return AssertRejected("Not attached: Fuel tank");
            Assert.AreEqual(SceneNames.Shipyard, SceneManager.GetActiveScene().name);
            Press("blend");
            yield return Settle();
            Assert.IsTrue(_root.Q("launch").ClassListContains("ready"));
        }

        [UnityTest]
        public IEnumerator MixedJoinsFlyAsBuiltAndChangeForFreeInARefit()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            OpenDesign(ShipLaunchTests.Traveller());
            SelectPart("drive.booster");
            Press("blend");
            var design = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_yard.Draft.Blueprint));
            Assert.AreEqual(ClayJoin.Hard, design.Parts[1].Join);
            Press("launch");
            yield return EnterFlight();
            var ship = Ship(World);
            CheckAssembly(World, ship, design, Clay());
            CheckClay(design);
            yield return Sell(ship, 10);
            var cash = Cash(World);

            yield return OpenBay();
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(_yard.Draft.Blueprint));
            SelectPart("hold.standard", 0.5f);
            Press("blend");
            Assert.IsTrue(_yard.Draft.Changed);
            Assert.AreEqual("$0", _root.Q<Label>("cost").text);
            design.Parts.Find(part => part.Id == "hold.standard").Join = ClayJoin.Hard;
            Press("launch");
            yield return LeaveBay();
            Assert.AreEqual(cash, Cash(World));
            Assert.AreEqual(JsonUtility.ToJson(design), JsonUtility.ToJson(ShipDesign.Read(World, ship, "Traveller")));
            CheckClay(design);
        }

        // The clay in orbit is the surface of this design and no other.
        private static void CheckClay(ShipBlueprint design)
        {
            var field = ShipClay.Build(design);
            var farthest = 0f;
            foreach (var vertex in Clay().vertices)
            {
                farthest = Mathf.Max(farthest, Mathf.Abs(field.Distance(vertex)));
            }
            // Where hard edges meet, a vertex lies a little off the surface, but never by a whole sample.
            Assert.Less(farthest, 0.05f);
            var whole = ShipBlueprintTests.Measure(field);
            Assert.Less(Vector3.Distance(whole.min, Clay().bounds.min), 0.01f, "Some of the ship is missing");
            Assert.Less(Vector3.Distance(whole.max, Clay().bounds.max), 0.01f, "Some of the ship is missing");
        }

        // Null means that there is nothing the button could change. On its way out it keeps the look it had.
        private void AssertJoin(bool? soft)
        {
            var join = _root.Q<Button>("blend");
            Assert.AreEqual("Soft joins", join.tooltip);
            Assert.AreEqual(soft != null, join.enabledSelf);
            if (soft != null)
            {
                Assert.AreEqual(soft, join.ClassListContains("active"));
            }
        }

        private void Click(Vector2 position)
        {
            var mouse = new Event { type = EventType.MouseDown, mousePosition = position, clickCount = 1 };
            using (var down = PointerDownEvent.GetPooled(mouse))
            {
                _root.panel.visualTree.SendEvent(down);
            }
            mouse.type = EventType.MouseUp;
            using var up = PointerUpEvent.GetPooled(mouse);
            _root.panel.visualTree.SendEvent(up);
        }
    }
}
