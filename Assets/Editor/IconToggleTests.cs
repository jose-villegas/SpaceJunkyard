using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The clock is the first icon that opens and closes its panel.
    public partial class ShipyardTests
    {
        // On phones and on a desktop at every size: the clock never moves, its strip is as wide as the orbit below it, and
        // neither changes the other.
        [UnityTest]
        public IEnumerator TheClockKeepsItsPlaceWhateverIsOpen()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            PressesTakeNoTime();
            var commands = GameObject.Find("Commands").GetComponent<UIDocument>();
            var resources = GameObject.Find("Resources").GetComponent<UIDocument>().rootVisualElement;
            var camera = Camera.main;
            var tracker = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<Tools.Camera.CameraTrackerSystem>();
            var clock = _root.Q("time-toggle");
            var strip = _root.Q("simulation-panel");
            var orbit = _root.Q("orbit-panel");
            var speeds = strip.Query<Button>().Where(button => button != clock).ToList();
            try
            {
                foreach (var screen in FlightScreens().Concat(UiSize.Choices.Select(size => ("Desktop", 1600, 900, 96f, 0f, size))))
                {
                    yield return UseFlightScreen(screen, resources);
                    yield return Fold(resources, "orbit-toggle", PanelSize.Open);
                    yield return Within(10, () => camera.transform.parent.position == (Vector3)tracker.TrackedTransform.Position);
                    var where = $"{screen.Item1} at {screen.Item6}%";
                    yield return OpenTime(false);
                    var at = clock.worldBound;
                    var below = orbit.worldBound;
                    Assert.AreEqual(at, strip.worldBound, $"{where}: closed, only the clock is left");
                    Assert.IsFalse(speeds.Any(Shown), $"{where}: a speed shows");
                    Assert.IsTrue(Shown(clock.Q(className: "fold-value")), $"{where}: which speed?");
                    CheckFlightPanels(resources, camera, tracker.TrackedEntity, where + ", closed");
                    // The longest it has to say.
                    var (sign, value) = (_root.Q<TimeSign>("time-sign"), clock.Q<Label>(className: "fold-value"));
                    var (triangles, words) = (sign.Triangles, value.text);
                    (sign.Triangles, value.text) = (GameDynamics.Speeds.Length, $"{GameDynamics.Speeds[^1]}×");
                    yield return null;
                    yield return null;
                    // The clock turns its closed face to the front first.
                    yield return Within(2, () => sign.parent.worldBound.height > sign.parent.layout.height * 0.99f);
                    Assert.IsTrue(Inside(at, sign.parent.worldBound), $"{where}: {sign.parent.worldBound} leaves the clock {at}");
                    (sign.Triangles, value.text) = (triangles, words);

                    yield return OpenTime();
                    Assert.AreEqual(at, clock.worldBound, $"{where}: the clock moved");
                    Assert.AreEqual(below, orbit.worldBound, $"{where}: the strip moved the orbit");
                    var open = strip.worldBound;
                    Assert.AreEqual(orbit.worldBound.width, open.width, 0.6f, $"{where}: one width on the right");
                    Assert.AreEqual((at.xMax, at.yMin, at.height), (open.xMax, open.yMin, open.height), where);
                    Assert.IsTrue(speeds.Count == GameDynamics.Speeds.Length + 1 && speeds.All(Shown), $"{where}: every speed and the pause");
                    foreach (var speed in speeds)
                    {
                        Assert.IsTrue(Inside(open, speed.worldBound), $"{where}: {speed.name} at {speed.worldBound} leaves {open}");
                        Assert.LessOrEqual(speed.worldBound.xMax, at.xMin, $"{where}: {speed.name} is under the clock");
                    }
                    CheckFlightPanels(resources, camera, tracker.TrackedEntity, where + ", open");

                    // Stopped, one speed has an outline, and every button keeps its place and its size for a finger.
                    var widths = speeds.Select(speed => speed.worldBound).ToArray();
                    SpaceJunkyardTests.Submit(_root.Q<Button>("pause"));
                    yield return Within(5, () => Shown(_root.Q("time-stopped")));
                    yield return LayoutSettles();
                    CollectionAssert.AreEqual(widths, speeds.Select(speed => speed.worldBound).ToArray(), $"{where}: stopping moved a button");
                    CheckFlightPanels(resources, camera, tracker.TrackedEntity, where + ", stopped");
                    if (screen.Item1 != "Desktop")
                    {
                        CheckFingers(strip, where + ", stopped");
                    }
                    yield return OpenTime(false);
                    var badge = _root.Q("time-stopped").worldBound;
                    Assert.AreEqual(at.xMax + 3, badge.xMax, 1, $"{where}: the badge of the stopped clock");
                    Assert.AreEqual(at.yMin - 3, badge.yMin, 1, $"{where}: the badge of the stopped clock");
                    CheckFlightPanels(resources, camera, tracker.TrackedEntity, where + ", stopped and closed");
                    yield return OpenTime();
                    SpaceJunkyardTests.Submit(_root.Q<Button>("speed-1"));

                    yield return Fold(resources, "orbit-toggle", PanelSize.Icon);
                    Assert.AreEqual((at, open), (clock.worldBound, strip.worldBound), $"{where}: the orbit moved the strip");
                }
            }
            finally
            {
                commands.panelSettings.targetTexture = null;
                camera.targetTexture = null;
                LeavePhone(null);
            }
        }

        // Closed in a new game. Open until the next tap on the clock, whatever speed is chosen, also in the next game, and on
        // phones apart from the desktop.
        [UnityTest]
        public IEnumerator TheSpeedsStayAsThePlayerLeftThem()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var settings = GameObject.Find("Commands").GetComponent<UIDocument>().panelSettings;
            var phone = Phones[1];
            try
            {
                yield return UsePanelScreen(settings, Camera.main, _root, phone.Width, phone.Height, phone.Dpi);
                Assert.IsFalse(Shown(_root.Q("speeds")), "Closed in a new game");
                var value = _root.Q("time-toggle").Q<Label>(className: "fold-value");
                Assert.AreEqual("1×", value.text);
                yield return OpenTime();
                SpaceJunkyardTests.Submit(_root.Q<Button>("speed-20"));
                yield return Within(5, () => value.text == "20×");
                Assert.IsTrue(Shown(_root.Q("speeds")), "Choosing a speed closes nothing");
                // The strip itself shows the speed, so the number turns away with the closed face.
                yield return Within(2, () => _root.Q("time-toggle").Q(className: "closed-face").resolvedStyle.opacity < 0.01f);

                yield return UsePanelScreen(settings, Camera.main, _root, 1600, 900, 96);
                Assert.IsFalse(Shown(_root.Q("speeds")), "The desktop has its own");
                yield return UsePanelScreen(settings, Camera.main, _root, phone.Width, phone.Height, phone.Dpi);
                Assert.IsTrue(Shown(_root.Q("speeds")), "Back on the phone");

                settings.targetTexture = null;
                yield return FlyWithOrbit();
                yield return UsePanelScreen(settings, Camera.main, _root, phone.Width, phone.Height, phone.Dpi);
                Assert.IsTrue(Shown(_root.Q("speeds")), "In the next game");
                yield return OpenTime(false);
                Assert.IsFalse(Shown(_root.Q("speeds")), "Until the clock closes them");
            }
            finally
            {
                settings.targetTexture = null;
                if (Camera.main != null)
                {
                    Camera.main.targetTexture = null;
                }
                LeavePhone(null);
            }
        }

        private IEnumerator FlyWithOrbit(bool open = true)
        {
            // The runner does not wait for a load in here, and until it is done the flight before may still be there.
            var load = SceneManager.LoadSceneAsync("Assets/Scenes/SampleScene.unity");
            yield return Within(60, () => load.isDone);
            _root = GameObject.Find("Commands").GetComponent<UIDocument>().rootVisualElement;
            yield return Within(120, () => _root.Q("selection-panel").worldBound.width > 0);
            if (open && !_root.Q("orbit-panel").ClassListContains("open"))
            {
                SpaceJunkyardTests.Submit(_root.Q<Button>("orbit-toggle"));
            }
        }

        // Opens or closes the speeds beside the clock.
        private IEnumerator OpenTime(bool open = true)
        {
            if (Shown(_root.Q("speeds")) != open)
            {
                Toggle(_root.Q<Button>("time-toggle"));
            }
            yield return null;
            // The clock is a little larger until its press is over.
            yield return Within(2, () => _root.Q("time-toggle").style.scale.keyword == StyleKeyword.Null);
            Assert.AreEqual(open, Shown(_root.Q("speeds")), "The speeds");
        }
    }
}
