using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Haptics;
using Shared.Press;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The press that every screen shares: seen, felt and never in the way of the work.
    public class ClayTouchTests
    {
        // What the motor gets for one press.
        internal static readonly (HapticPrimitive, float)[] Pressed = { (HapticPrimitive.LowTick, 1), (HapticPrimitive.Click, 0.35f) };

        private readonly Motor _motor = new();

        [UnityTest]
        public IEnumerator Launcher_ButtonsGiveWayAndAreFelt()
        {
            yield return new EnterPlayMode();
            _motor.Pulses.Clear();
            GameHaptics.Use(new Haptics(_motor, () => Time.realtimeSinceStartupAsDouble));
            yield return SceneManager.LoadSceneAsync(0);
            yield return null;
            var menu = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
            yield return new WaitUntil(() => menu.Q<Button>("play").enabledInHierarchy, TimeSpan.FromSeconds(30),
                () => Assert.Fail("The menu never opened"));
            AssertCorners(menu);
            foreach (var name in new[] { "play", "settings" })
            {
                var button = menu.Q<Button>(name);
                var face = button.resolvedStyle.backgroundColor;
                Hover(button, button.worldBound.center);
                yield return Wait(0.1f);
                Assert.Greater(button.resolvedStyle.backgroundColor.grayscale, face.grayscale, $"{name} answers the pointer");
                Hover(button, new Vector2(-100, -100));
                yield return Wait(0.1f);
                Assert.AreEqual(face, button.resolvedStyle.backgroundColor, name);
            }
            var settings = menu.Q<Button>("settings");
            var play = menu.Q<Button>("play");
            var lip = settings.resolvedStyle.borderBottomColor;
            var neighbour = play.worldBound;
            var rest = settings.resolvedStyle.backgroundColor;
            Send(settings, TouchPhase.Began);
            CollectionAssert.AreEqual(Pressed, _motor.Pulses);
            yield return Wait(0.3f);
            Assert.Less(settings.resolvedStyle.scale.value.y, 0.95f, "It gives way");
            foreach (var edge in new[] { settings.resolvedStyle.borderBottomColor, settings.resolvedStyle.borderLeftColor, settings.resolvedStyle.borderRightColor })
            {
                Assert.AreEqual((Color32)settings.resolvedStyle.backgroundColor, (Color32)edge, "Its lower edge and corners go into the face");
            }
            Assert.AreEqual(neighbour, play.worldBound, "Nothing around it moves");
            Send(settings, TouchPhase.Ended);
            Assert.AreEqual(DisplayStyle.Flex, menu.Q("sheet").style.display.value, "The work is done at once");
            Assert.AreEqual(2, _motor.Pulses.Count, "Nothing on release");
            yield return Wait(0.6f);
            Assert.AreEqual(StyleKeyword.Null, settings.style.scale.keyword);
            Assert.AreEqual(StyleKeyword.Null, settings.style.borderBottomColor.keyword);
            Assert.AreEqual(StyleKeyword.Null, settings.style.borderLeftColor.keyword);
            Assert.AreNotEqual(settings.resolvedStyle.backgroundColor, lip);
            Assert.AreEqual(rest, settings.resolvedStyle.backgroundColor, "No finger is left over it");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator Yard_EveryButtonGivesWay_AndARefusalIsFeltOnce()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync("Shipyard");
            yield return null;
            yield return null;
            GameHaptics.Use(new Haptics(_motor, () => Time.realtimeSinceStartupAsDouble));
            var root = GameObject.Find("Shipyard").GetComponent<UIDocument>().rootVisualElement;
            AssertCorners(root);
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
                Assert.AreEqual(StyleKeyword.Null, face.style.borderBottomColor.keyword, button.name + " has its colours back");
            }
            Assert.Greater(pressed, 10);
            _motor.Pulses.Clear();
            GameSound.Act(GameSound.Book.Refuse);
            Assert.AreEqual((HapticPrimitive.Thud, 0.8f), _motor.Pulses.Single());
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

        // The round lower corners take the colour of the sides, though these have no width.
        internal static void AssertCorners(VisualElement root)
        {
            var buttons = root.Query<Button>().ToList().Select(button => button.Q(className: Presses.FaceClass) ?? button).Where(face =>
                face.resolvedStyle.borderBottomWidth > 0 && face.resolvedStyle.borderLeftWidth <= 0).ToList();
            Assert.IsNotEmpty(buttons);
            foreach (var button in buttons)
            {
                var style = button.resolvedStyle;
                Assert.AreEqual((style.borderBottomColor, style.borderBottomColor), (style.borderLeftColor, style.borderRightColor),
                    button.name + " has corners of another colour");
            }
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

            public void Play(HapticPattern pattern, float scale)
            {
                foreach (var pulse in pattern.Pulses)
                {
                    Play(pulse.Primitive, pulse.Strength * scale, pulse.Milliseconds);
                }
            }
        }
    }
}
