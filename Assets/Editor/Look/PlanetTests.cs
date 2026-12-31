using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.World.Astronomical;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Look
{
    public class PlanetTests
    {
        private const string Earth = "Assets/Planets/planet.earth.planet";
        // Of the map, where its size does not matter.
        private const int Small = 256;
        private const string Land = "{\"Tag\":\"continent\",\"Place\":[0,0],\"Size\":9}";
        private const string Cloud = "{\"Bank\":1,\"Place\":[0,0],\"Size\":2,\"Up\":1}";

        private static readonly string Colors = "\"Colors\":{" + string.Join(",", new[]
        {
            "Sea", "Shallow", "Sand", "Land", "Wood", "Dry", "Rock", "Snow", "Ice", "Cloud", "Air", "DayLine"
        }.Select(name => $"\"{name}\":[0.1,0.2,0.3]")) + ",\"AirThick\":0.03}";

        private readonly List<Object> _made = new();
        private readonly List<NativeArray<PlanetForm>> _forms = new();

        [TearDown]
        public void ThrowAway()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
            _forms.ForEach(forms => forms.Dispose());
            _forms.Clear();
            PlanetEffects.Current = PlanetEffects.All;
        }

        [TestCase("{\"Version\":2,\"Rings\":1}", "planet definitions of version 1, not 2")]
        [TestCase("{\"Version\":1,\"Rings\":1}", "Rings")]
        [TestCase("{\"Version\":1,\"Look\":{\"Shine\":1}}", "Look.Shine")]
        [TestCase("{\"Version\":1,\"Look\":[1]}", "Look is not what belongs there")]
        [TestCase("{\"Version\":1,\"Shapes\":[{\"Place\":[1,2,3,4]}]}", "3 is the most")]
        public void ATextThatIsNoPlanetIsRefusedWithAReason(string text, string reason)
        {
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PlanetDefinition.Read(text)).Message);
        }

        [TestCase("{\"Tag\":\"lake\",\"Place\":[0,0],\"Size\":9}", Cloud, "Shapes[0]: This game does not know the tag lake")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[91,0],\"Size\":9}", Cloud, "latitude")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0],\"Size\":9}", Cloud, "a latitude and a longitude")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0]}", Cloud, "Size")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"To\":[0,0],\"Size\":9}", Cloud, "ends of a long shape")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"To\":[0,180],\"Size\":9}", Cloud, "ends of a long shape")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"Size\":9,\"High\":1}", Cloud, "Only a mountain")]
        [TestCase("{\"Tag\":\"continent\",\"Does\":\"cut\",\"Place\":[0,0],\"Size\":9}", Cloud, "can only be added")]
        [TestCase(Land + ",{\"Tag\":\"mountain\",\"Place\":[0,0],\"Size\":2,\"High\":9}", Cloud, "Shapes[1]: A High")]
        [TestCase("{\"Tag\":\"ice\",\"Place\":[90,0],\"Size\":9}", Cloud, "continent")]
        [TestCase(Land, "", "needs Clouds")]
        [TestCase(Land, Cloud + ",{\"Place\":[0,0]}", "Clouds[1]: A Size")]
        public void APlanetThatCannotBeMadeIsRefusedAndLeavesNothingBehind(string shapes, string clouds, string reason)
        {
            var before = UnityEngine.Resources.FindObjectsOfTypeAll<BakedPlanet>().Length;
            var definition = PlanetDefinition.Read(Text(shapes, clouds));
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PlanetBake.Bake(definition)).Message);
            Assert.AreEqual(before, UnityEngine.Resources.FindObjectsOfTypeAll<BakedPlanet>().Length);
        }

        [Test]
        public void AColourThatIsMissingOrNoneIsRefusedByName()
        {
            var definition = Definition();
            definition.Colors.Wood = null;
            StringAssert.Contains("colour Wood", Assert.Throws<FormatException>(() => PlanetBake.Bake(definition)).Message);
            definition.Colors.Wood = new[] { 0, 2.0, 0 };
            StringAssert.Contains("Wood is between 0 and 1", Assert.Throws<FormatException>(() => PlanetBake.Bake(definition)).Message);
            definition.Colors = null;
            StringAssert.Contains("Colors", Assert.Throws<FormatException>(() => PlanetBake.Bake(definition)).Message);
        }

        [Test]
        public void TheMaterialsComeWithTheImport()
        {
            var earth = AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth);
            foreach (var material in new[] { earth.GroundMaterial, earth.CloudsMaterial })
            {
                Assert.AreEqual(Earth, AssetDatabase.GetAssetPath(material));
                Assert.AreEqual("SpaceJunkyard/Planet", material.shader.name);
                Assert.IsTrue(material.shader.isSupported);
                Assert.IsFalse(ShaderUtil.ShaderHasError(material.shader));
                Assert.IsNotNull(material.GetTexture("_Impressions"));
                Assert.IsTrue(material.HasProperty("_SolarLight"), "The sun is given to materials that ask for it");
            }
            Assert.AreSame(earth.Map, earth.GroundMaterial.GetTexture("_Map"));
            Assert.AreEqual(Definition().Colors.Air[1], earth.GroundMaterial.GetVector("_Air").y, 0.0001f);
            Assert.IsFalse(earth.GroundMaterial.IsKeywordEnabled("_CLOUDS"));
            Assert.IsTrue(earth.CloudsMaterial.IsKeywordEnabled("_CLOUDS"));
        }

        [Test]
        public void TheWorldShowsTheBakedEarth()
        {
            var earth = AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth);
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WorldSubScene.unity");
            try
            {
                var body = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                    .FirstOrDefault(each => each.name == "Earth")?.Find("Body");
                Assert.IsTrue(body != null, "The world has no Earth with a Body");
                Assert.AreEqual(17, body.lossyScale.x / 2, 0.001f);
                var ground = body.Find("Display");
                Assert.IsTrue(ground != null, "The Body of the Earth has no Display");
                var clouds = ground.Find("Clouds");
                Assert.IsTrue(clouds != null, "The Display of the Earth has no Clouds. The world still shows an older planet");
                Assert.AreEqual(ground.position, clouds.position, "Only what stands in the middle gets the day line of a planet");
                Assert.AreSame(earth.Ground, ground.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(earth.GroundMaterial, ground.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreSame(earth.Clouds, clouds.GetComponent<MeshFilter>().sharedMesh);
                Assert.AreSame(earth.CloudsMaterial, clouds.GetComponent<MeshRenderer>().sharedMaterial);
                // Saved games know the planet by these.
                var saved = body.GetComponent<AstronomicalBodyAuthoring>();
                Assert.AreEqual("Earth", saved.Name);
                Assert.AreEqual(59721.68f, saved.Mass);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void AnImportWithoutShaderOrFingerprintsLeavesNothingBehind()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(PlanetMaterials.ShaderPath);
            var before = Count();
            for (var i = 0; i < 3; i++)
            {
                StringAssert.Contains("shader", Assert.Throws<FormatException>(() => PlanetImporter.Make(Definition(), null, null, BuildTarget.Android)).Message);
                StringAssert.Contains("fingerprints", Assert.Throws<FormatException>(() => PlanetImporter.Make(Definition(), shader, null, BuildTarget.Android)).Message);
            }
            Assert.AreEqual(before, Count());

            (int, int, int) Count()
            {
                return (UnityEngine.Resources.FindObjectsOfTypeAll<BakedPlanet>().Length, UnityEngine.Resources.FindObjectsOfTypeAll<Mesh>().Length,
                    UnityEngine.Resources.FindObjectsOfTypeAll<Cubemap>().Length);
            }
        }

        // Drawn, because only a picture shows on which side of the map the graphics card looks.
        [Test]
        public void TheEarthIsDrawnWithItsLandSeaAndIceInPlace()
        {
            using var view = new View();
            view.Draw(10, -20);
            var (sahara, atlantic, congo) = (view.At(22, 5), view.At(25, -42), view.At(-2, 20));
            Assert.Greater(sahara.r, sahara.b + 0.1f, $"The Sahara {sahara}");
            Assert.Greater(atlantic.b, atlantic.r + 0.1f, $"The Atlantic {atlantic}");
            Assert.Greater(congo.g, congo.b, $"The Congo {congo}");
            Assert.Greater(sahara.r, congo.r + 0.1f, "Sand is not a wood");
            view.Draw(10, 160);
            var (australia, pacific) = (view.At(-25, 134), view.At(5, 175));
            Assert.Greater(australia.r, australia.b + 0.1f, $"Australia {australia}");
            Assert.Greater(pacific.b, pacific.r + 0.1f, $"The Pacific {pacific}");
            view.Draw(-60, 0);
            var antarctica = view.At(-85, 0);
            Assert.Greater(Mathf.Min(antarctica.r, antarctica.g, antarctica.b), atlantic.r + 0.2f, $"Antarctica {antarctica}");
        }

        [Test]
        public void EveryEffectHasASwitchOfItsOwn()
        {
            using var view = new View();
            var all = view.Draw(10, -20);
            var land = view.Pixel(22, 5);
            var sea = view.Pixel(25, -42);
            var map = Without((ref PlanetEffects effects) => effects.Map = false);
            Assert.Greater(Changed(all, map), 100, "Coasts");
            Assert.Greater(Off(all[sea], map[sea]), 0.02f, "The water is glazed in the map alone");
            var air = Without((ref PlanetEffects effects) => effects.Air = false);
            Assert.Greater(Changed(all, air), 100, "Air");
            Assert.Less(Off(all[land], air[land]), 0.03f, "Air is thin in the middle");
            Assert.AreEqual(0, Changed(all, view.Draw(10, -20)), "All of it back");

            Color[] Without(Change change)
            {
                var effects = PlanetEffects.All;
                change(ref effects);
                PlanetEffects.Current = effects;
                var drawn = view.Draw(10, -20);
                PlanetEffects.Current = PlanetEffects.All;
                return drawn;
            }
        }

        // What the weakest phones draw.
        [Test]
        public void WithEverythingOffTheEarthIsStillTheEarth()
        {
            using var view = new View();
            var none = Only(default);
            var (sahara, atlantic, congo) = (view.At(22, 5), view.At(25, -42), view.At(-2, 20));
            Assert.Greater(sahara.r, sahara.b + 0.1f, $"The Sahara {sahara}");
            Assert.Greater(atlantic.b, atlantic.r + 0.1f, $"The Atlantic {atlantic}");
            Assert.Greater(congo.g, congo.b, $"The Congo {congo}");
            Assert.Greater(Changed(none, Only(new PlanetEffects { Map = true })), 100, "The map alone");
            Assert.Greater(Changed(none, Only(new PlanetEffects { Air = true })), 100, "Air alone");

            Color[] Only(PlanetEffects effects)
            {
                PlanetEffects.Current = effects;
                return view.Draw(10, -20);
            }
        }

        // The air is lit by the sun and by nothing else.
        [Test]
        public void InTheShadowOfAMoonTheAirIsDark()
        {
            using var view = new View();
            var lit = view.Draw(10, -20);
            var dark = view.Draw(10, -20, 40);
            PlanetEffects.Current = new PlanetEffects { Map = true };
            Assert.Greater(Changed(lit, view.Draw(10, -20)), 100);
            Assert.AreEqual(0, Changed(dark, view.Draw(10, -20, 40)));
        }

        // The far side of an orbit is drawn where these marks are. A sheet before all of it shows them.
        [Test]
        public void ThePlanetMarksItsPixelsAndNoOthers()
        {
            using var view = new View();
            foreach (var effects in new[] { PlanetEffects.All, default })
            {
                PlanetEffects.Current = effects;
                var ground = view.Draw(10, -20);
                var marked = view.Draw(10, -20, sheet: true);
                var (middle, inside, outside) = (view.Pixel(10, -20), view.Pixel(10, 40), 0);
                Assert.Less(ground[middle].r, 0.9f, "The sheet would not show");
                Assert.Greater(marked[middle].r, 0.98f, "The middle");
                Assert.Greater(marked[inside].r, 0.98f, "Near the edge");
                Assert.AreEqual(ground[outside], marked[outside], "Space");
                var (planet, sheet) = (ground.Count(color => color.maxColorComponent > 0.05f), marked.Count(color => color.r > 0.98f));
                Assert.AreEqual(planet, sheet, 0.05f * planet, "The whole planet");
            }
        }

        [Test]
        public void TheShadowOfAMoonIsRound()
        {
            using var view = new View();
            var (lit, dark, moon) = (view.Draw(0, -150), view.Draw(0, -150, 40), view.Draw(0, -150, 2));
            for (var turn = 0; turn < 360; turn += 10)
            {
                // Its edge is 7.9 degrees from the middle.
                var (up, aside) = (math.sin(math.radians(turn)), math.cos(math.radians(turn)));
                var (inside, outside) = (view.Pixel(6.7 * up, 6.7 * aside - 150), view.Pixel(9.1 * up, 9.1 * aside - 150));
                Assert.AreEqual(dark[inside].b, moon[inside].b, 0.02f, $"Inside at {turn}");
                Assert.AreEqual(lit[outside].b, moon[outside].b, 0.02f, $"Outside at {turn}");
                Assert.Greater(lit[inside].b - dark[inside].b, 0.1f, $"Light at {turn}");
            }
        }

        [Test]
        public void WithoutCloudsTheirMeshIsNotDrawn()
        {
            using var world = new Unity.Entities.World("Clouds");
            var cloud = world.EntityManager.CreateEntity(typeof(PlanetCloud), typeof(MaterialMeshInfo));
            var ground = world.EntityManager.CreateEntity(typeof(MaterialMeshInfo));
            var system = world.CreateSystem<PlanetCloudSystem>();
            try
            {
                foreach (var drawn in new[] { false, true })
                {
                    PlanetEffects.Current = new PlanetEffects { Clouds = drawn };
                    system.Update(world.Unmanaged);
                    Assert.AreEqual(drawn, world.EntityManager.IsComponentEnabled<MaterialMeshInfo>(cloud));
                    Assert.IsTrue(world.EntityManager.IsComponentEnabled<MaterialMeshInfo>(ground));
                }
            }
            finally
            {
                PlanetEffects.Current = PlanetEffects.All;
            }
        }

        [Test]
        public void TheSameFileGivesTheSamePlanet()
        {
            var (one, other) = (Bake(), Bake());
            CollectionAssert.AreEqual(one.Ground.vertices, other.Ground.vertices);
            CollectionAssert.AreEqual(one.Ground.normals, other.Ground.normals);
            CollectionAssert.AreEqual(one.Ground.triangles, other.Ground.triangles);
            CollectionAssert.AreEqual(one.Clouds.vertices, other.Clouds.vertices);
            CollectionAssert.AreEqual(one.Ground.colors32, other.Ground.colors32);
            CollectionAssert.AreEqual(Texels(Small), Texels(Small));
        }

        [Test]
        public void TheImportKeepsWhatIsDrawn()
        {
            var earth = AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth);
            Assert.AreEqual("planet.earth", earth.name);
            Assert.AreEqual(17, earth.Radius);
            foreach (var part in new Object[] { earth.Ground, earth.Clouds, earth.Map })
            {
                Assert.AreEqual(Earth, AssetDatabase.GetAssetPath(part));
            }
            Assert.AreEqual(PlanetBake.MapSize, earth.Map.width);
            Assert.Greater(earth.Map.mipmapCount, 1);
            Assert.AreEqual(PlanetImporter.Format(EditorUserBuildSettings.activeBuildTarget), earth.Map.format);
            Assert.IsTrue(earth.Map.isDataSRGB);
            Assert.IsFalse(earth.Map.isReadable || earth.Ground.isReadable || earth.Clouds.isReadable, "They would be in memory twice");
        }

        [TestCase(BuildTarget.Android, TextureFormat.ASTC_6x6)]
        [TestCase(BuildTarget.iOS, TextureFormat.ASTC_6x6)]
        [TestCase(BuildTarget.StandaloneWindows64, TextureFormat.BC7)]
        public void TheMapIsCompressedAsThePlatformReadsIt(BuildTarget platform, TextureFormat format)
        {
            Assert.AreEqual(format, PlanetImporter.Format(platform));
        }

        // When this fails after a change of the bake, the version of the importer has to go up.
        [Test]
        public void WhatWasImportedIsWhatTheBakeMakesNow()
        {
            var (earth, fresh) = (AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth), Bake(size: PlanetBake.MapSize));
            Assert.AreEqual(fresh.Highest, earth.Highest);
            CollectionAssert.AreEqual(Drawn(fresh.Ground), Drawn(earth.Ground));
            CollectionAssert.AreEqual(Drawn(fresh.Clouds), Drawn(earth.Clouds));
            RequireBc7(earth.Map);
            for (var side = 0; side < 6; side++)
            {
                // Compressed, so nearly the same. One bad block would hide in the average. The limits are a little above what BC7
                // makes of the pale line along a coast, where three colours meet in a block.
                foreach (var (mip, average, most, block) in new[] { (0, 0.5f, 72, 34), (4, 6, 110, 49) })
                {
                    var apart = Apart(fresh.Map.GetPixelData<Color32>(mip, (CubemapFace)side).ToArray(), Read(earth.Map, side, mip));
                    var worstBlock = WorstBc7Block(apart, earth.Map.width >> mip);
                    TestContext.WriteLine($"Side {side}, level {mip}: {apart.Average():0.00}, at most {apart.Max()}");
                    Assert.Less(apart.Average(), average, $"Side {side}, level {mip}");
                    Assert.Less(apart.Max(), most, $"Side {side}, level {mip}");
                    Assert.Less(worstBlock, block, $"Worst block on side {side}, level {mip}");
                }
            }

            // From the graphics card, because the import keeps no other copy.
            byte[] Drawn(Mesh mesh)
            {
                using var points = mesh.GetVertexBuffer(0);
                using var corners = mesh.GetIndexBuffer();
                var (some, others) = (new byte[points.count * points.stride], new byte[corners.count * corners.stride]);
                points.GetData(some);
                corners.GetData(others);
                return some.Concat(others).ToArray();
            }
        }

        // Typed in, so that another machine or a change nobody meant shows.
        [TestCase(0, 60, 90, 221, 170, 101, 255)]
        [TestCase(1, 190, 70, 29, 79, 137, 20)]
        [TestCase(2, 100, 140, 234, 241, 247, 255)]
        [TestCase(3, 150, 120, 234, 241, 247, 255)]
        [TestCase(4, 70, 180, 239, 206, 149, 255)]
        [TestCase(5, 200, 60, 32, 87, 151, 20)]
        public void TheEarthIsTheSameOnEveryMachine(int side, int column, int row, int red, int green, int blue, int alpha)
        {
            var texel = Texels(Small)[(side * Small + row) * Small + column];
            Assert.AreEqual((red, green, blue, alpha), ((int)texel.r, (int)texel.g, (int)texel.b, (int)texel.a));
        }

        [TestCase(40, -100, "North America")]
        [TestCase(-10, -55, "South America")]
        [TestCase(22, 10, "The Sahara")]
        [TestCase(-20, 24, "Southern Africa")]
        [TestCase(50, 20, "Europe")]
        [TestCase(60, 95, "Siberia")]
        [TestCase(22, 79, "India")]
        [TestCase(-25, 134, "Australia")]
        public void LandIsWhereTheEarthHasIt(double latitude, double longitude, string name)
        {
            Assert.Greater(At(latitude, longitude).Land, 0.3f, name);
        }

        [TestCase(0, -150, "The Pacific")]
        [TestCase(30, -45, "The Atlantic")]
        [TestCase(-25, 80, "The Indian Ocean")]
        [TestCase(-55, 20, "The Southern Ocean")]
        [TestCase(-20, 5, "Between Africa and South America")]
        public void SeaIsWhereTheEarthHasIt(double latitude, double longitude, string name)
        {
            var point = At(latitude, longitude);
            Assert.Less(point.Land, -0.3f, name);
            // Outside Burst the rounding of an edge leaves 0.00000003.
            Assert.AreEqual(0, point.Height, 1e-6f, name);
        }

        [Test]
        public void ThePolesAreIceAndTheHimalayasTheHighest()
        {
            Assert.Greater(At(90, 0).Ice, 1);
            Assert.Greater(At(-90, 0).Ice, 1);
            Assert.Less(At(0, 0).Ice, -1);
            Assert.Greater(At(31, 83).Mountain, At(46, 8).Mountain);
            Assert.Greater(At(46, 8).Mountain, 0.2f);
        }

        // The camera keeps this far out, whatever the planet looks like.
        [Test]
        public void NothingOnTheEarthReachesTheCamera()
        {
            var earth = Bake();
            Assert.LessOrEqual(earth.Highest, 18.85f);
            Assert.AreEqual(18.85f, PlanetBake.MostHigh * earth.Radius, 0.001f);
            foreach (var radius in new[] { 5f, 17f, 50f })
            {
                // The camera cuts off what is nearer than this, in the corners of a wide screen.
                Assert.Less(PlanetBake.MostHigh * radius + 0.55f, FlightLook.Clearance(radius), $"Radius {radius}");
            }
            Assert.Greater(earth.Highest, earth.Radius + 1, "It has mountains");
            var drawn = earth.Ground.vertices.Concat(earth.Clouds.vertices).Max(point => point.magnitude) * 2 * earth.Radius;
            Assert.LessOrEqual(drawn, earth.Highest + 0.001f);
        }

        [Test]
        public void APlanetThatReachesTheCameraIsRefused()
        {
            var definition = Definition();
            definition.Look.LandHigh = 1;
            StringAssert.Contains("or the camera could get into it", Assert.Throws<FormatException>(() => PlanetBake.Bake(definition, Small)).Message);
        }

        // On some of these balls a corner that moves onto a coast would fold a triangle over.
        [TestCase(34)]
        [TestCase(36)]
        [TestCase(50)]
        [TestCase(80)]
        public void TheGroundHasNoGapsAndFacesOut(double ball)
        {
            var definition = Definition();
            definition.Ball = ball;
            var ground = Bake(definition).Ground;
            var (points, corners) = (ground.vertices, ground.triangles);
            Assert.AreEqual(12 * PlanetBake.Cells * PlanetBake.Cells, corners.Length / 3);
            var edges = new HashSet<(int, int)>();
            for (var i = 0; i < corners.Length; i += 3)
            {
                var (a, b, c) = (corners[i], corners[i + 1], corners[i + 2]);
                Assert.Greater(Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), points[a]), 0, $"Triangle {i / 3}");
                Assert.IsTrue(edges.Add((a, b)) && edges.Add((b, c)) && edges.Add((c, a)), $"Triangle {i / 3}");
            }
            Assert.IsTrue(edges.All(edge => edges.Contains((edge.Item2, edge.Item1))));
            // Otherwise the sun lights the wrong side of it.
            var normals = ground.normals;
            for (var i = 0; i < points.Length; i++)
            {
                Assert.Greater(Vector3.Dot(normals[i], points[i].normalized), 0.2f, $"Corner {i}");
            }
        }

        // The edges of a cube map as graphics cards join its sides: L and R are the first and the last column, T and B the first
        // and the last row. Turned edges run against each other.
        [TestCase(0, 'L', 4, 'R', false)]
        [TestCase(0, 'R', 5, 'L', false)]
        [TestCase(1, 'R', 4, 'L', false)]
        [TestCase(1, 'L', 5, 'R', false)]
        [TestCase(0, 'T', 2, 'R', true)]
        [TestCase(0, 'B', 3, 'R', false)]
        [TestCase(1, 'T', 2, 'L', false)]
        [TestCase(1, 'B', 3, 'L', true)]
        [TestCase(4, 'T', 2, 'B', false)]
        [TestCase(4, 'B', 3, 'T', false)]
        [TestCase(5, 'T', 2, 'T', true)]
        [TestCase(5, 'B', 3, 'B', true)]
        public void TheMapHasNoSeam(int side, char edge, int other, char otherEdge, bool turned)
        {
            Assert.Less(Along(Small, (one, two) => math.distance(Direction(one), Direction(two))).Max(), 2.1f / Small);

            // And the finished colours, as they come out of the import.
            var map = AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth).Map;
            RequireBc7(map);
            var (here, there) = (Read(map, side), Read(map, other));
            var apart = Along(map.width, (one, two) => Apart(here[one.Row * map.width + one.Column], there[two.Row * map.width + two.Column])).ToArray();
            TestContext.WriteLine($"{apart.Average():0.00}, at most {apart.Max()}");
            Assert.Less(apart.Average(), 4);

            IEnumerable<float> Along(int size, Func<(int Side, int Column, int Row), (int Side, int Column, int Row), float> compare)
            {
                return Enumerable.Range(0, size).Select(i => compare(Texel(side, edge, i, size - 1), Texel(other, otherEdge, turned ? size - 1 - i : i, size - 1)));
            }

            (int Side, int Column, int Row) Texel(int face, char rim, int at, int last)
            {
                return rim switch { 'L' => (face, 0, at), 'R' => (face, last, at), 'T' => (face, at, 0), _ => (face, at, last) };
            }

            float3 Direction((int Side, int Column, int Row) at)
            {
                return PlanetGrid.Texel(at.Side, at.Column, at.Row, Small);
            }
        }

        [Test]
        public void ColoursAreStoredAsPicturesStoreThem()
        {
            for (var i = 0; i <= 1000; i++)
            {
                Assert.AreEqual(Mathf.LinearToGammaSpace(i / 1000f), PlanetPaint.Stored(i / 1000f).x, 0.0005f, $"{i / 1000f}");
            }
        }

        [Test]
        public void OnlyOpenWaterIsGlazed()
        {
            var paint = PlanetPaint.From(Definition().Colors);
            var (land, sea, ice) = (Point(2, -5), Point(-2, -5), Point(-2, 1));
            Assert.AreEqual(1, paint.At(land, 0.02f).w);
            Assert.AreEqual(PlanetPaint.Glazed, paint.At(sea, 0.02f).w, 0.0001f);
            Assert.AreEqual(1, paint.At(ice, 0.02f).w);
            Same(paint.Plain(land, 0.02f), paint.At(land, 0.02f).xyz);
            Same(paint.Land, paint.Plain(land, 0.02f));
            Same(paint.Sea, paint.Plain(sea, 0.02f));
            Same(paint.Ice, paint.Plain(ice, 0.02f));

            void Same(float3 one, float3 other)
            {
                Assert.Less(math.distance(one, other), 1e-5f);
            }

            PlanetPoint Point(float way, float frost)
            {
                return new PlanetPoint { Land = way, Ice = frost, Wood = -5, Dry = -5 };
            }
        }

        // Where graphics cards look: the middle of a side, where its columns go and where its first row is.
        [TestCase(0, "+x", "-z", "+y")]
        [TestCase(1, "-x", "+z", "+y")]
        [TestCase(2, "+y", "+x", "-z")]
        [TestCase(3, "-y", "+x", "+z")]
        [TestCase(4, "+z", "+x", "+y")]
        [TestCase(5, "-z", "-x", "+y")]
        public void TheSidesOfTheMapLieWhereGraphicsCardsLookForThem(int side, string middle, string right, string up)
        {
            Assert.Greater(Along(128, 128, middle), 0.99f);
            Assert.Greater(Along(255, 128, right), 0.7f);
            Assert.Less(Along(0, 128, right), -0.7f);
            Assert.Greater(Along(128, 0, up), 0.7f);
            Assert.Less(Along(128, 255, up), -0.7f);

            float Along(int column, int row, string axis)
            {
                return PlanetGrid.Texel(side, column, row, 256)["xyz".IndexOf(axis[1])] * (axis[0] == '-' ? -1 : 1);
            }
        }

        [Test]
        public void TheCloudsStayLight()
        {
            var clouds = Bake().Clouds;
            Assert.LessOrEqual(clouds.triangles.Length / 3, 5000);
            var (points, corners) = (clouds.vertices, clouds.triangles);
            Assert.IsTrue(points.All(point => math.all(math.isfinite((float3)point))));
            Assert.IsTrue(clouds.normals.All(normal => math.abs(normal.magnitude - 1) < 0.001f));
            Assert.IsTrue(corners.All(corner => corner < points.Length));
        }

        private BakedPlanet Bake(PlanetDefinition definition = null, int size = Small)
        {
            var planet = PlanetBake.Bake(definition ?? Definition(), size);
            _made.AddRange(new Object[] { planet, planet.Ground, planet.Clouds, planet.Map });
            return planet;
        }

        private static void RequireBc7(Cubemap map)
        {
            if (map.format != TextureFormat.BC7)
            {
                Assert.Ignore($"Map error limits are measured for BC7; this target imports {map.format}.");
            }
        }

        private static float WorstBc7Block(float[] errors, int width)
        {
            const int Side = 4;
            var across = width / Side;
            var totals = new float[errors.Length / (Side * Side)];
            for (var i = 0; i < errors.Length; i++)
            {
                totals[i / width / Side * across + i % width / Side] += errors[i];
            }
            return totals.Max() / (Side * Side);
        }

        // In the value that differs most.
        private static float Apart(Color32 one, Color32 other)
        {
            return math.cmax(math.abs(new int4(one.r, one.g, one.b, one.a) - new int4(other.r, other.g, other.b, other.a)));
        }

        private static float[] Apart(Color32[] ones, Color32[] others)
        {
            Assert.AreEqual(ones.Length, others.Length);
            return ones.Zip(others, Apart).ToArray();
        }

        // One side of a map that only the graphics card has.
        private Color32[] Read(Cubemap map, int side, int mip = 0)
        {
            // By way of a flat picture, because only those can be drawn and read back.
            var flat = new Texture2D(map.width >> mip, map.width >> mip, map.format, false);
            var plain = new Texture2D(flat.width, flat.height, TextureFormat.RGBA32, false);
            var target = RenderTexture.GetTemporary(flat.width, flat.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _made.AddRange(new Object[] { flat, plain });
            Graphics.CopyTexture(map, side, mip, flat, 0, 0);
            var before = RenderTexture.active;
            Graphics.Blit(flat, target);
            RenderTexture.active = target;
            plain.ReadPixels(new Rect(0, 0, flat.width, flat.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            return plain.GetPixels32();
        }

        private Color32[] Texels(int size)
        {
            return PlanetBake.Texels(EarthHeight(), PlanetPaint.From(Definition().Colors), size).Texels;
        }

        private PlanetPoint At(double latitude, double longitude)
        {
            return EarthHeight().At(PlanetBake.Direction(new[] { latitude, longitude }, "Place"));
        }

        private PlanetHeight EarthHeight()
        {
            var definition = Definition();
            var radius = (float)definition.Ball / 2;
            var height = PlanetBake.Height(definition.Look, radius);
            (height.Continents, height.Woods, height.DryLands) = (Forms("continent"), Forms("wood"), Forms("dry"));
            (height.Ices, height.Mountains) = (Forms("ice"), Forms("mountain"));
            return height;

            NativeArray<PlanetForm> Forms(string tag)
            {
                var forms = definition.Shapes.Where(shape => shape.Tag == tag).Select(shape => PlanetBake.Form(shape, radius)).ToArray();
                _forms.Add(new NativeArray<PlanetForm>(forms, Allocator.TempJob));
                return _forms[^1];
            }
        }

        private delegate void Change(ref PlanetEffects effects);

        private static float Off(Color one, Color other)
        {
            return Mathf.Max(Mathf.Abs(one.r - other.r), Mathf.Abs(one.g - other.g), Mathf.Abs(one.b - other.b));
        }

        private static int Changed(Color[] one, Color[] other)
        {
            return one.Zip(other, Off).Count(off => off > 0.02f);
        }

        // The ground of the imported Earth on a stage of its own, with the sun behind the camera.
        private sealed class View : IDisposable
        {
            private const int Size = 200;

            private readonly Scene _stage = EditorSceneManager.NewPreviewScene();
            private readonly RenderTexture _target = new(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            private readonly Texture2D _picture = new(Size, Size, TextureFormat.RGBA32, false);
            private readonly Camera _eye;
            private readonly Light _sun;
            private readonly MaterialPropertyBlock _light = new();
            private readonly MeshRenderer _ground;
            private readonly MeshRenderer _sheet;
            private readonly Material _marked = new(Shader.Find("UI/Default"));
            private Color[] _drawn;

            public View()
            {
                var earth = AssetDatabase.LoadAssetAtPath<BakedPlanet>(Earth);
                _eye = Stand<Camera>();
                (_eye.scene, _eye.targetTexture, _eye.fieldOfView) = (_stage, _target, 40);
                (_eye.clearFlags, _eye.backgroundColor) = (CameraClearFlags.SolidColor, Color.black);
                _sun = Stand<Light>();
                (_sun.type, _sun.intensity) = (LightType.Directional, 2);
                _ground = Stand<MeshRenderer>();
                _ground.sharedMaterial = earth.GroundMaterial;
                _ground.gameObject.AddComponent<MeshFilter>().sharedMesh = earth.Ground;
                _ground.transform.localScale = 34 * Vector3.one;
                _marked.SetFloat("_Stencil", 1);
                _marked.SetFloat("_StencilReadMask", 1);
                _marked.SetFloat("_StencilComp", (float)CompareFunction.Equal);
                _sheet = Stand<MeshRenderer>();
                _sheet.sharedMaterial = _marked;
                _sheet.gameObject.AddComponent<MeshFilter>().sharedMesh = UnityEngine.Resources.GetBuiltinResource<Mesh>("Quad.fbx");
                _sheet.transform.localScale = 100 * Vector3.one;
            }

            public void Dispose()
            {
                _eye.targetTexture = null;
                EditorSceneManager.ClosePreviewScene(_stage);
                Object.DestroyImmediate(_target);
                Object.DestroyImmediate(_picture);
                Object.DestroyImmediate(_marked);
            }

            // Seen from above this place.
            internal Color[] Draw(double latitude, double longitude, float shadow = 0, bool sheet = false)
            {
                var toward = Toward(latitude, longitude);
                _eye.transform.SetPositionAndRotation(60 * toward, Quaternion.LookRotation(-toward));
                _sheet.enabled = sheet;
                _sheet.transform.SetPositionAndRotation(25 * toward, Quaternion.LookRotation(-toward));
                _sun.transform.rotation = Quaternion.LookRotation(-toward);
                Vector4 sun = 600 * toward;
                sun.w = 2;
                Vector4 moon = 100 * toward;
                moon.w = shadow;
                _light.SetVector("_SolarLight", sun);
                _light.SetVector("_SolarOccluder", moon);
                _ground.SetPropertyBlock(_light);
                _eye.Render();
                var before = RenderTexture.active;
                RenderTexture.active = _target;
                _picture.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
                RenderTexture.active = before;
                return _drawn = _picture.GetPixels();
            }

            internal int Pixel(double latitude, double longitude)
            {
                var point = _eye.WorldToScreenPoint(17 * Toward(latitude, longitude));
                return (int)point.y * Size + (int)point.x;
            }

            internal Color At(double latitude, double longitude)
            {
                return _drawn[Pixel(latitude, longitude)];
            }

            private static Vector3 Toward(double latitude, double longitude)
            {
                return PlanetBake.Direction(new[] { latitude, longitude }, "Place");
            }

            private T Stand<T>() where T : Component
            {
                var stand = new GameObject(typeof(T).Name);
                SceneManager.MoveGameObjectToScene(stand, _stage);
                return stand.AddComponent<T>();
            }
        }

        private static PlanetDefinition Definition()
        {
            return PlanetDefinition.Read(File.ReadAllText(Earth));
        }

        private static string Text(string shapes, string clouds)
        {
            return "{\"Version\":1,\"Id\":\"a\",\"Ball\":34,\"Look\":{\"LandRound\":0.5}," + Colors + ",\"Shapes\":[" + shapes + "],\"Clouds\":[" + clouds + "]}";
        }
    }
}
