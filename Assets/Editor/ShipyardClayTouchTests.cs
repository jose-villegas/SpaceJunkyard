using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The press on what the flight and the yard have of their own: rolling pictures, speeds and the list of ships.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator Flight_NothingCoversTheHollow_AndSpeedsKeepTheirColoursWhileStopped()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            ClayTouchTests.AssertCorners(_root);
            ClayTouchTests.AssertCorners(resources);
            foreach (var name in FlightIcons)
            {
                var button = Icon(resources, name);
                var faces = button.Query(className: "face").ToList();
                Assert.AreEqual(2, faces.Count, name);
                Touch(0, button.worldBound.center, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} gives way");
                Assert.IsTrue(faces.All(face => face.resolvedStyle.backgroundColor.a < 0.01f), $"{name}: a picture covers the hollow");
                Touch(0, button.worldBound.center, TouchPhase.Canceled);
                yield return Pass(0.6f);
                Assert.IsTrue(faces.All(face => face.resolvedStyle.backgroundColor.a > 0.99f), $"{name}: a picture rolls on its colour");
            }

            yield return OpenTime();
            var speed = _root.Q("speed-1");
            Tap("speed-1");
            yield return null;
            yield return null;
            Assert.AreNotEqual(StyleKeyword.Null, speed.style.borderBottomColor.keyword, "Still coming back");
            Tap("pause");
            yield return Within(5, () => speed.ClassListContains("next"));
            yield return null;
            yield return null;
            Assert.AreEqual(StyleKeyword.Null, speed.style.borderBottomColor.keyword, "Only an outline now, in its own colour");
            Assert.AreEqual(StyleKeyword.Null, speed.style.borderLeftColor.keyword);
            yield return Pass(0.6f);
            foreach (var button in new[] { speed, _root.Q("pause") })
            {
                Assert.AreEqual(StyleKeyword.Null, button.style.scale.keyword, $"{button.name} comes back while the time is stopped");
                Assert.AreEqual(StyleKeyword.Null, button.style.borderBottomColor.keyword, button.name);
            }
        }

        [UnityTest]
        public IEnumerator ShipsInTheList_GiveWay_AndLetGoWhenItSlides()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            WriteBrokenShips();
            for (var number = 4; number <= 9; number++)
            {
                File.WriteAllText(CopyPath(number), "damaged");
            }
            Press("open");
            yield return null;
            yield return null;
            var list = _root.Q<ScrollView>("choices");
            var bench = JsonUtility.ToJson(_yard.Draft.Blueprint);
            foreach (var name in new[] { "design-kept-1", "design-kept-2-delete" })
            {
                list.scrollOffset = Vector2.zero;
                yield return Pass(0.1f);
                var button = _root.Q(name);
                Assert.IsTrue(Shown(button), name);
                var at = button.worldBound.center;
                Touch(0, at, TouchPhase.Began);
                yield return Pass(0.2f);
                Assert.AreNotEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} gives way");
                for (var step = 1; step <= 6; step++)
                {
                    Touch(0, at + 10 * step * Vector2.down, TouchPhase.Moved);
                    yield return null;
                }
                Assert.Greater(list.scrollOffset.y, 0, $"{name}: the list slides");
                yield return Pass(0.6f);
                Assert.AreEqual(StyleKeyword.Null, button.style.scale.keyword, $"{name} lets go though the finger is still down");
                Touch(0, at + 60 * Vector2.down, TouchPhase.Ended);
                yield return null;
                yield return null;
                Assert.IsTrue(_root.Q("design").ClassListContains("choosing"), $"{name}: sliding opens nothing");
                Assert.IsFalse(Shown(_root.Q("ask")), $"{name}: sliding asks nothing");
                Assert.AreEqual(bench, JsonUtility.ToJson(_yard.Draft.Blueprint), name);
            }
        }

        // The press runs on this time, also while the game is stopped.
        private static IEnumerator Pass(float seconds)
        {
            var until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }
    }
}
