using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace SpaceJunkyard.Tests
{
    public partial class FlightViewTests
    {
        private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        private Vector3 Angles => _camera.transform.localEulerAngles;

        // Panel points for a drag on the screen.
        private float Points => _hud.panel.visualTree.layout.height / Screen.height;

        [UnityTest]
        public IEnumerator HandsTurnMoveAndRestoreTheView()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            GameSound.Played += Count;
            // Paused, so that nothing but the view can move.
            Time.timeScale = 0;
            yield return null;
            var (clock, place) = (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle);
            var opening = _camera.transform.localRotation;

            // One finger turns, and a drag that begins on a panel does not.
            yield return Stroke(1, Middle(_hud.Q("ship-name")), new Vector2(200, 100));
            Assert.Less(Turned(opening), 0.1f, "From a panel");
            yield return Stroke(1, Free(), new Vector2(100, -20));
            Assert.AreEqual(50 * Points, Angles.y, 1, "Half a degree a point");
            Assert.AreEqual(60 + 10 * Points, Angles.x, 1, "Down shows more from above");
            Assert.Less(OffCentre(ship), 0.002f, "The ship stays in the middle");
            Assert.AreEqual(34, Distance, 0.01f);

            // Two fingers apart come closer and change nothing else.
            var turn = _camera.transform.localRotation;
            yield return Pinch(Free(), 0.08f, 0.16f, 8);
            yield return Resting(Bridge);
            Assert.AreEqual(17, Distance, 0.3f, "Twice as far apart, twice as close");
            Assert.Less(Turned(turn), 0.1f, "A pinch turned the view");
            Assert.Less(OffCentre(ship), 0.002f, "A pinch moved the ship");

            // Side by side they move it, and one of them left over does nothing.
            Touch(2, Free(), TouchPhase.Began);
            Touch(3, Free() + Vector2.right * 100, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(2, Free() + new Vector2(10, 5) * step, TouchPhase.Moved);
                Touch(3, Free() + Vector2.right * 100 + new Vector2(10, 5) * step, TouchPhase.Moved);
                yield return null;
            }
            Touch(3, Free() + new Vector2(200, 50), TouchPhase.Ended);
            yield return null;
            var seen = Seen(ship);
            Assert.That(seen.x * Screen.width, Is.InRange(65f, 101f), "To the right with the fingers");
            Assert.That(seen.y * Screen.height, Is.InRange(30f, 51f), "Up with the fingers");
            Touch(2, Free() + new Vector2(-200, 50), TouchPhase.Moved);
            yield return null;
            Touch(2, Free() + new Vector2(-200, 50), TouchPhase.Ended);
            yield return null;
            Assert.Less(Vector2.Distance(seen, Seen(ship)), 0.002f, "A finger left over moved the view");
            Assert.Less(Turned(turn), 0.1f, "A finger left over turned the view");

            // Two taps bring back the angle and the middle, and leave the zoom.
            yield return Wheel(Free(), -1);
            yield return Resting(Bridge);
            Assert.Less(Vector2.Distance(seen, Seen(ship)), 0.002f, "The wheel moved the ship on the screen");
            var scale = Bridge.ViewScale;
            yield return Tap(4, Free());
            yield return Wait(0.6f);
            Assert.Greater(Turned(opening), 5, "One tap");
            yield return Tap(4, Free());
            yield return Tap(4, Free());
            yield return Wait(0.5f);
            Assert.Less(Turned(opening), 0.1f, "Two taps");
            Assert.Less(OffCentre(ship), 0.002f);
            Assert.AreEqual(scale, Bridge.ViewScale, 1e-4f, "The zoom stays");

            // The mouse: left turns, right moves, Home brings all back.
            yield return MouseDrag(MouseButton.Left, new Vector2(-80, 0));
            Assert.AreEqual(360 - 40 * Points, Angles.y, 1);
            yield return MouseDrag(MouseButton.Right, new Vector2(-80, 0));
            Assert.AreEqual(-80, Seen(ship).x * Screen.width, 2);
            yield return TapKey(Key.Home);
            yield return Wait(0.5f);
            Assert.Less(Turned(opening), 0.1f, "Home");
            Assert.Less(OffCentre(ship), 0.002f);

            Assert.AreEqual((clock, place), (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle), "The world moved");
            Assert.AreEqual(0, _sounds);
            Assert.IsFalse(Manager.GetComponentData<CollectRequest>(ship).Pending);
        }

        [UnityTest]
        public IEnumerator TheAngleStaysForAnotherShipAndForNone()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Stroke(1, Free(), new Vector2(100, 0));
            yield return MouseDrag(MouseButton.Right, new Vector2(100, 0));
            var turn = _camera.transform.localRotation;
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));

            // Nobody to follow: the hands go on working.
            selection.SetSingleton(new ShipSelection { Ship = Entity.Null });
            yield return null;
            yield return null;
            Assert.Less(Turned(turn), 0.1f, "A jump without a ship");
            var yaw = Angles.y;
            yield return Stroke(1, Free(), new Vector2(100, 0));
            Assert.AreEqual(50 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1, "Turns without a ship");
            turn = _camera.transform.localRotation;

            var other = Copy(ship, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, 1));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return null;
            yield return Landed();
            yield return Wait(0.3f);
            Assert.Less(Turned(turn), 0.1f, "Another ship keeps the angle");
            Assert.Less(OffCentre(other), 0.01f, "Another ship is in the middle");
        }

        // The camera glides through the planet and must not be thrown over it.
        [UnityTest]
        public IEnumerator AShipAcrossThePlanetSeenFromCloseKeepsTheAngle()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Pinch(Free(), 0.08f, 0.3f, 8);
            yield return Resting(Bridge);
            Assert.Less(Distance, 12);
            var other = Copy(ship, Entity.Null);
            Manager.SetComponentData(other, new Orbiter(26, Manager.GetComponentData<Orbiter>(ship).CurrentAngle + Mathf.PI));
            using var selection = Manager.CreateEntityQuery(typeof(ShipSelection));
            selection.SetSingleton(new ShipSelection { Ship = other });
            yield return new WaitUntil(() => Bridge.Selected == other);
            yield return null;
            yield return Landed();
            yield return Wait(0.5f);
            Assert.AreEqual(60, Angles.x, 0.1f);
            Assert.Less(OffCentre(other), 0.01f);
        }

        [UnityTest]
        public IEnumerator FingersThatComeAndGoNeitherTurnNorJump()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("collect").enabledInHierarchy);
            IgnoreThreeFingers();
            Time.timeScale = 0;
            yield return null;
            var opening = _camera.transform.localRotation;
            var left = Free() + Vector2.left * 60;
            var right = Free() + Vector2.right * 60;
            Touch(2, left, TouchPhase.Began);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            yield return Slide(3, right, 60 * Vector2.right);
            yield return Resting(Bridge);
            var one = Distance;
            Assert.Less(one, 30, "Two fingers");

            // One goes: the other does nothing. One comes back: they pinch on from where they are.
            Touch(3, right + 60 * Vector2.right, TouchPhase.Ended);
            yield return null;
            yield return Slide(2, left, 80 * Vector2.up);
            yield return Slide(2, left + 80 * Vector2.up, 80 * Vector2.down);
            Touch(3, right, TouchPhase.Began);
            yield return null;
            yield return Resting(Bridge);
            Assert.AreEqual(one, Distance, 0.001f, "One left, and back to two");
            yield return Slide(3, right, 40 * Vector2.right);
            yield return Resting(Bridge);
            var two = Distance;
            Assert.AreEqual(one * 120 / 160, two, 0.05f * one, "Two again");

            // Three do nothing. Without the third, the two go on.
            var above = Free() + 120 * Vector2.up;
            Touch(4, above, TouchPhase.Began);
            yield return null;
            yield return Slide(4, above, 60 * Vector2.left);
            yield return Slide(3, right + 40 * Vector2.right, 40 * Vector2.left);
            Touch(4, above + 60 * Vector2.left, TouchPhase.Ended);
            yield return null;
            yield return Resting(Bridge);
            Assert.AreEqual(two, Distance, 0.001f, "Three");
            yield return Slide(3, right, 40 * Vector2.right);
            yield return Resting(Bridge);
            Assert.AreEqual(two * 120 / 160, Distance, 0.05f * two, "Two after three");
            Touch(2, left, TouchPhase.Ended);
            Touch(3, right + 40 * Vector2.right, TouchPhase.Ended);
            yield return null;
            Assert.Less(Turned(opening), 0.1f, "Something turned the view");

            // A finger on a button, joined by one in space.
            var three = Distance;
            var collect = Middle(_hud.Q("collect"));
            Touch(5, collect, TouchPhase.Began);
            yield return null;
            Touch(6, Free(), TouchPhase.Began);
            yield return null;
            yield return Slide(6, Free(), 80 * Vector2.up);
            Touch(5, collect, TouchPhase.Ended);
            yield return null;
            yield return Slide(6, Free() + 80 * Vector2.up, 80 * Vector2.right);
            Touch(6, Free() + new Vector2(80, 80), TouchPhase.Ended);
            yield return Resting(Bridge);
            Assert.Less(Distance, three, "They pinch");
            Assert.Less(Turned(opening), 0.1f, "The one left over turned the view");
            Assert.IsFalse(Manager.GetComponentData<CollectRequest>(ship).Pending, "Collect was pressed");
        }

        // The game hears nothing of the end of a touch or a press, as when it is out of focus just then.
        [UnityTest]
        public IEnumerator AnEndThatGetsLostLeavesNoFingerBehind()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            IgnoreThreeFingers();
            Time.timeScale = 0;
            yield return null;
            var held = Fingers();
            var module = Object.FindAnyObjectByType<InputSystemUIInputModule>();
            var click = module.leftClick;
            foreach (var count in new[] { 1, 2, 3 })
            {
                for (var finger = 0; finger < count; finger++)
                {
                    Touch(20 + finger, Free() + 50 * finger * Vector2.right, TouchPhase.Began);
                    yield return null;
                }
                yield return null;
                Assert.AreEqual(count, held.Count, "Fingers down");
                module.leftClick = null;
                for (var finger = 0; finger < count; finger++)
                {
                    Touch(20 + finger, Free() + 50 * finger * Vector2.right, TouchPhase.Ended);
                }
                yield return null;
                yield return null;
                Assert.AreEqual(0, held.Count, $"{count} lifted unheard");
                yield return Refresh(module, click);
                var yaw = Angles.y;
                yield return Stroke(1, Free(), new Vector2(100, 0));
                Assert.AreEqual(50 * Points, Mathf.DeltaAngle(yaw, Angles.y), 1, $"One finger turns after {count}");
            }

            // The mouse does not go on turning without its button.
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.up * 5 });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            Assert.AreEqual(1, held.Count, "The button down");
            module.leftClick = null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() });
            yield return null;
            yield return null;
            Assert.AreEqual(0, held.Count, "The button let go unheard");
            var turn = _camera.transform.localRotation;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.right * 80 });
            yield return null;
            yield return null;
            Assert.Less(Turned(turn), 0.1f, "The mouse alone turned the view");
            yield return Refresh(module, click);
        }

        // A swipe that a second finger joins from space is a pinch from then on, and the message goes back to its place.
        [UnityTest]
        public IEnumerator ASwipeOnAMessageBecomesAPinchWithASecondFinger()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var still = Distance;
            var from = Middle(line);
            var aside = from + 30 / Points * Vector2.left;
            Touch(1, from, TouchPhase.Began);
            yield return null;
            Touch(1, aside, TouchPhase.Moved);
            yield return null;
            yield return null;
            Assert.IsTrue(line.Held, "It follows the finger");
            Assert.Less(line.resolvedStyle.translate.x, -10);
            Assert.AreEqual(0, Fingers().Count, "Nothing for the view yet");
            Touch(2, Free(), TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.AreEqual((false, 2), (line.Held, Fingers().Count), "Both are for the view");
            yield return Slide(2, Free(), 60 / Points * Vector2.right);
            Touch(1, aside, TouchPhase.Ended);
            Touch(2, Free() + 60 / Points * Vector2.right, TouchPhase.Ended);
            yield return Wait(0.4f);
            yield return Settled();
            Assert.AreNotEqual(still, Distance, "It zooms");
            Assert.AreEqual((true, 0f), (line.Shown, line.resolvedStyle.translate.x), "Back in its place");
            Assert.AreEqual(0, Fingers().Count + Fingers("_others").Count, "All fingers are up");
        }

        [UnityTest]
        public IEnumerator ASwipeSendsAMessageAwayAndLeavesTheViewAlone()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var turn = _camera.transform.localRotation;
            yield return Stroke(1, Middle(line), 90 / Points * Vector2.left);
            Assert.IsFalse(line.Shown, "Sent away");
            Assert.Less(Turned(turn), 0.1f, "The swipe turned the view");
            Assert.AreEqual(0, Fingers().Count + Fingers("_others").Count, "The finger is up");
        }

        [UnityTest]
        public IEnumerator AMessageIsNotHeldByAFingerWhoseEndGotLost()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            PopUp line = null;
            yield return ShowMessage(shown => line = shown);
            var module = Object.FindAnyObjectByType<InputSystemUIInputModule>();
            var click = module.leftClick;
            var at = Middle(line);
            Touch(1, at, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.IsTrue(line.Held);
            module.leftClick = null;
            Touch(1, at, TouchPhase.Ended);
            for (var frame = 0; frame < 4; frame++)
            {
                yield return null;
            }
            Assert.AreEqual((false, true), (line.Held, line.Shown), "Its time goes on");
            yield return Refresh(module, click);
        }

        // Why the ship in view is stuck, in its place and there to stay.
        private IEnumerator ShowMessage(System.Action<PopUp> shown)
        {
            var ship = _tracker.TrackedEntity;
            var order = Manager.GetComponentData<Collector>(ship);
            order.Phase = CollectionPhase.NoFuelRoute;
            order.NextAction = double.MaxValue;
            Manager.SetComponentData(ship, order);
            // The open panel says it, so the message has to be asked for.
            var icon = _hud.Q<Button>("message-toggle");
            yield return SpaceJunkyardTests.AwaitChange(() => icon.worldBound.width > 0);
            SpaceJunkyardTests.Submit(icon);
            PopUp line = null;
            yield return SpaceJunkyardTests.AwaitChange(() =>
                (line = _hud.Q("messages").Query<PopUp>().Where(each => each.Shown).First()) != null);
            line.Kept = true;
            yield return Wait(0.6f);
            shown(line);
        }

        // As when a frame takes long. The button hears it, and the next finger in space must not start from there.
        [UnityTest]
        public IEnumerator ATapWithinOneFrameLeavesNoFingerBehind()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var toggle = Middle(_hud.Q("time-toggle"));
            Touch(1, toggle, TouchPhase.Began);
            Touch(1, toggle, TouchPhase.Ended);
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            var left = Fingers("_others").Count;
            var yaw = Angles.y;
            // In one move, as the first points of a slow one could still be a tap.
            var aside = Free() + 20 / Points * Vector2.right;
            Touch(1, Free(), TouchPhase.Began);
            yield return null;
            Touch(1, aside, TouchPhase.Moved);
            yield return null;
            Touch(1, aside, TouchPhase.Ended);
            yield return null;
            yield return Wait(0.2f);
            Assert.AreEqual(10, Mathf.DeltaAngle(yaw, Angles.y), 1, "20 points turn by 10 degrees");
            Assert.AreEqual(0, left, "The tap is over");
        }

        // One leaves its button in the same frame as the other moves far.
        [UnityTest]
        public IEnumerator AFingerThatJustLeftItsButtonMakesNoPinch()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var label = Middle(_hud.Q("ship-name"));
            var toggle = Middle(_hud.Q("time-toggle"));
            var still = Distance;
            Touch(1, label, TouchPhase.Began);
            yield return null;
            Touch(2, toggle, TouchPhase.Began);
            yield return null;
            yield return null;
            Touch(1, label + 40 * Vector2.up, TouchPhase.Moved);
            Touch(2, toggle, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Fingers().Count, "Neither is in space");
            Assert.AreEqual(1, Fingers("_others").Count, "One is left on the controls");
            Touch(1, label + 40 * Vector2.up, TouchPhase.Ended);
            yield return Settled();
            Assert.AreEqual(still, Distance, 0.001f, "One finger zoomed");
        }

        // One finger taps a button and another lands in space, both in one long frame.
        [UnityTest]
        public IEnumerator ATapBesideAFingerThatLandsLeavesOnlyThatOne()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var toggle = Middle(_hud.Q("time-toggle"));
            Touch(1, toggle, TouchPhase.Began);
            Touch(2, Free(), TouchPhase.Began);
            Touch(1, toggle, TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(1, Fingers().Count, "The one in space");
            Assert.AreEqual(0, Fingers("_others").Count, "The tap is over");
            Touch(2, Free(), TouchPhase.Ended);
            yield return null;
            yield return null;
            Assert.AreEqual(0, Fingers().Count, "All are up");
        }

        // Three fingers have no spread, and the two that are left must not take their distance for a pinch.
        [UnityTest]
        public IEnumerator TwoFingersLeftOfThreeStillPressButtons()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            IgnoreThreeFingers();
            yield return Tap(4, Middle(_hud.Q("time-toggle")));
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            yield return Settled();
            var still = Distance;
            var label = Middle(_hud.Q("ship-name"));
            var fastest = Middle(_hud.Q("speed-120"));
            var values = Middle(_hud.Q("ship-values"));
            Touch(1, label, TouchPhase.Began);
            yield return null;
            Touch(2, fastest, TouchPhase.Began);
            yield return null;
            Touch(3, values, TouchPhase.Began);
            yield return null;
            yield return null;
            Assert.AreEqual(3, Fingers("_others").Count, "Three fingers on the controls");
            Touch(3, values, TouchPhase.Ended);
            yield return null;
            Touch(1, label + Vector2.right, TouchPhase.Moved);
            yield return null;
            yield return null;
            Touch(2, fastest, TouchPhase.Ended);
            yield return null;
            Touch(1, label + Vector2.right, TouchPhase.Ended);
            yield return Settled();
            Assert.AreEqual(120, Clock().RequestedSpeed, "The button under the second finger");
            Assert.AreEqual(still, Distance, 0.001f, "No pinch");
        }

        // A panel that scrolls keeps the moves of its finger to itself, as a button does.
        [UnityTest]
        public IEnumerator AFingerOnAScrollingPanelStillPinches()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var values = _hud.Q<ScrollView>("ship-values");
            values.style.maxHeight = 30;
            yield return SpaceJunkyardTests.AwaitChange(() => values.verticalScroller.highValue > 0);
            yield return Tap(3, Middle(_hud.Q("time-toggle")));
            yield return SpaceJunkyardTests.AwaitChange(() => _hud.Q("speed-120").worldBound.width > 0);
            yield return Settled();
            var still = Distance;
            var rest = Middle(values);
            Touch(1, rest, TouchPhase.Began);
            yield return null;
            yield return Slide(1, rest, 30 * Vector2.up);
            Assert.Greater(values.scrollOffset.y, 0, "One finger scrolls");
            rest += 30 * Vector2.up;

            yield return Tap(2, Middle(_hud.Q("speed-20")));
            yield return SpaceJunkyardTests.AwaitChange(() => Clock().Speed == 20);
            Assert.AreEqual(still, Distance, 0.001f, "A finger that scrolled and a tap are no pinch");

            var fastest = Middle(_hud.Q("speed-120"));
            Touch(2, fastest, TouchPhase.Began);
            yield return null;
            yield return Slide(1, rest, 60 * Vector2.up);
            Touch(2, fastest, TouchPhase.Ended);
            yield return null;
            Touch(1, rest + 60 * Vector2.up, TouchPhase.Ended);
            yield return Settled();
            Assert.AreNotEqual(still, Distance, "The finger on the panel makes a pinch");
            Assert.AreEqual(20, Clock().RequestedSpeed, "The pinch pressed 120x");
            Assert.AreEqual(0, Fingers("_others").Count + Fingers().Count, "All fingers are up");
        }

        // At 120x around the planet, seen from the side.
        [UnityTest]
        public IEnumerator ThePlanetNeverHidesTheShipInFlight()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            yield return Landed();
            var ship = _tracker.TrackedEntity;
            yield return Stroke(1, Free(), new Vector2(0, 100 / Points));
            Assert.Less(Angles.x, 50, "Lower");
            Bridge.RequestSpeed(120);
            var end = Time.realtimeSinceStartup + 10;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                Assert.Greater(Bridge.PlanetRadius, 0);
                var from = (Vector3)Manager.GetComponentData<LocalToWorld>(ship).Position;
                var eye = _camera.transform.position - from;
                var planet = Bridge.PlanetFromShip;
                var gap = Vector3.Distance(planet, eye * Mathf.Clamp01(Vector3.Dot(planet, eye) / eye.sqrMagnitude));
                Assert.Greater(gap, 1.03f * Bridge.PlanetRadius, "The planet is in the way");
            }
        }

        [UnityTest]
        public IEnumerator TurningLeavesNothingForTheGarbageCollector()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var flight = (FlightCamera)typeof(SalvageHud).GetField("_flight", Hidden)
                .GetValue(Object.FindAnyObjectByType<SalvageHud>());
            var update = (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), flight,
                typeof(FlightCamera).GetMethod("Update", Hidden));
            var look = flight.Look;
            void Turn()
            {
                look.Hold();
                look.Turn(new Vector2(3, -1));
                look.Move(new Vector2(0.01f, 0));
                look.LetGo();
                update();
            }
            Turn();
            var before = System.GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 200; frame++)
            {
                Turn();
            }
            Assert.AreEqual(before, System.GC.GetAllocatedBytesForCurrentThread());
        }

        // Three fingers open the cheats, which a player's game does not have.
        private static void IgnoreThreeFingers()
        {
            var input = GameCheats.Menu.GetType().GetField("_input", Hidden).GetValue(GameCheats.Menu);
            var disconnect = input.GetType().GetField("_disconnect", Hidden);
            ((System.Action)disconnect.GetValue(input))();
            disconnect.SetValue(input, (System.Action)(() => { }));
        }

        // Those that the view counts, in space or on the controls.
        private static ICollection Fingers(string which = "_fingers")
        {
            var flight = typeof(SalvageHud).GetField("_flight", Hidden).GetValue(Object.FindAnyObjectByType<SalvageHud>());
            var hands = typeof(FlightCamera).GetField("_hands", Hidden).GetValue(flight);
            return (ICollection)typeof(FlightHands).GetField(which, Hidden).GetValue(hands);
        }

        // Hears clicks again, and forgets the pointers it still takes for pressed.
        private static IEnumerator Refresh(InputSystemUIInputModule module, InputActionReference click)
        {
            module.leftClick = click;
            module.enabled = false;
            yield return null;
            module.enabled = true;
            yield return null;
            yield return null;
        }

        private float Turned(Quaternion from)
        {
            return Quaternion.Angle(from, _camera.transform.localRotation);
        }

        // From the middle of the screen, as shares of it.
        private Vector2 Seen(Entity ship)
        {
            return (Vector2)_camera.WorldToViewportPoint(Manager.GetComponentData<LocalToWorld>(ship).Position) - new Vector2(0.5f, 0.5f);
        }

        private float OffCentre(Entity ship)
        {
            return Seen(ship).magnitude;
        }

        private static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
        }

        private IEnumerator Stroke(int finger, Vector2 from, Vector2 by)
        {
            Touch(finger, from, TouchPhase.Began);
            yield return null;
            for (var step = 1; step <= 10; step++)
            {
                Touch(finger, from + by * step / 10, TouchPhase.Moved);
                yield return null;
            }
            Touch(finger, from + by, TouchPhase.Ended);
            yield return null;
            yield return Wait(0.2f);
        }

        // A finger that is down already, and stays down.
        private IEnumerator Slide(int finger, Vector2 from, Vector2 by)
        {
            for (var step = 1; step <= 10; step++)
            {
                Touch(finger, from + by * step / 10, TouchPhase.Moved);
                yield return null;
            }
        }

        private IEnumerator MouseDrag(MouseButton button, Vector2 by)
        {
            // After touches the pointer is a new one, which knows its place only once it has moved.
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + Vector2.up * 5 });
            yield return null;
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() });
            yield return null;
            for (var step = 0; step <= 10; step++)
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + by * step / 10 }.WithButton(button));
                yield return null;
            }
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = Free() + by });
            yield return null;
            yield return Wait(0.2f);
        }
    }
}
