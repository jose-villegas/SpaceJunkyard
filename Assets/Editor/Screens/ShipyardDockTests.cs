using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace SpaceJunkyard.Tests.Screens
{
    // The dock behind the ship, how far it stays below, and the shadow on its platform.
    public partial class ShipyardTests
    {
        private static readonly Quaternion DockView = Quaternion.Euler(YardDock.Pitch, YardDock.Yaw, 0);
        // Higher than the yard opens. From here no part of these ships hides the middle of another.
        private static readonly Vector2 FromHigher = new(39.2f, 23.1f);
        private static readonly string[] DockPictures = new[] { "Dock.png", "Dock lamp.png", "Dock overhead.png", "Dock around.png" }
            .Where(name => File.Exists("Assets/Art/Clay/" + name)).ToArray();

        private static ShipBlueprint OverTheDock(string ship)
        {
            switch (ship)
            {
                case "Mochi":
                    return ShipBlueprintTests.Mochi();
                case "Frame":
                    return BigShipTests.Frame();
                case "Two layers":
                    return BigShipTests.Brimful(ShipBlueprintTests.Mochi());
            }
            var bare = Bare();
            if (ship == "Wings down")
            {
                bare.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(0.4f, -0.6f, 0), Quaternion.Euler(70, 0, 0)));
            }
            return bare;
        }

        // Every point that is drawn, from every side. The turns looked at are not those the yard looks at.
        [Test]
        public void NoShipReachesThePlatform([Values("Mochi", "Hull", "Wings down", "Frame", "Two layers")] string ship)
        {
            var design = OverTheDock(ship);
            var points = Drawn(design);
            var field = ShipClay.Build(design);
            for (var pitch = -88; pitch <= 88; pitch += 8)
            {
                var below = YardDock.Below(field, design, pitch);
                var least = float.MaxValue;
                for (var yaw = 0; yaw < 360; yaw += 10)
                {
                    var up = Quaternion.Inverse(DockView * Quaternion.Inverse(Quaternion.Euler(pitch, yaw, 0))) * Vector3.up;
                    least = Mathf.Min(least, points.Min(point => Vector3.Dot(point - Shipyard.Middle, up)));
                }
                var room = YardDock.Room + below + least;
                Assert.Greater(room, 0.25f, $"From {pitch}");
                Assert.Less(room, 1, $"From {pitch}: no higher than it has to be");
            }
        }

        [UnityTest]
        public IEnumerator TheDockFollowsTheTiltAndNeitherTheTurnNorAHeldPart()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var design = Bare();
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(2, 0.4f, 2)));
            OpenDesign(design);
            yield return RoomMade();
            yield return DockSettled();
            var picture = Hidden<MeshRenderer>("_dockPicture").transform;
            var opened = Dock.Height;
            Assert.Greater(opened, YardDock.Top + YardDock.Room);
            foreach (var yaw in new[] { 0, 77, 200 })
            {
                Look(new Vector2(YardDock.Pitch, yaw));
                yield return null;
                yield return null;
                Assert.AreEqual(opened, Dock.Height, $"Turned to {yaw}");
            }
            Look(new Vector2(-30, 200));
            yield return null;
            yield return null;
            Assert.Greater(Dock.Height, opened + 0.3f, "A tilted ship needs more room");

            Look(new Vector2(YardDock.Pitch, YardDock.Yaw));
            yield return RoomMade();
            var place = picture.position;
            var from = At(Part(1).Position);
            Assert.IsTrue(Taken(1, from));
            Touch(0, from, TouchPhase.Began);
            Touch(0, from + Vector2.right * 30, TouchPhase.Moved);
            _yard.Draft.Place(1, new Vector3(2, -2, 2), Quaternion.identity);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
                Assert.AreEqual(place, picture.position, "It stands still under a held part");
            }
            Touch(0, from + Vector2.right * 30, TouchPhase.Ended);
            yield return null;
            Assert.Less(Dock.Height, opened + 0.5f, "It takes a moment");
            yield return DockSettled();
            Assert.Greater(Dock.Height, opened + 0.5f, "Then there is room for the part that hangs lower");
        }

        [UnityTest]
        public IEnumerator TheShadowFallsAwayFromTheLampAndMovesWithTheShip()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return DockSettled();
            var level = ReadShadow();
            foreach (var pitch in new[] { YardDock.Pitch, -30 })
            {
                Look(new Vector2(pitch, YardDock.Yaw));
                yield return null;
                yield return null;
                // Straight on from the lamp through the middle of the ship.
                var middle = Vector3.up * Dock.Height;
                var lamp = YardDock.Lamp;
                var spot = lamp + (middle - lamp) * ((lamp.y - YardDock.Top) / (lamp.y - middle.y));
                Assert.Greater(spot.x, 0.3f);
                Assert.Less(Lit(ReadShadow(), spot.x, spot.z), 0.3f, $"From {pitch}: under the ship, away from the lamp");
                Assert.Greater(Lit(ReadShadow(), -3.9f, 0.5f), 0.95f, $"From {pitch}: on the side of the lamp");
            }
            var tilted = ReadShadow();
            Assert.Greater(level.Zip(tilted, (one, other) => Mathf.Abs(one - other)).Average(), 0.02f);
            Assert.Greater(level.Count(lit => lit > 0.1f && lit < 0.9f), 0.03f * level.Length, "A soft edge");
        }

        // Straight below the ship as the light comes, wherever the lamp throws its own shadow, and softer.
        [UnityTest]
        public IEnumerator TheLightFromAboveThrowsASecondShadow()
        {
            yield return new EnterPlayMode();
            var above = LightFromAbove(out var look);
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return DockSettled();
            try
            {
                foreach (var quality in new[] { DockQuality.Full, DockQuality.Least })
                {
                    DockQuality.Current = quality;
                    yield return null;
                    yield return null;
                    var lit = Read(Dock.Shade).Select(pixel => pixel.g).ToArray();
                    var below = -new Vector2(above.x, above.z) / above.y * (Dock.Height - YardDock.Top);
                    Assert.Less(Lit(lit, below.x, below.y), 0.25f, $"{quality.ShipShadow}: below the ship");
                    Assert.Greater(Lit(lit, -4, 4), 0.95f, $"{quality.ShipShadow}: beside it");
                    Assert.Greater(lit.Zip(ReadShadow(), (one, other) => Mathf.Abs(one - other)).Average(), 0.02f, "Another one than the lamp's");
                }
            }
            finally
            {
                DockQuality.Current = DockQuality.Full;
                Resources.UnloadAsset(look);
            }
        }

        // Only clay that the yard's own camera sees has it. Ships in flight have a sun of their own.
        [UnityTest]
        public IEnumerator TheLightFromAboveStaysInTheYard()
        {
            yield return new EnterPlayMode();
            LightFromAbove(out var look);
            var screen = RenderTexture.GetTemporary(320, 144, 24, RenderTextureFormat.ARGBHalf);
            try
            {
                yield return OpenYard();
                LoadMochi();
                yield return Settle();
                yield return DockSettled();
                var light = Hidden<YardShipLight>("_light");
                var shell = Hidden<MeshFilter>("_shell").GetComponent<MeshRenderer>();
                Hidden<MeshRenderer>("_dockPicture").enabled = false;
                // Smoothing finds other edges in other light, which makes a pixel here and there darker, and dithering is
                // new in each picture.
                var eye = _camera.GetComponent<UniversalAdditionalCameraData>();
                (eye.antialiasing, eye.dithering) = (AntialiasingMode.None, false);
                var photo = TakePhoto();
                var flying = SeeInFlight(shell, screen);
                var with = See(screen);
                Assert.AreEqual(Hidden<float>("_lightFromAboveOnShip") * look.GetVector(YardDock.OverheadLightId), SeenLight(screen), "The yard's share");
                Assert.AreEqual(Vector4.zero, Shader.GetGlobalVector("_ClayAbove"), "Gone after each picture");
                light.Dispose();
                var without = See(screen);
                var bare = TakePhoto();
                try
                {
                    var brighter = with.Zip(without, (one, other) => one.g - other.g).ToArray();
                    Assert.Greater(brighter.Count(more => more > 0.02f), 0.02f * brighter.Length, "The ship is brighter");
                    var darkest = Array.IndexOf(brighter, brighter.Min());
                    Assert.Greater(brighter[darkest], -0.01f, $"Nowhere darker: {darkest % 320}, {darkest / 320} {without[darkest]} {with[darkest]}");
                    Assert.AreEqual(0, Difference(photo, bare), "A photo is the same");
                    var apart = flying.Zip(SeeInFlight(shell, screen), (one, other) =>
                        Mathf.Max((one - other).maxColorComponent, (other - one).maxColorComponent)).Max();
                    Assert.Less(apart, 0.001f, "And so is clay under the sun");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(photo);
                    UnityEngine.Object.DestroyImmediate(bare);
                }
            }
            finally
            {
                RenderTexture.ReleaseTemporary(screen);
                Resources.UnloadAsset(look);
            }
        }

        // What the clay gets from above while the yard's camera draws.
        private Vector4 SeenLight(RenderTexture screen)
        {
            var seen = Vector4.zero;
            void Note(ScriptableRenderContext context, Camera camera)
            {
                seen = camera == _camera ? Shader.GetGlobalVector("_ClayAbove") : seen;
            }
            RenderPipelineManager.beginCameraRendering += Note;
            try
            {
                See(screen);
                return seen;
            }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Note;
            }
        }

        // The hull alone, lit as in flight.
        private Color[] SeeInFlight(Renderer shell, RenderTexture screen)
        {
            var (before, sunny) = (new MaterialPropertyBlock(), new MaterialPropertyBlock());
            shell.GetPropertyBlock(before);
            shell.GetPropertyBlock(sunny);
            sunny.SetVector("_SolarLight", new Vector4(-50, 40, -30, 1));
            var others = ShipRoot.GetComponentsInChildren<Renderer>().Where(item => item != shell && item.enabled).ToArray();
            try
            {
                shell.SetPropertyBlock(sunny);
                Array.ForEach(others, item => item.enabled = false);
                return See(screen);
            }
            finally
            {
                shell.SetPropertyBlock(before);
                Array.ForEach(others, item => item.enabled = true);
            }
        }

        // As the bake writes it into the dock's material, here only in memory. Unloading the material takes it away again.
        private static Vector4 LightFromAbove(out Material look)
        {
            look = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Dock.mat");
            var (light, way) = YardImporter.LightOnShip(YardDefinition.Read(File.ReadAllText(YardImporter.Bay)));
            look.SetVector(YardDock.OverheadLightId, light);
            look.SetVector(YardDock.OverheadWayId, way);
            return way;
        }

        [UnityTest]
        public IEnumerator TheShadowIsOnlyDrawnWhenTheShipIsNew()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return RoomMade();
            yield return DockSettled();
            var before = Dock.Drawings;
            for (var i = 0; i < 10; i++)
            {
                yield return null;
            }
            typeof(Shipyard).GetMethod("Pan", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(_yard, new object[] { new Vector2(20, 10) });
            for (var i = 0; i < 10; i++)
            {
                yield return null;
            }
            Assert.AreEqual(before, Dock.Drawings, "At rest, and when only the view moves");
            Look(new Vector2(YardDock.Pitch, 90));
            yield return null;
            yield return null;
            Assert.AreEqual(before + 1, Dock.Drawings, "Once for one turn");
            // The mesh is replaced though nobody touched the ship, as when the lighter one is done late. This one is only a hull.
            var shadow = ReadShadow();
            Hidden<ClaySurface>("_surface").Finish(Hidden<Mesh>("_mesh"), ShipClay.Build(Bare()), true);
            yield return null;
            yield return null;
            Assert.AreEqual(before + 2, Dock.Drawings, "Once for another mesh");
            CollectionAssert.AreNotEqual(shadow, ReadShadow(), "And the shadow is that of the new one");
            shadow = ReadShadow();
            Tap("frame.beam");
            yield return Settle();
            yield return DockSettled();
            Assert.Greater(Dock.Drawings, before + 2, "A new part");
            CollectionAssert.AreNotEqual(shadow, ReadShadow());
        }

        [UnityTest]
        public IEnumerator EveryLevelDrawsTheDockAndNoPictureOfAShipHoldsIt()
        {
            yield return new EnterPlayMode();
            var previous = QualitySettings.GetQualityLevel();
            // Eight bits would cut the light of the lamps off before the curve.
            var screen = RenderTexture.GetTemporary(320, 144, 24, RenderTextureFormat.ARGBHalf);
            try
            {
                yield return OpenYard();
                LoadMochi();
                yield return Settle();
                yield return DockSettled();
                var picture = Hidden<MeshRenderer>("_dockPicture");
                foreach (var level in new[] { "Mobile", "PC" })
                {
                    QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, level));
                    yield return null;
                    yield return null;
                    var (with, photo) = (See(screen), TakePhoto());
                    picture.enabled = false;
                    var (without, bare) = (See(screen), TakePhoto());
                    try
                    {
                        // The middle belongs to the ship, which hides the dock.
                        var changed = with.Zip(without, (one, other) => Mathf.Abs(one.g - other.g)).Count(more => more > 0.01f);
                        Assert.Greater(changed, 0.2f * with.Length, $"{level}: the dock is in sight");
                        Assert.AreEqual(without[72 * 320 + 160].g, with[72 * 320 + 160].g, 0.02f, $"{level}: and behind the ship");
                        Assert.AreEqual(0, Difference(photo, bare), $"{level}: a photo shows only the ship");
                    }
                    finally
                    {
                        picture.enabled = true;
                        UnityEngine.Object.DestroyImmediate(photo);
                        UnityEngine.Object.DestroyImmediate(bare);
                    }
                }
            }
            finally
            {
                if (_camera != null)
                {
                    _camera.targetTexture = null;
                }
                RenderTexture.ReleaseTemporary(screen);
                QualitySettings.SetQualityLevel(previous);
            }
        }

        // The cheapest step still shows how the ship stands over the platform.
        [UnityTest]
        public IEnumerator TheCheapestStepShowsASoftSpotAndChangesAtOnce()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            yield return DockSettled();
            var real = ReadShadow();
            try
            {
                DockQuality.Current = DockQuality.Least;
                yield return null;
                yield return null;
                var spot = ReadShadow();
                Assert.Less(Lit(spot, 1, 0), 0.4f, "Below the ship");
                Assert.Less(Lit(spot, -0.5f, -0.8f), 0.6f, "And before it, where the player sees it");
                Assert.Greater(Lit(spot, -4, -4), 0.95f, "Beside it");
                var before = Dock.Drawings;
                yield return null;
                yield return null;
                Assert.AreEqual(before, Dock.Drawings, "Nor is it drawn again at rest");
                Look(new Vector2(-30, YardDock.Yaw));
                yield return null;
                yield return null;
                CollectionAssert.AreNotEqual(spot, ReadShadow(), "It follows the tilt");
                Assert.AreEqual(1, QualitySettings.GetTextureMipmapLimitSettings("Dock").limitBias, "Half the picture");
                Look(new Vector2(YardDock.Pitch, YardDock.Yaw));
                DockQuality.Current = DockQuality.Full;
                yield return null;
                yield return null;
                CollectionAssert.AreEqual(real, ReadShadow(), "And back");
                Assert.AreEqual(0, QualitySettings.GetTextureMipmapLimitSettings("Dock").limitBias);
            }
            finally
            {
                DockQuality.Current = DockQuality.Full;
            }
        }

        // The editor would write it into the project.
        [Test]
        public void ADockLeavesNoTraceInTheProjectSettings()
        {
            var level = QualitySettings.GetQualityLevel();
            var before = ProjectQuality();
            var ship = new GameObject("Ship").transform;
            var dock = LooseDock(out var picture);
            try
            {
                DockQuality.Current = DockQuality.Least;
                foreach (var platform in new[] { "PC", "Mobile" })
                {
                    QualitySettings.SetQualityLevel(Array.IndexOf(QualitySettings.names, platform), false);
                    dock.Cast(ship, Array.Empty<Transform>(), ShipBlueprintTests.Mochi(), new Vector2(YardDock.Pitch, 0), 0, 0);
                    Assert.AreEqual(1, QualitySettings.GetTextureMipmapLimitSettings("Dock").limitBias, platform);
                }
                QualitySettings.SetQualityLevel(level, false);
                dock.Cast(ship, Array.Empty<Transform>(), ShipBlueprintTests.Mochi(), new Vector2(YardDock.Pitch, 0), 0, 0);
                Assert.AreNotEqual(before, ProjectQuality(), "This would notice it");
            }
            finally
            {
                DockQuality.Current = DockQuality.Full;
                dock.Dispose();
                QualitySettings.SetQualityLevel(level, false);
                UnityEngine.Object.DestroyImmediate(picture);
                UnityEngine.Object.DestroyImmediate(ship.gameObject);
            }
            Assert.AreEqual(before, ProjectQuality());
        }

        [UnityTest]
        public IEnumerator AGameStoppedInTheYardLeavesNoTraceInTheProjectSettings()
        {
            var before = ProjectQuality();
            yield return new EnterPlayMode();
            yield return OpenYard();
            try
            {
                DockQuality.Current = DockQuality.Least;
                yield return null;
                yield return null;
                Assert.AreEqual(1, QualitySettings.GetTextureMipmapLimitSettings("Dock").limitBias);
                Assert.AreNotEqual(before, ProjectQuality(), "This would notice it");
                yield return new ExitPlayMode();
            }
            finally
            {
                DockQuality.Current = DockQuality.Full;
            }
            Assert.AreEqual(before, ProjectQuality());
        }

        // On its side, a ship with wings at a corner reaches above the original lamp.
        [Test]
        public void TheSoftSpotStaysUnderAShipHoweverHighItHangs()
        {
            var design = Bare();
            design.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(5.6f, 2, 5.5f), Quaternion.Euler(0, 45, 0)));
            var field = ShipClay.Build(design);
            var ship = new GameObject("Ship").transform;
            var dock = LooseDock(out var picture);
            var highest = 0f;
            try
            {
                DockQuality.Current = DockQuality.Least;
                for (var pitch = -88; pitch <= 88; pitch += 4)
                {
                    dock.Follow(field, design, 0, pitch, false, 1);
                    highest = Mathf.Max(highest, dock.Height);
                    for (var yaw = 0; yaw < 360; yaw += 45)
                    {
                        var spot = dock.SpotUnder(YardDock.Outline(design, new Vector2(pitch, yaw)));
                        // Up to here, of its own size, the spot lets less than 0.6 of the light through.
                        Assert.Less(new Vector2(spot.x / spot.z, spot.y / spot.w).magnitude, 0.75f, $"From {pitch}, {yaw}, {dock.Height} up");
                    }
                    if (pitch % 88 == 0)
                    {
                        dock.Cast(ship, Array.Empty<Transform>(), design, new Vector2(pitch, 45), 0, 0);
                        Assert.Less(Read(dock.Shade)[128 * 256 + 128].r, 0.6f, $"Drawn from {pitch}");
                    }
                }
                const float originalLampHeight = 8.7724f;
                Assert.Greater(highest, originalLampHeight);
            }
            finally
            {
                DockQuality.Current = DockQuality.Full;
                dock.Dispose();
                UnityEngine.Object.DestroyImmediate(picture);
                UnityEngine.Object.DestroyImmediate(ship.gameObject);
            }
        }

        [Test]
        public void DrawingTheShadowMakesNoGarbage()
        {
            var design = ShipBlueprintTests.Mochi();
            var ship = new GameObject("Ship").transform;
            var guides = new[] { new GameObject("One guide").transform, new GameObject("Another").transform };
            foreach (var parent in new[] { ship, ship, ship, guides[0], guides[1] })
            {
                GameObject.CreatePrimitive(PrimitiveType.Cube).transform.SetParent(parent);
            }
            foreach (var guide in guides)
            {
                guide.SetParent(ship);
            }
            var dock = LooseDock(out var picture);
            try
            {
                var turn = 0;
                void Draw()
                {
                    dock.Cast(ship, guides, design, new Vector2(YardDock.Pitch, turn++), 0, 0);
                }
                Draw();
                object kept = null;
                Assert.That(() =>
                {
                    Draw();
                    kept = new byte[16];
                }, Is.AllocatingGCMemory(), "This would notice it");
                Assert.IsNotNull(kept);
                Assert.That(Draw, Is.Not.AllocatingGCMemory());
                Assert.AreEqual(turn, dock.Drawings);
            }
            finally
            {
                dock.Dispose();
                UnityEngine.Object.DestroyImmediate(picture);
                UnityEngine.Object.DestroyImmediate(ship.gameObject);
            }
        }

        [Test]
        public void TheLastDockTakesItsPicturesAlong()
        {
            var first = LooseDock(out var one);
            var second = LooseDock(out var other);
            try
            {
                // They load when first looked at.
                var look = one.GetComponent<MeshRenderer>().sharedMaterial;
                Assert.IsTrue(look.GetTexture("_BaseMap") && look.GetTexture("_LampShare"));
                Assert.IsTrue(DockPictures.All(DockLoaded));
                first.Dispose();
                Assert.IsTrue(DockPictures.All(DockLoaded), "The other still shows them");
                second.Dispose();
                Assert.IsFalse(DockPictures.Any(DockLoaded));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(one);
                UnityEngine.Object.DestroyImmediate(other);
            }
        }

        // A refit closes the yard over a flight that goes on.
        [UnityTest]
        public IEnumerator TheDockIsOutOfMemoryInFlightAndBackInTheNextBay()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return MoorMochi();
            for (var visit = 0; visit < 2; visit++)
            {
                yield return OpenBay();
                yield return Settle();
                AssertDockShows($"Visit {visit}");
                Press("cancel");
                yield return LeaveBay();
                Assert.IsFalse(DockPictures.Any(DockLoaded), $"After visit {visit}");
            }
        }

        // The last dock takes the pictures away from a yard that is loaded but has not started, so it counts no dock yet.
        [UnityTest]
        public IEnumerator AYardThatWaitsWhileTheLastOneClosesStillShowsItsDock()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            yield return Settle();
            AssertDockShows("The first yard");
            var first = _yard.gameObject;
            var scene = first.scene;
            var next = EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity", new LoadSceneParameters(LoadSceneMode.Additive));
            next.allowSceneActivation = false;
            try
            {
                yield return Within(60, () => next.progress >= 0.9f);
                // No scene can unload while another one waits.
                UnityEngine.Object.DestroyImmediate(first);
                Assert.IsNull(GameObject.Find("Shipyard"), "The next yard has not started");
                Assert.IsFalse(DockPictures.Any(DockLoaded), "Between the two");
            }
            finally
            {
                next.allowSceneActivation = true;
            }
            yield return Within(60, () => next.isDone);
            yield return SceneManager.UnloadSceneAsync(scene);
            yield return EnterYard();
            yield return Settle();
            AssertDockShows("The next yard");
        }

        private YardDock Dock => Hidden<YardDock>("_dock");

        // A dock without a yard.
        private static YardDock LooseDock(out GameObject picture)
        {
            picture = new GameObject("Dock");
            var shown = picture.AddComponent<MeshRenderer>();
            shown.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Clay/Dock.mat");
            return new YardDock(shown, DockView);
        }

        private void AssertDockShows(string where)
        {
            var screen = RenderTexture.GetTemporary(320, 144, 24, RenderTextureFormat.ARGBHalf);
            try
            {
                var picture = Hidden<MeshRenderer>("_dockPicture");
                var with = See(screen);
                Assert.IsTrue(DockPictures.All(DockLoaded), where);
                picture.enabled = false;
                var without = See(screen);
                picture.enabled = true;
                var changed = with.Zip(without, (one, other) => Mathf.Abs(one.g - other.g)).Count(more => more > 0.01f);
                Assert.Greater(changed, 0.2f * with.Length, where + ": the dock is in sight");
            }
            finally
            {
                RenderTexture.ReleaseTemporary(screen);
            }
        }

        private static string ProjectQuality()
        {
            return EditorJsonUtility.ToJson(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        }

        private static bool DockLoaded(string picture)
        {
            return AssetDatabase.IsMainAssetAtPathLoaded("Assets/Art/Clay/" + picture);
        }

        private IEnumerator DockSettled()
        {
            var until = Time.unscaledTime + YardDock.SettleSeconds + 0.1f;
            yield return Within(5, () => Time.unscaledTime > until);
        }

        private Color[] See(RenderTexture screen)
        {
            _camera.targetTexture = screen;
            _camera.Render();
            _camera.targetTexture = null;
            return Read(screen);
        }

        private float[] ReadShadow()
        {
            return Read(Dock.Shade).Select(pixel => pixel.r).ToArray();
        }

        // How lit a point of the platform's top is.
        private static float Lit(float[] shadow, float x, float z)
        {
            var side = Mathf.RoundToInt(Mathf.Sqrt(shadow.Length));
            return shadow[(int)((z / 8.4f + 0.5f) * side) * side + (int)((x / 8.4f + 0.5f) * side)];
        }

        private static Color[] Read(RenderTexture from)
        {
            var copy = new Texture2D(from.width, from.height, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = from;
                copy.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0);
                return copy.GetPixels();
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(copy);
            }
        }

        // The corners of all that shows of a ship: its clay, what every hull carries, and its wings.
        private static Vector3[] Drawn(ShipBlueprint design)
        {
            var points = new List<Vector3>();
            var mesh = new Mesh();
            var root = new GameObject("Ship over the dock");
            var yard = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Shipyard.unity");
            try
            {
                using (var surface = new ClaySurface())
                {
                    surface.Finish(mesh, ShipClay.Build(design), true);
                }
                points.AddRange(mesh.vertices);
                Add(yard.GetRootGameObjects().Single(part => part.name == "Yard ship").transform);
                var wing = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Clay/Solar wing.prefab");
                foreach (var mast in ShipClay.Masts(design))
                {
                    ShipClay.Hang(UnityEngine.Object.Instantiate(wing, root.transform).transform, mast);
                }
                Add(root.transform);
                return points.ToArray();
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(yard);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            void Add(Transform ship)
            {
                foreach (var shape in ship.GetComponentsInChildren<MeshFilter>().Where(shape => shape.sharedMesh != null))
                {
                    points.AddRange(shape.sharedMesh.vertices.Select(shape.transform.TransformPoint));
                }
            }
        }
    }
}
