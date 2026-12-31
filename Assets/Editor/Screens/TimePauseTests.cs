using System.Collections;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // Space stops the world and lets it go on. Orders, the view and the controls work meanwhile.
    public partial class FlightViewTests
    {
        [UnityTest]
        public IEnumerator SpaceStopsTheTimeAndNeverPressesAButton()
        {
            yield return new EnterPlayMode();
            yield return Fly();
            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            var ship = _tracker.TrackedEntity;
            var collect = _hud.Q<Button>("collect");
            var badge = _hud.Q("time-stopped");
            var sign = _hud.Q<TimeSign>("time-sign");
            yield return TapKey(Key.Digit2);
            yield return SpaceJunkyardTests.AwaitChange(() => Clock().Speed == 20);
            Assert.AreEqual((2, "20×", DisplayStyle.None), (sign.Triangles, _hud.Q("time-toggle").Q<Label>(className: "fold-value").text, badge.resolvedStyle.display));

            // The button that was used last still has the focus.
            collect.Focus();
            GameSound.Played += Count;
            _sounds = 0;
            InputSystem.QueueStateEvent(_keys, new KeyboardState(Key.Space));
            yield return SpaceJunkyardTests.AwaitChange(() => Clock().Paused);
            // A key of the test's keyboard reaches no button by itself, so this is what the panel would send for it. Without
            // the key the same Submit gives the order below. Only inside a frame of the game is the key down: the editor
            // has a state of its own for its keys.
            var held = false;
            void PressCollect()
            {
                bridge.Updated -= PressCollect;
                held = Keyboard.current.spaceKey.isPressed;
                SpaceJunkyardTests.Submit(collect);
                using var press = KeyDownEvent.GetPooled(' ', KeyCode.Space, EventModifiers.None);
                press.target = collect;
                collect.SendEvent(press);
            }
            bridge.Updated += PressCollect;
            yield return SpaceJunkyardTests.AwaitChange(() => held);
            for (var i = 0; i < 3; i++)
            {
                yield return null;
                Assert.AreEqual((false, CollectionPhase.Idle), (Manager.GetComponentData<CollectRequest>(ship).Pending, Manager.GetComponentData<Collector>(ship).Phase),
                    "Space pressed Collect");
            }
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            yield return null;
            yield return null;
            Assert.IsTrue(Clock().Paused);
            Assert.AreEqual(DisplayStyle.None, _hud.Q(className: "station-list").resolvedStyle.display, "Space opened its list");
            Assert.AreEqual(1, _sounds, "One key, one sound");
            Assert.AreEqual((0, "", DisplayStyle.Flex), (sign.Triangles, _hud.Q("time-toggle").Q<Label>(className: "fold-value").text, badge.resolvedStyle.display));
            Assert.IsTrue(_hud.Q("speed-20").ClassListContains("next") && _hud.Q("pause").ClassListContains("chosen"), "What it goes on with");

            // While the yard is open the keys belong to it, and the time stays as it was left.
            var bay = Manager.CreateEntity();
            Manager.AddComponentData(bay, new RefitBay { Ship = ship });
            yield return null;
            yield return null;
            yield return TapKey(Key.Space);
            yield return TapKey(Key.Digit1);
            Assert.AreEqual((true, 20), (Clock().Paused, Clock().RequestedSpeed), "A key in the yard");
            Manager.DestroyEntity(bay);
            yield return null;
            yield return null;
            Assert.AreEqual((true, 20), (Clock().Paused, Clock().RequestedSpeed), "Back from the yard");

            // Nothing moves, not even a flame, but the ship takes an order and shows its way.
            var (time, place) = (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle);
            // Open wings put a flame out at once, so this one burns on a ship without any.
            var battery = Manager.GetComponentData<ShipEnergy>(ship);
            Manager.SetComponentData(ship, new ShipEnergy(180, 2, 1, 0));
            var flame = Manager.GetComponentData<EngineExhaust>(ship);
            flame.Remaining = flame.Duration / 2;
            Manager.SetComponentData(ship, flame);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            Assert.AreEqual(flame.Remaining, Manager.GetComponentData<EngineExhaust>(ship).Remaining, "The flame goes on");
            Manager.SetComponentData(ship, battery);
            SpaceJunkyardTests.Order(_hud, "collect");
            yield return SpaceJunkyardTests.AwaitChange(() => Manager.GetComponentData<Collector>(ship).Target != Entity.Null);
            var left = Manager.GetComponentData<OrbitTransfer>(ship).Remaining;
            var end = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
            }
            Assert.AreEqual((time, place), (Clock().ElapsedTime, Manager.GetComponentData<Orbiter>(ship).CurrentAngle));
            Assert.AreEqual(left, Manager.GetComponentData<OrbitTransfer>(ship).Remaining);
            Assert.IsFalse(bridge.Running || bridge.Burning, "The engines are heard");
            var distance = Distance;
            InputSystem.QueueStateEvent(_keys, new KeyboardState(Key.Minus));
            yield return SpaceJunkyardTests.AwaitChange(() => Distance > distance);
            InputSystem.QueueStateEvent(_keys, new KeyboardState());

            yield return TapKey(Key.Space);
            Assert.AreEqual((false, 20), (Clock().Paused, Clock().Speed), "On at the same speed");
            yield return SpaceJunkyardTests.AwaitChange(() => Manager.GetComponentData<OrbitTransfer>(ship).Remaining < left);

            // Any speed ends the pause too.
            SpaceJunkyardTests.Submit(_hud.Q<Button>("pause"));
            yield return SpaceJunkyardTests.AwaitChange(() => bridge.Paused);
            SpaceJunkyardTests.Submit(_hud.Q<Button>("speed-1"));
            yield return SpaceJunkyardTests.AwaitChange(() => !bridge.Paused && bridge.Speed == 1);
            Assert.IsTrue(_hud.Q("speed-1").ClassListContains("chosen") && !_hud.Q("pause").ClassListContains("chosen"));
        }

        private IEnumerator TapKey(Key key)
        {
            InputSystem.QueueStateEvent(_keys, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(_keys, new KeyboardState());
            yield return null;
            yield return null;
        }
    }
}
