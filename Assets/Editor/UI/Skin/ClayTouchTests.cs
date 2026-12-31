using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Haptics;
using Shared.Press;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Screens;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.UI.Skin
{
    // The press that every screen shares: seen, felt and never in the way of the work.
    public class ClayTouchTests
    {
        private readonly Motor _motor = new();
        private string _folder;

        [UnityTearDown]
        public IEnumerator LeaveYard()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
            ShipyardTests.RemoveDraftFolder(ref _folder);
        }

        [UnityTest]
        public IEnumerator Launcher_ButtonsGiveWayAndAreFelt()
        {
            yield return new EnterPlayMode();
            _motor.Pulses.Clear();
            GameHaptics.Use(new Haptics(_motor, () => Time.realtimeSinceStartupAsDouble));
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return null;
            var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
            yield return new WaitUntil(() => menu.Q<Button>("play").enabledInHierarchy, TimeSpan.FromSeconds(30),
                () => Assert.Fail("The menu never opened"));
            // Its colours come softly as it opens.
            yield return new WaitUntil(() => menu.Q(className: "locking") == null, TimeSpan.FromSeconds(5), () => Assert.Fail("Still opening"));
            foreach (var (name, light) in new[] { ("play", "go-light"), ("settings", "button-light") })
            {
                var button = menu.Q<Button>(name);
                var face = PaletteTests.Face(button);
                Hover(button, button.worldBound.center);
                yield return Wait(0.1f);
                Assert.AreEqual(PaletteTests.Named(light), (Color32)PaletteTests.Face(button), $"{name} answers the pointer");
                Hover(button, new Vector2(-100, -100));
                yield return Wait(0.1f);
                Assert.AreEqual(face, PaletteTests.Face(button), name);
            }
            var settings = menu.Q<Button>("settings");
            var play = menu.Q<Button>("play");
            var neighbour = play.worldBound;
            // The mouse goes back over it, and then a finger lands there.
            Hover(settings, settings.worldBound.center);
            yield return Wait(0.1f);
            var pictures = FacePictures.Count;
            Send(settings, TouchPhase.Began);
            Assert.AreEqual((HapticPrimitive.LowTick, 1f), _motor.Pulses.Single());
            yield return Wait(0.3f);
            Assert.Less(settings.resolvedStyle.scale.value.y, 0.95f, "It gives way");
            Assert.AreEqual(PaletteTests.Named("button"), (Color32)PaletteTests.Face(settings), "A finger points at nothing");
            Assert.AreEqual(pictures, FacePictures.Count, "Pictures made for a touch");
            Assert.AreEqual(neighbour, play.worldBound, "Nothing around it moves");
            Send(settings, TouchPhase.Ended);
            Assert.AreEqual(DisplayStyle.Flex, menu.Q("sheet").style.display.value, "The work is done at once");
            Assert.AreEqual(1, _motor.Pulses.Count, "Nothing on release");
            yield return Wait(0.6f);
            Assert.AreEqual(StyleKeyword.Null, settings.style.scale.keyword);
            Assert.AreEqual(PaletteTests.Named("button"), (Color32)PaletteTests.Face(settings), "No finger is left over it");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator Yard_EveryButtonGivesWay_AndARefusalIsFeltOnce()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return null;
            yield return null;
            GameHaptics.Use(new Haptics(_motor, () => Time.realtimeSinceStartupAsDouble));
            var host = GameObject.Find("Shipyard");
            ShipyardTests.UseDraftFolder(host.GetComponent<Shipyard>(), ref _folder);
            var root = host.GetComponent<UIDocument>().rootVisualElement;
            var pressed = 0;
            foreach (var button in root.Query<Button>().ToList().Where(Shown))
            {
                pressed++;
                Send(button, TouchPhase.Began);
                yield return Wait(0.05f);
                var face = button.Q(className: Presses.FaceClass) ?? button;
                Assert.AreNotEqual(StyleKeyword.Null, face.style.scale.keyword, button.name);
                // Off the button, so that nothing is done.
                Send(button, TouchPhase.Ended, new Vector2(-500, -500));
                yield return Wait(0.6f);
                Assert.AreEqual(StyleKeyword.Null, face.style.scale.keyword, button.name + " comes back");
            }
            Assert.Greater(pressed, 10);
            _motor.Pulses.Clear();
            GameSound.Act(GameSound.Book.Refuse);
            Assert.AreEqual((HapticPrimitive.Thud, 0.8f), _motor.Pulses.Single());
            yield return Wait(0.2f);
            _motor.Pulses.Clear();
            GameHaptics.Press();
            GameSound.Act(GameSound.Book.Refuse);
            GameHaptics.Press();
            CollectionAssert.AreEqual(new[] { (HapticPrimitive.LowTick, 1f), (HapticPrimitive.Thud, 0.8f) }, _motor.Pulses,
                "Felt though the stronger press still runs, and the next press does not cut it short");
            _motor.Pulses.Clear();
            GameSound.Play(GameSound.Book.Refuse);
            Assert.IsEmpty(_motor.Pulses, "Nobody asked for this one");
            var launch = root.Q("launch");
            using (var key = KeyDownEvent.GetPooled('\0', KeyCode.F12, EventModifiers.None))
            {
                key.target = launch;
                launch.SendEvent(key);
            }
            GameSound.Act(GameSound.Book.Refuse);
            Assert.IsEmpty(_motor.Pulses, "Keys are not felt");
            yield return new ExitPlayMode();
        }

        private static bool Shown(VisualElement element)
        {
            for (var each = element; each != null; each = each.parent)
            {
                if (each.resolvedStyle.display == DisplayStyle.None || each.resolvedStyle.visibility == Visibility.Hidden)
                {
                    return false;
                }
            }
            var center = element.worldBound.center;
            var top = element.panel.Pick(center);
            return top != null && (top == element || element.Contains(top));
        }

        private static IEnumerator Wait(float seconds)
        {
            var until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until)
            {
                yield return null;
            }
        }

        private static void Send(VisualElement element, TouchPhase phase, Vector2 aside = default)
        {
            var touch = new Touch { position = element.worldBound.center + aside, phase = phase };
            using var evt = phase == TouchPhase.Began
                ? (EventBase)PointerDownEvent.GetPooled(touch, EventModifiers.None) : PointerUpEvent.GetPooled(touch, EventModifiers.None);
            element.panel.visualTree.SendEvent(evt);
        }

        private static void Hover(VisualElement element, Vector2 position)
        {
            using var evt = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = position });
            element.panel.visualTree.SendEvent(evt);
        }

        internal sealed class Motor : IHapticsOutput
        {
            internal readonly List<(HapticPrimitive, float)> Pulses = new();

            public bool Supported => true;

            public void Play(HapticPrimitive primitive, float scale, int milliseconds)
            {
                Pulses.Add((primitive, Mathf.Round(scale * 1000) / 1000));
            }
        }
    }
}
