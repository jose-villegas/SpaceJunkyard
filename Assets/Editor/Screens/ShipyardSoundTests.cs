using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using Shared.Sound;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests.Screens
{
    public partial class ShipyardTests
    {
        private const string EffectsVolume = "SpaceJunkyard.Volume.Effects";
        private const string AmbienceVolume = "SpaceJunkyard.Volume.Ambience";
        private const string ChosenLanguage = "SpaceJunkyard.Language";

        private List<(string Name, float Time)> _heard;
        private AudioSource _space;
        private int _position;
        private long _played;
        // What the person at this machine has chosen, while a test uses settings of its own.
        private readonly Stack<(float? Effects, float? Ambience, string Language)> _own = new();

        [Test]
        public void EverySoundHasAClipThatSuitsPhones()
        {
            var book = Resources.Load<SoundBook>("GameSounds");
            Assert.IsNotNull(book);
            foreach (var field in typeof(SoundBook).GetFields())
            {
                var sound = (Sound)field.GetValue(book);
                Assert.IsNotNull(sound.Clip, field.Name);
                Assert.AreEqual(field.Name, sound.Clip.name);
                Assert.AreEqual(1, sound.Clip.channels, field.Name);
                Assert.IsTrue(sound.Clip.preloadAudioData, field.Name);
                Assert.IsFalse(sound.Clip.loadInBackground, $"{field.Name}: a late one-shot is dropped");
                Assert.AreEqual(field.Name is "Burn" or "Ambience", sound.Loop, field.Name);
                Assert.AreEqual(field.Name == "Ambience" ? GameSound.Ambience : "", sound.Group, field.Name);
                Assert.That(sound.Volume, NUnit.Framework.Is.InRange(0.1f, 1f), field.Name);
            }
            foreach (var scene in new[] { SceneNames.Launcher, SceneNames.Shipyard, SceneNames.SampleScene })
            {
                StringAssert.DoesNotContain("AudioListener:", System.IO.File.ReadAllText($"Assets/Scenes/{scene}.unity"), scene);
            }
        }

        [UnityTest]
        public IEnumerator YardPressesAndPartsEachMakeOneSound()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return EnterYard();
            yield return Hear("opening the yard");

            Tap("drive.booster");
            yield return Hear("a tray card", "Place");
            foreach (var button in new[] { "offset", "turn", "place", "undo", "open", "design-mochi", "reset", "ask-cancel", "save" })
            {
                Press(button);
                yield return Hear($"{button} by keyboard", "Tap");
            }
            Tap("offset");
            yield return Hear("a finger", "Tap");
            Click("place");
            yield return Hear("the mouse", "Tap");
            Assert.IsFalse(_root.Q("remove").enabledSelf);
            Tap("remove");
            Click("remove");
            SpaceJunkyardTests.Submit(_root.Q<Button>("remove"));
            yield return Hear("a finger and the mouse on a grey button", "Refuse", "Refuse");
            Touch(0, _root.Q("offset").worldBound.center, TouchPhase.Began);
            Touch(0, At(Vector3.zero), TouchPhase.Moved);
            Touch(0, At(Vector3.zero), TouchPhase.Ended);
            yield return Hear("a finger that slides off");

            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Set.Find("ja"));
            yield return null;
            text.Use(text.Source);
            yield return Hear("a language change");

            Tap("hold.large");
            yield return Hear("a part that fits", "Place");
            yield return FillYard(ShipBlueprint.MaxParts);
            Tap("hold.large");
            yield return Hear("a part too many", "Refuse");
            yield return Settle();
            Press("launch");
            yield return Hear("a launch over budget", "Refuse");
            Press("undo");
            yield return Hear("undo", "Tap");
            System.IO.File.WriteAllText(_yard.DraftPath, "not a design");
            // Another program holds it.
            using (new System.IO.FileStream(_yard.DraftPath, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None))
            {
                Press("open");
                yield return Hear("the list of designs", "Tap");
                Tap("design-saved");
                yield return Hear("a design that does not read", "Refuse");
                Press("designs-close");
                yield return Hear("the way out", "Tap");
            }
            Press("save");
            yield return Hear("the name of a first save", "Tap");
            Press("name-save");
            yield return Hear("a save over what does not read", "Tap");

            Press("reset");
            yield return Hear("reset", "Tap");
            yield return Seconds(Question.SettleSeconds);
            Press("ask-yes");
            yield return Hear("its answer", "Tap");
            var spot = new Vector3(0.4f, -0.13f, -1.8f);
            var card = _root.Q("drive.booster").worldBound.center;
            Touch(0, card, TouchPhase.Began);
            Touch(0, At(Vector3.zero), TouchPhase.Moved);
            yield return Hear("pulling a part out", "Pick");
            Touch(0, At(spot), TouchPhase.Moved);
            yield return Hear("carrying it");
            Touch(0, At(spot), TouchPhase.Ended);
            yield return Hear("letting it go", "Place");
            Tap(At(spot));
            yield return Hear("the first tap on the one just placed", "Pick");
            Tap(At(spot));
            yield return Hear("a tap on the chosen one");
            Touch(0, At(spot), TouchPhase.Began);
            Touch(0, At(spot), TouchPhase.Ended);
            yield return Hear("selecting it", "Pick");
            Press("blend");
            yield return Hear("its join", "Tap");
            Press("remove");
            yield return Hear("Remove", "Remove");
            Press("undo");
            yield return Hear("undo", "Tap");
            Touch(0, At(spot), TouchPhase.Began);
            yield return Hear("taking it", "Pick");
            Touch(0, card, TouchPhase.Moved);
            Touch(0, card, TouchPhase.Ended);
            yield return Hear("putting it back", "Remove");

            LoadMochi();
            yield return Settle();
            yield return Hear("Mochi from the list", "Tap", "Tap");
            Press("launch");
            yield return EnterFlight();
            yield return Hear("a launch and a new flight", "Launch");
        }

        [UnityTest]
        public IEnumerator AmbienceCarriesOnThroughEverySceneAndARefit()
        {
            yield return new EnterPlayMode();
            UseDefaultSettings();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return null;
            yield return Within(5, () => Source("Ambience") != null);
            _space = Source("Ambience");
            _position = _space.timeSamples;
            var started = Time.realtimeSinceStartup;
            EditorApplication.update += CheckSpace;
            try
            {
                yield return Within(6, () => _space.volume > 0.1f);
                yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
                yield return MoorMochi();
                _heard.Clear();
                yield return OpenBay();
                yield return Within(1, () => Source("Burn") == null);
                yield return Hear("opening the bay", "Tap");
                Tap("tank.standard");
                yield return Hear("a tank", "Place");
                yield return Settle();
                Press("launch");
                yield return LeaveBay();
                yield return Hear("a paid refit, with nothing new on the way back", "Refit");
                yield return OpenBay();
                Press("cancel");
                yield return LeaveBay();
                yield return Hear("a look around", "Tap", "Tap");
                yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
                yield return null;
                yield return Hear("back in the launcher");
            }
            finally
            {
                EditorApplication.update -= CheckSpace;
            }
            var seconds = (float)_played / _space.clip.frequency;
            Debug.Log($"The ambience played {seconds:F1} s in {Time.realtimeSinceStartup - started:F1} s without a restart.");
            Assert.AreSame(_space, Source("Ambience"));
        }

        [UnityTest]
        public IEnumerator EachFlightEventIsHeardOnceAtAnySpeed(
            [ValueSource(typeof(GameDynamics), nameof(GameDynamics.Speeds))] int speed)
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            var ship = Ship(World);
            yield return Hear("a ship that was already there");
            PressFlight($"speed-{speed}");
            yield return Hear("a speed button", "Tap");
            // Keep the rest of the world from adding events of its own.
            var energy = World.GetComponentData<ShipEnergy>(ship);
            energy.ChargeRate = energy.DrainRate = 0;
            energy.Remaining = energy.Capacity / 2;
            World.SetComponentData(ship, energy);
            yield return Hear("half a battery");

            yield return SetCells(ship, 1);
            yield return Hear("one cell", "Cell");
            yield return SetCells(ship, 12);
            yield return Hear("eleven cells in one step", "Cell");
            yield return SetCells(ship, 0);
            yield return Hear("an empty hold");
            var order = World.GetComponentData<Collector>(ship);
            order.LastSale.Number++;
            order.LastSale.Paid = 120;
            World.SetComponentData(ship, order);
            yield return Hear("a sale", "Sale");

            // At 1x a refill takes a while, at 120x the tank jumps within one step.
            SetFuel(ship, 0.3);
            yield return Hear("an emptier tank");
            if (speed == 1)
            {
                SetPhase(ship, CollectionPhase.Refueling);
                for (var level = 0.3; level < 1; level += 0.02)
                {
                    SetFuel(ship, level);
                    yield return null;
                }
                SetPhase(ship, CollectionPhase.Idle);
            }
            SetFuel(ship, 1);
            yield return Hear("a refill", "Refuel");

            yield return SetCharge(ship, 0.1);
            yield return SetCharge(ship, 0);
            yield return Hear("a long shadow at rest");
            yield return SetCharge(ship, 0.9);
            Work(ship);
            yield return SetCharge(ship, 0.19);
            yield return SetCharge(ship, 0.25);
            yield return SetCharge(ship, 0.19);
            yield return Hear("a low battery that wavers", "BatteryLow");
            yield return SetCharge(ship, 0);
            yield return Hear("an empty battery", "BatteryEmpty");
            yield return SetCharge(ship, 0.5);
            yield return Hear("a battery that recovers");
            SetPhase(ship, CollectionPhase.Idle);

            // Another ship brings its own state along. That is no news either.
            using var query = World.CreateEntityQuery(typeof(ShipSelection));
            var other = AddShip(ship);
            order = World.GetComponentData<Collector>(other);
            order.LastSale.Number += 5;
            World.SetComponentData(other, order);
            query.SetSingleton(new ShipSelection { Ship = other });
            yield return Hear("another ship");
            query.SetSingleton(default(ShipSelection));
            yield return Hear("no ship");
            query.SetSingleton(new ShipSelection { Ship = ship });
            yield return Hear("the first ship again");

            var bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            using var sounds = new FlightSounds(bridge);
            sounds.Follow();
            sounds.Follow();
            Assert.That(() => sounds.Follow(), Is.Not.AllocatingGCMemory());
        }

        [UnityTest]
        public IEnumerator BurnLoopEndsWithTheBurnPowerPauseAndScene()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            var ship = Ship(World);
            OrderFlight("collect");
            PressFlight("speed-120");
            yield return TestClock.Trip(120, () => Burning(ship, 60));
            PressFlight("speed-20");
            yield return TestClock.Trip(120, () => Burning(ship, 12));
            PressFlight("speed-1");
            yield return TestClock.Trip(30, () => World.GetComponentData<OrbitTransfer>(ship).Burning);
            Time.timeScale = 0.05f;
            yield return Within(5, () => Source("Burn") != null);
            var engine = Source("Burn");
            yield return null;
            Assert.AreSame(engine, Source("Burn"), "One loop for the whole burn");

            Time.timeScale = 0;
            yield return Within(3, () => Source("Burn") == null);
            Time.timeScale = 0.05f;
            yield return Within(3, () => Source("Burn") != null);
            // The player's own pause, in the middle of the burn.
            PressFlight("pause");
            yield return Within(3, () => Source("Burn") == null);
            Assert.IsTrue(World.GetComponentData<OrbitTransfer>(ship).Burning, "The burn waits");
            PressFlight("speed-1");
            yield return Within(3, () => Source("Burn") != null);
            // Braking may take the last of the battery. It is still a burn.
            engine = Source("Burn");
            yield return SetCharge(ship, 0);
            var end = Time.realtimeSinceStartup + 1;
            while (Time.realtimeSinceStartup < end)
            {
                Assert.AreSame(engine, Source("Burn"), "Heard with an empty battery");
                yield return null;
            }
            yield return SetCharge(ship, 0.9);
            var hud = GameObject.Find("Commands").GetComponent<SalvageHud>();
            hud.enabled = false;
            yield return Within(3, () => Source("Burn") == null);
            hud.enabled = true;
            yield return Within(3, () => Source("Burn") != null);
            Assert.IsTrue(World.GetComponentData<OrbitTransfer>(ship).Burning, "It was the same burn all along");
            Time.timeScale = 1;
            yield return TestClock.Trip(30, () => !World.GetComponentData<OrbitTransfer>(ship).Burning);
            yield return Within(5, () => Source("Burn") == null);

            PressFlight("speed-120");
            yield return Within(60, () => Source("Burn") != null);
            yield return SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return Within(3, () => Source("Burn") == null);
            _heard.Clear();
            yield return Hear("the launcher");
        }

        // One step is so long that the ship brakes and arrives within it. After it the battery is empty and no flame is left.
        [UnityTest]
        public IEnumerator BrakingOnTheLastOfTheBatteryIsHeard()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            var ship = Ship(World);
            HoldBattery(ship);
            OrderFlight("collect");
            yield return FlyBetweenBurns(ship);
            // The burn takes 8 s. A step is at most 40 s long at 120x and 7 s at 20x, so neither can skip its goal.
            PressFlight("speed-120");
            yield return TestClock.Trip(30, () => World.GetComponentData<OrbitTransfer>(ship).UntilBurn < 120);
            PressFlight("speed-20");
            yield return TestClock.Trip(30, () => World.GetComponentData<OrbitTransfer>(ship).UntilBurn is > 10 and < 25);
            PressFlight("speed-1");
            yield return Within(5, () => Source("Burn") == null && Clock(World).ValueRO.Speed == 1);
            Assert.Greater(World.GetComponentData<OrbitTransfer>(ship).UntilBurn, 0, "It has not braked yet");
            var battery = World.GetComponentData<ShipEnergy>(ship);
            Assert.AreEqual(battery.Ignition, battery.Kept);
            battery.Remaining = battery.Kept;
            World.SetComponentData(ship, battery);
            _heard.Clear();
            Time.captureDeltaTime = 0.3f;
            try
            {
                PressFlight("speed-120");
                yield return Within(10, () =>
                {
                    var flight = World.GetComponentData<OrbitTransfer>(ship);
                    Assert.IsFalse(flight.Burning, "Within one step");
                    return flight.Remaining == 0;
                });
            }
            finally
            {
                Time.captureDeltaTime = 0;
            }
            Assert.AreEqual(0, World.GetComponentData<ShipEnergy>(ship).Remaining, "Braking took the last");
            yield return null;
            Assert.AreEqual(1, Count("Burn"), "Heard");
        }

        [UnityTest]
        public IEnumerator FastTripsNeverRattle()
        {
            yield return new EnterPlayMode();
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            // In real time on purpose, see TestClockTests.
            yield return CollectPocket(realTime: true);
            OrderFlight("sell");
            var ship = Ship(World);
            yield return Within(120, () => Sales(ship) == 1);
            yield return Within(5, () => Source("Burn") == null);
            Debug.Log("Heard at 120x: " + string.Join(", ", _heard.Select(sound => $"{sound.Name} {sound.Time - _heard[0].Time:F2}")));
            Assert.AreEqual(1, Count("Sale"));
            Assert.That(Count("Cell"), NUnit.Framework.Is.InRange(1, 4));
            Assert.That(Count("Burn"), NUnit.Framework.Is.InRange(2, 8));
            Assert.LessOrEqual(Count("BatteryLow"), 1 + (int)((_heard[^1].Time - _heard[0].Time) / 30));
            foreach (var (_, time) in _heard)
            {
                // Without the taps, which are the player's own.
                Assert.LessOrEqual(_heard.Count(sound => sound.Name != "Tap" && sound.Time >= time && sound.Time < time + 1), 6, "In one second");
            }
        }

        [UnityTest]
        public IEnumerator SettingsKeepBothVolumesInEveryLanguage()
        {
            yield return new EnterPlayMode();
            UseDefaultSettings();
            Listen();
            yield return OpenSettings();
            yield return Hear("Settings", "Tap");
            Assert.AreEqual(1, Loud("effects"), 0.001f);
            Assert.AreEqual(1, Loud("ambience"), 0.001f);
            yield return Within(6, () => Source("Ambience") != null && Source("Ambience").volume > 0.2f);

            // At the end already.
            Press("effects-more");
            yield return Hear("no louder", "Refuse");
            Assert.AreEqual(1, Loud("effects"), 0.001f);
            foreach (var volume in new[] { "effects", "ambience" })
            {
                var area = _root.Q(volume + "-less").worldBound;
                // To the nearest pixel.
                Assert.GreaterOrEqual(Mathf.Min(area.width, area.height), 44 - 0.5f / _root.scaledPixelsPerPoint);
                Touch(0, area.center, TouchPhase.Began);
                Touch(0, area.center, TouchPhase.Ended);
                Assert.AreEqual(0.8f, Loud(volume), 0.001f, volume);
                yield return Hear(volume, "Tap");
            }
            for (var i = 0; i < 4; i++)
            {
                Press("ambience-less");
            }
            Press("effects-less");
            _heard.Clear();
            Press("effects-less");
            yield return Hear("a quieter tap", "Tap");
            Assert.AreEqual(0, Loud("ambience"), "Nothing, not nearly");
            yield return Within(2, () => Bar(_root, "ambience") == 0 && Mathf.Abs(Bar(_root, "effects") - 0.4f) < 0.001f);
            Assert.IsTrue(_root.Q("ambience-less").ClassListContains(ButtonRole.Refused));
            Assert.IsFalse(_root.Q("ambience-more").ClassListContains(ButtonRole.Refused));
            Assert.AreEqual(0, Source("Ambience").volume);
            Assert.IsTrue(Source("Ambience").isPlaying, "Silent, but ready to come back");
            Assert.IsFalse(Preferences.Store.Has(EffectsVolume) || Preferences.Store.Has(AmbienceVolume), "Not at every step");
            var launcher = GameObject.Find("Launcher");
            launcher.SendMessage("OnApplicationPause", true, SendMessageOptions.DontRequireReceiver);
            Assert.AreEqual(0.4f, Preferences.Store.GetFloat(EffectsVolume, 1), 0.001f, "The app may never come back");
            Assert.AreEqual(0, Preferences.Store.GetFloat(AmbienceVolume, 1));
            Press("effects-more");
            yield return Hear("a little louder", "Tap");
            Assert.AreEqual(0.4f, Preferences.Store.GetFloat(EffectsVolume, 0), 0.001f);
            launcher.SetActive(false);
            Assert.AreEqual(0.6f, Preferences.Store.GetFloat(EffectsVolume, 0), 0.001f, "Quitting or leaving the scene");
            yield return OpenSettings();
            yield return Hear("Settings after that", "Tap");
            Press("effects-less");
            yield return Hear("and back", "Tap");

            var text = (Localizer)LocalizerHost.Current;
            foreach (var each in text.Set.All)
            {
                text.Use(each);
                yield return null;
                yield return null;
                foreach (var part in new[] { "header", "volumes", "languages" })
                {
                    CheckFit(_root.Q(part), each.Code);
                }
                Assert.AreEqual(text.Get("menu.effects"), _root.Q<Label>("effects-label").text);
                Assert.AreEqual(text.Get("menu.ambience"), _root.Q<Label>("ambience-label").text);
                Assert.GreaterOrEqual(_root.Q("language-choice").worldBound.height, 44, each.Code);
            }
            text.Use(text.Source);
            yield return Hear("nineteen languages");
            Press("language-choice");
            yield return Hear("the languages", "Tap");
            Press("fi");
            yield return Hear("a language", "Tap");
            Assert.AreEqual(DisplayStyle.None, _root.Q("language-popup").resolvedStyle.display, "A pick closes the languages");
            Press("back");
            yield return Hear("Back", "Tap");
            Assert.AreEqual(0.4f, Preferences.Store.GetFloat(EffectsVolume, 0), 0.001f, "Back saves");
            // Between two steps, as the slider of older games left it.
            Preferences.Store.SetFloat(EffectsVolume, 0.3f);

            // As after a restart: a new player that reads what was saved.
            GameSound.Use(GameSound.Book);
            Assert.AreEqual(0.3f, GameSound.Player.GetVolume(GameSound.Effects), 0.001f);
            yield return OpenSettings();
            Assert.AreEqual(0.3f, Loud("effects"), 0.001f);
            Assert.AreEqual((0.3f, 0f), (Bar(_root, "effects"), Bar(_root, "ambience")), "Shown at once");
            Assert.AreEqual(0, Loud("ambience"), 0.001f);
            yield return Hear("Settings again", "Tap");
            Press("effects-more");
            Assert.AreEqual(0.4f, Loud("effects"), 0.001f, "The next step up");
            Press("effects-less");
            Press("effects-less");
            Assert.AreEqual(0, Loud("effects"));
            Press("back");
            Press("play");
            var play = _root.Q<Button>("play");
            yield return null;
            _heard.Clear();
            if (play.panel != null)
            {
                SpaceJunkyardTests.Submit(play);
            }
            yield return EnterYard();
            yield return Hear("a second Play");
            LoadMochi();
            yield return Hear("the yard at zero volume", "Tap", "Tap");
        }

        // As it is heard, from 0 to 1.
        private static float Loud(string volume)
        {
            return GameSound.Player.GetVolume(volume == "effects" ? GameSound.Effects : GameSound.Ambience);
        }

        [UnityTest]
        public IEnumerator MissingClipsLeaveTheGameSilentAndWhole()
        {
            yield return new EnterPlayMode();
            GameSound.Use(null);
            Listen();
            yield return SceneManager.LoadSceneAsync(SceneNames.Shipyard);
            yield return EnterYard();
            Press("launch");
            Tap("drive.booster");
            Press("remove");
            LoadMochi();
            yield return Settle();
            Press("launch");
            yield return EnterFlight();
            yield return CollectPocket();
            OrderFlight("sell");
            yield return AwaitBerth();
            Assert.Greater(Cash(World), 200);
            Assert.IsEmpty(_heard);
            Assert.IsNull(Source("Ambience"));
        }

        private void UseDefaultSettings()
        {
            _own.Push((Saved(EffectsVolume), Saved(AmbienceVolume),
                Preferences.Store.Has(ChosenLanguage) ? Preferences.Store.GetString(ChosenLanguage, "") : null));
            Preferences.Store.Delete(EffectsVolume);
            Preferences.Store.Delete(AmbienceVolume);
            GameSound.Use(GameSound.Book);
        }

        private void RestoreSettings()
        {
            var own = _own.Pop();
            Restore(EffectsVolume, own.Effects);
            Restore(AmbienceVolume, own.Ambience);
            Preferences.Store.Delete(ChosenLanguage);
            if (own.Language != null)
            {
                Preferences.Store.SetString(ChosenLanguage, own.Language);
            }
            Preferences.Store.Save();
        }

        private static float? Saved(string key)
        {
            return Preferences.Store.Has(key) ? Preferences.Store.GetFloat(key, 0) : null;
        }

        private static void Restore(string key, float? value)
        {
            Preferences.Store.Delete(key);
            if (value != null)
            {
                Preferences.Store.SetFloat(key, value.Value);
            }
        }

        private void Listen()
        {
            _heard = new List<(string, float)>();
            GameSound.Played += sound => _heard.Add((sound.Clip.name, Time.realtimeSinceStartup));
        }

        // Long enough for anything late to show up, and for the spacing of most sounds.
        private IEnumerator Hear(string moment, params string[] expected)
        {
            var until = Time.realtimeSinceStartup + 0.2f;
            for (var frame = 0; frame < 8 || Time.realtimeSinceStartup < until; frame++)
            {
                yield return null;
            }
            Assert.AreEqual(string.Join(", ", expected), string.Join(", ", _heard.Select(sound => sound.Name)), moment);
            _heard.Clear();
        }

        private int Count(string clip)
        {
            return _heard.Count(sound => sound.Name == clip);
        }

        private static AudioSource Source(string clip)
        {
            return UnityEngine.Object.FindObjectsByType<AudioSource>()
                .SingleOrDefault(source => source.clip != null && source.clip.name == clip);
        }

        // Every editor tick, scene changes included.
        private void CheckSpace()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // A failed test never reaches its own clean-up.
                EditorApplication.update -= CheckSpace;
                return;
            }
            Assert.AreEqual(1, Listeners());
            Assert.IsTrue(_space != null && _space.clip != null && _space.clip.name == "Ambience", "Lost its voice");
            var position = _space.timeSamples;
            var step = position - _position;
            if (step < 0)
            {
                // Only the end of the clip leads back to its start.
                Assert.Greater(_position, _space.clip.samples * 3 / 4, "Restarted");
                step += _space.clip.samples;
            }
            _played += step;
            _position = position;
        }

        private void Click(string button)
        {
            var place = _root.Q(button).worldBound.center;
            foreach (var type in new[] { EventType.MouseDown, EventType.MouseUp })
            {
                var mouse = new Event { type = type, button = 0, clickCount = 1, mousePosition = place };
                using EventBase pointer = type == EventType.MouseDown
                    ? PointerDownEvent.GetPooled(mouse)
                    : PointerUpEvent.GetPooled(mouse);
                _root.panel.visualTree.SendEvent(pointer);
            }
        }

        private IEnumerator OpenSettings()
        {
            var load = SceneManager.LoadSceneAsync(SceneNames.Launcher);
            yield return Within(30, () => load.isDone);
            yield return null;
            _root = GameObject.Find("Launcher").GetComponent<UIDocument>().rootVisualElement;
            yield return Within(25, () => _root.Q("play").enabledInHierarchy);
            var text = (Localizer)LocalizerHost.Current;
            text.Use(text.Source);
            yield return Hear("opening the launcher");
            Press("settings");
            yield return Within(5, () => _root.Q("effects").worldBound.width > 0);
        }

        private static bool Burning(Entity ship, double within)
        {
            var flight = World.GetComponentData<OrbitTransfer>(ship);
            return flight.Remaining > 0 && flight.UntilBurn < within;
        }

        private static void SetFuel(Entity ship, double level)
        {
            var fuel = World.GetComponentData<ShipFuel>(ship);
            fuel.Remaining = fuel.Capacity * level;
            World.SetComponentData(ship, fuel);
        }

        // At work without a place to go to, so that nothing in the simulation ends it.
        private static void Work(Entity ship)
        {
            var order = World.GetComponentData<Collector>(ship);
            order.Finish();
            World.SetComponentData(ship, order);
            SetPhase(ship, CollectionPhase.Collecting);
        }

        private static void SetPhase(Entity ship, CollectionPhase phase)
        {
            var order = World.GetComponentData<Collector>(ship);
            order.Phase = phase;
            order.PickupIn = double.MaxValue;
            World.SetComponentData(ship, order);
        }

        private static IEnumerator SetCells(Entity ship, int count)
        {
            var cargo = World.GetComponentData<ShipCargo>(ship);
            cargo.Count = count;
            World.SetComponentData(ship, cargo);
            yield return null;
            yield return null;
        }

        // Past the first burn of the trip that it plans next, with the second one set aside.
        private IEnumerator FlyBetweenBurns(Entity ship)
        {
            PressFlight("speed-120");
            yield return TestClock.Trip(120, () => Burning(ship, 120));
            PressFlight("speed-20");
            yield return TestClock.Trip(60, () => World.GetComponentData<ShipEnergy>(ship).Kept > 0 &&
                !World.GetComponentData<OrbitTransfer>(ship).Burning);
        }

        private static IEnumerator SetCharge(Entity ship, double level, bool? working = null)
        {
            if (working is { } hasWork)
            {
                var order = World.GetComponentData<Collector>(ship);
                order.Phase = hasWork ? CollectionPhase.WaitingForBurn : CollectionPhase.Idle;
                World.SetComponentData(ship, order);
            }
            var energy = World.GetComponentData<ShipEnergy>(ship);
            energy.Remaining = energy.Capacity * level;
            World.SetComponentData(ship, energy);
            yield return null;
            yield return null;
        }
    }
}
