using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Editor;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests
{
    public class PlanetTests
    {
        private const string Earth = "Assets/Planets/planet.earth.planet";
        private const string Land = "{\"Tag\":\"continent\",\"Place\":[0,0],\"Size\":9}";
        private const string Cloud = "{\"Bank\":1,\"Place\":[0,0],\"Size\":2,\"Up\":1}";

        private readonly List<Object> _made = new();
        private readonly List<NativeArray<PlanetForm>> _forms = new();

        [TearDown]
        public void ThrowAway()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
            _forms.ForEach(forms => forms.Dispose());
            _forms.Clear();
        }

        [TestCase("{\"Version\":2,\"Rings\":1}", "planet definitions of version 1, not 2")]
        [TestCase("{\"Version\":1,\"Rings\":1}", "Rings")]
        [TestCase("{\"Version\":1,\"Look\":{\"Shine\":1}}", "Look.Shine")]
        [TestCase("{\"Version\":1,\"Look\":[1]}", "Look is not what belongs there")]
        [TestCase("{\"Version\":1,\"Shapes\":[{\"Place\":[1,2,3]}]}", "2 is the most")]
        public void ATextThatIsNoPlanetIsRefusedWithAReason(string text, string reason)
        {
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PlanetDefinition.Read(text)).Message);
        }

        [TestCase("{\"Tag\":\"lake\",\"Place\":[0,0],\"Size\":9}", Cloud, "tag lake")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[91,0],\"Size\":9}", Cloud, "latitude")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0],\"Size\":9}", Cloud, "a latitude and a longitude")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0]}", Cloud, "Size")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"To\":[0,0],\"Size\":9}", Cloud, "ends of a long shape")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"To\":[0,180],\"Size\":9}", Cloud, "ends of a long shape")]
        [TestCase("{\"Tag\":\"continent\",\"Place\":[0,0],\"Size\":9,\"High\":1}", Cloud, "Only a mountain")]
        [TestCase("{\"Tag\":\"continent\",\"Does\":\"cut\",\"Place\":[0,0],\"Size\":9}", Cloud, "can only be added")]
        [TestCase(Land + ",{\"Tag\":\"mountain\",\"Place\":[0,0],\"Size\":2,\"High\":9}", Cloud, "High")]
        [TestCase("{\"Tag\":\"ice\",\"Place\":[90,0],\"Size\":9}", Cloud, "continent")]
        [TestCase(Land, "", "Clouds")]
        public void APlanetThatCannotBeMadeIsRefusedAndLeavesNothingBehind(string shapes, string clouds, string reason)
        {
            var before = UnityEngine.Resources.FindObjectsOfTypeAll<BakedPlanet>().Length;
            var definition = PlanetDefinition.Read(Text(shapes, clouds));
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PlanetBake.Bake(definition)).Message);
            Assert.AreEqual(before, UnityEngine.Resources.FindObjectsOfTypeAll<BakedPlanet>().Length);
        }

        [Test]
        public void TheSameFileGivesTheSamePlanet()
        {
            var (one, other) = (Bake(), Bake());
            CollectionAssert.AreEqual(one.Ground.vertices, other.Ground.vertices);
            CollectionAssert.AreEqual(one.Ground.normals, other.Ground.normals);
            CollectionAssert.AreEqual(one.Ground.triangles, other.Ground.triangles);
            CollectionAssert.AreEqual(one.Clouds.vertices, other.Clouds.vertices);
            CollectionAssert.AreEqual(PlanetBake.Texels(EarthHeight()).Texels, PlanetBake.Texels(EarthHeight()).Texels);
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
            Assert.IsFalse(earth.Map.isReadable, "It would be in memory twice");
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
            Assert.AreEqual(0, point.Height, name);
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
            Assert.LessOrEqual(earth.Highest, FlightLook.Clear * earth.Radius - 0.15f);
            Assert.Greater(earth.Highest, earth.Radius + 1, "It has mountains");
            var drawn = earth.Ground.vertices.Concat(earth.Clouds.vertices).Max(point => point.magnitude) * 2 * earth.Radius;
            Assert.LessOrEqual(drawn, earth.Highest + 0.05f);
        }

        [Test]
        public void TheGroundHasNoGapsAndFacesOut()
        {
            var ground = Bake().Ground;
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

        // Neighbours along the edges of the cube are as alike as neighbours inside a side.
        [Test]
        public void TheMapHasNoSeams()
        {
            const int size = PlanetBake.MapSize;
            var (texels, _) = PlanetBake.Texels(EarthHeight());
            var rim = Enumerable.Range(0, texels.Length).Where(OnRim).Select(index => (Toward: Toward(index), Texel: texels[index])).ToArray();
            var pairs = 0;
            for (var i = 0; i < rim.Length; i++)
            {
                for (var j = i + 1; j < rim.Length; j++)
                {
                    if (math.distancesq(rim[i].Toward, rim[j].Toward) > 2.2f * 2.2f / (size * size))
                    {
                        continue;
                    }
                    pairs++;
                    Assert.Less(math.abs(rim[i].Texel.r - rim[j].Texel.r), 32, $"{rim[i].Toward}");
                }
            }
            Assert.Greater(pairs, 12 * size);

            bool OnRim(int index)
            {
                var (column, row) = (index % size, index / size % size);
                return column is 0 or size - 1 || row is 0 or size - 1;
            }

            float3 Toward(int index)
            {
                return PlanetGrid.Texel(index / (size * size), index % size, index / size % size, size);
            }
        }

        // What the graphics card finds in a direction is what was baked for it.
        [Test]
        public void TheSidesOfTheMapLieWhereGraphicsCardsLookForThem()
        {
            Assert.Greater(PlanetGrid.Texel(0, 0, 128, 256).z, 0.7f);
            Assert.Greater(PlanetGrid.Texel(0, 128, 0, 256).y, 0.7f);
            Assert.Greater(PlanetGrid.Texel(2, 128, 255, 256).z, 0.7f);
            Assert.Greater(PlanetGrid.Texel(3, 128, 0, 256).z, 0.7f);
            Assert.Greater(PlanetGrid.Texel(4, 255, 128, 256).x, 0.7f);
            Assert.Less(PlanetGrid.Texel(5, 255, 128, 256).x, -0.7f);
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

        private BakedPlanet Bake()
        {
            var planet = PlanetBake.Bake(Definition());
            _made.AddRange(new Object[] { planet, planet.Ground, planet.Clouds, planet.Map });
            return planet;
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

        private static PlanetDefinition Definition()
        {
            return PlanetDefinition.Read(File.ReadAllText(Earth));
        }

        private static string Text(string shapes, string clouds)
        {
            return "{\"Version\":1,\"Id\":\"a\",\"Ball\":34,\"Look\":{\"LandRound\":0.5},\"Shapes\":[" + shapes + "],\"Clouds\":[" + clouds + "]}";
        }
    }
}
