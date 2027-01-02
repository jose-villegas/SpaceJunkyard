using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard
{
    // The yard is built from parts alone, and nothing in it floats.
    public class YardTests
    {
        private const string Bay = "Assets/Yards/yard.bay.yard";
        private const string Kit = "Assets/Kit";
        // The block fits within the 1.45 unit reach, corners included.
        private const string Block = "{\"Id\":\"block\",\"Name\":\"first\"}";
        private const string Zone = "\"Zone\":{\"Reach\":[5.6,2.5,5.5],\"Air\":1.5},";

        private readonly List<BakedPart> _made = new();

        [TearDown]
        public void ThrowAway()
        {
            _made.ForEach(UnityEngine.Object.DestroyImmediate);
            _made.Clear();
        }

        [TestCase("missing", "There is no part missing.")]
        [TestCase("frame.block", "Parts[0]: frame.block bounds enter the building zone by 12.5425 units.")]
        public void AReadableYardWithAnInvalidPartStopsTheBuild(string id, string reason)
        {
            const string folder = "Assets/YardImportTest";
            const string path = folder + "/test.yard";
            AssetDatabase.CreateFolder("Assets", "YardImportTest");
            try
            {
                File.WriteAllText(path, "{\"Version\":1,\"Id\":\"test\",\"Picture\":{\"Middle\":[0,0],\"Size\":[50,50]}," +
                    Zone + $"\"Parts\":[{{\"Id\":\"{id}\"}}]}}");
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<TextAsset>(path));
                StringAssert.Contains(reason, Assert.Throws<BuildFailedException>(PartBuildCheck.Check).Message);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [TestCase("")]
        [TestCase("{\"Middle\":[0],\"Size\":[116,50]}")]
        [TestCase("{\"Middle\":[0,0],\"Size\":[116,0]}")]
        [TestCase("{\"Middle\":[4,0],\"Size\":[32,50]}")]
        public void TheWidePictureMustContainTheSharpOne(string picture)
        {
            var yard = picture.Length == 0 ? new YardDefinition() : YardDefinition.Read($"{{\"Version\":1,\"Picture\":{picture}}}");
            Assert.Throws<FormatException>(() => YardImporter.BoundsOf(yard));
        }

        [Test]
        public void BothPicturesPutThePlatformInTheSamePlace()
        {
            var bounds = YardImporter.BoundsOf(ReadBay());
            var mapping = YardDock.Mapping(bounds);
            foreach (var point in new[] { Vector2.zero, YardDock.Size / 2, -YardDock.Size / 2 })
            {
                var wide = new Vector2((point.x - bounds.x) / bounds.z, (point.y - bounds.y) / bounds.w);
                var sharp = new Vector2(wide.x * mapping.x + mapping.z, wide.y * mapping.y + mapping.w);
                Assert.Less(Vector2.Distance(point, Vector2.Scale(sharp, YardDock.Size)), 0.0001f);
            }
        }

        [Test]
        public void EveryYardHasRoomForTheCurrentBuildAreaAndHangsTogether()
        {
            var parts = YardCheck.AllParts();
            var paths = Directory.GetFiles("Assets", "*.yard", SearchOption.AllDirectories);
            Assert.IsNotEmpty(paths);
            foreach (var path in paths)
            {
                var yard = YardDefinition.Load(path, parts);
                // Placement still uses four units of the first yard's five.
                var expected = ShipBlueprint.Reach;
                expected.y += 0.5f;
                Assert.AreEqual(expected, YardCheck.BuildArea(yard), path);
            }
        }

        [Test]
        public void AZoneNeedsAnAreaAndAir()
        {
            Assert.Throws<FormatException>(() => YardCheck.BuildArea(new YardDefinition()));
            var yard = ReadBay();
            yard.Zone.Air = 0;
            Assert.Throws<FormatException>(() => YardCheck.BuildArea(yard));
        }

        [TestCase("0,0,0", true)]
        [TestCase("0,13,-24", true)]
        [TestCase("0,0,24", false)]
        [TestCase("0,-4,0", false)]
        [TestCase("0,23,0", false)]
        [TestCase("0,17,0", true)]
        public void TheZoneIncludesTheViewAndEndsAtTheDeck(string position, bool blocked)
        {
            var problems = Problems($"{{\"Id\":\"block\",\"Position\":[{position}]}}", "", false);
            Assert.AreEqual(blocked, problems.Count != 0);
            if (blocked)
            {
                StringAssert.StartsWith("Parts[0]: block bounds enter the building zone by ", problems.Single());
            }
        }

        [Test]
        public void ARowCanCrossTheZoneEvenWhenItsMiddleIsOutside()
        {
            const string row = "\"Position\":[13,0,0],\"Repeat\":3,\"Step\":[2.4,0,0]";
            var problems = Problems($"{{\"Id\":\"block\",{row}}}", "", false);
            StringAssert.Contains("building zone", problems.Single());
            CollectionAssert.IsEmpty(Problems($"{{\"Id\":\"block\",{row},\"Support\":\"Arm\"}}", "", false));
            StringAssert.Contains("Support", Problems("{\"Id\":\"block\",\"Support\":\"House\"}", "", false).Single());
        }

        [Test]
        public void EveryPartOfTheKitIsInTheYard()
        {
            CollectionAssert.IsSubsetOf(KitIds(), ReadBay().Parts.Select(entry => entry.Id));
        }

        // The picture has the light of this lamp in it, and the game draws the shadow that the ship throws in it.
        [Test]
        public void TheKeyLampIsWhereTheGameThrowsTheShadowFrom()
        {
            var yard = ReadBay();
            var name = yard.Lamps.Single(lamp => lamp.Key == 1).On;
            var entry = yard.Parts.Single(part => part.Name == name);
            var baked = AssetDatabase.LoadAssetAtPath<BakedPart>($"{Kit}/{entry.Id}.part");
            var way = (Vector3)baked.Out;
            var glass = baked.Shapes.Max(shape => Vector3.Dot(shape.Place, way) + shape.Round + Mathf.Abs(Vector3.Dot(shape.Inner, way)));
            var turn = new Quaternion((float)entry.Rotation[0], (float)entry.Rotation[1], (float)entry.Rotation[2], (float)entry.Rotation[3]);
            var place = new Vector3((float)entry.Position[0], (float)entry.Position[1], (float)entry.Position[2]);
            var light = Quaternion.Euler(0, -(float)yard.Turn, 0) * (place + turn * way * (glass * (float)entry.Scale));
            Assert.Less(Vector3.Distance(light, YardDock.Lamp), 0.05f);
        }

        // It hangs over the yard as one file says. A small one is as bright below as all its light in one point: this strength
        // through the square of the distance, times what holding it together gives.
        [TestCase(60, 1)]
        [TestCase(15, 10.4969)]
        public void TheShipGetsTheLightFromAboveAsTheYardSays(double half, double held)
        {
            const float High = 50;
            var yard = ReadBay();
            (yard.Air, yard.Turn) = (null, 90);
            yard.Overhead = new YardOverhead { Light = "studio", Strength = 1000, Middle = new double[] { 0, High, 0 }, Size = new[] { 1.2, 0.5 }, Half = half };
            var light = YardOverheadLight.OnShip(yard, new float3(1, 0.5f, 0));
            var expected = (float)(1000 * held / (High * High));
            Assert.Less(math.distance(new float3(1, 0.5f, 0) * expected, light.Light), expected * 0.002f);
            Assert.Less(math.distance(new float3(0, 1, 0), light.Way), 0.0001f);
            Assert.AreEqual(Mathf.Sqrt((1.2f * 1.2f + 0.5f * 0.5f) / 6) / High, light.Spread, 0.0001f);
            // A quarter turn puts what lies along x of the yard along z of the dock.
            yard.Overhead.Middle = new double[] { -High, High, 0 };
            var beside = YardOverheadLight.OnShip(yard, 1);
            Assert.Less(math.distance(math.normalize(new float3(0, 1, -1)), beside.Way), 0.001f);
            Assert.Less(beside.Light.x, light.Light.x);
        }

        [Test]
        public void HazeTakesLessOfTheLightFromAboveTheMoreItThrowsOnwards()
        {
            var yard = ReadBay();
            float Light()
            {
                return YardOverheadLight.OnShip(yard, 1).Light.x;
            }
            var hazy = Light();
            yard.Air.Forward = 0;
            Assert.Less(Light(), hazy * 0.9f);
            yard.Air = null;
            Assert.Greater(Light(), hazy * 1.2f);
        }

        [TestCase("\"Light\":\"green\",\"Strength\":1,\"Middle\":[0,9,0],\"Size\":[1,1],\"Half\":15", "The yard has no light green.")]
        [TestCase("\"Light\":\"warm\",\"Middle\":[0,9,0],\"Size\":[1,1],\"Half\":15", "It needs a Strength.")]
        [TestCase("\"Light\":\"warm\",\"Strength\":1,\"Middle\":[0,0.4,0],\"Size\":[1,1],\"Half\":15", "It has to hang above every part of the yard.")]
        [TestCase("\"Light\":\"warm\",\"Strength\":1,\"Middle\":[0,9,0],\"Size\":[1],\"Half\":15", "Size needs two positive numbers.")]
        [TestCase("\"Light\":\"warm\",\"Strength\":1,\"Middle\":[0,9,0],\"Size\":[1,1],\"Half\":70", "Half goes from 2 to 60 degrees.")]
        public void ALightFromAboveThatDoesNotFitSaysWhy(string light, string problem)
        {
            Assert.AreEqual("Overhead: " + problem, Problems(Block, "", true, $",\"Overhead\":{{{light}}}").Single());
        }

        // They are only for show until one gets a place in the catalogue.
        [Test]
        public void TheKitReachesNeitherTheCatalogueNorADesign()
        {
            var modules = Resources.Load<ShipCatalog>("Modules").Modules.ToArray().Select(module => module.Id);
            var sold = Resources.LoadAll<BakedPart>("Parts").Select(part => part.name);
            var kit = KitIds();
            Assert.IsNotEmpty(kit);
            CollectionAssert.IsEmpty(kit.Intersect(modules.Concat(sold)));
            foreach (var id in kit)
            {
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<BakedPart>($"{Kit}/{id}.part"), id);
                Assert.IsFalse(PartLibrary.TryFind(id, out _), id);
            }
        }

        [TestCase("{\"Version\":2}", "yard definitions of version 1, not 2")]
        [TestCase("{\"Version\":1,\"Shapes\":[]}", "Shapes")]
        [TestCase("{\"Version\":1,\"Lamps\":[{\"Position\":[0,0,0]}]}", "Lamps[0].Position")]
        public void ATextThatIsNoYardIsRefusedWithAReason(string text, string reason)
        {
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => YardDefinition.Read(text)).Message);
        }

        // Of two heaps the smaller one hangs. In the last case that is the first block, below the two that touch.
        [TestCase("{\"Id\":\"nothing\"}", "Parts[1]: There is no part nothing.")]
        [TestCase("{\"Id\":\"block\",\"Tint\":\"pink\"}", "Parts[1]: The yard has no tint pink.")]
        [TestCase("{\"Id\":\"block\",\"Name\":\"first\"}", "Two parts are called first.")]
        [TestCase("{\"Id\":\"block\",\"Rotation\":[0,1,0,1]}", "Parts[1]: A Rotation has a length of 1.")]
        [TestCase("{\"Id\":\"block\",\"Rotation\":[0,0.0998334,0,0.9950042]}", "Parts[1]: It is askew and does not say OffAxis.")]
        [TestCase("{\"Id\":\"block\",\"Repeat\":2}", "Parts[1]: Copies need a Step")]
        [TestCase("{\"Id\":\"block\",\"Step\":[1,0,0]}", "Parts[1]: Copies need a Step")]
        [TestCase("{\"Id\":\"block\",\"Scale\":9}", "Parts[1]: A Scale")]
        [TestCase("{\"Id\":\"block\",\"Position\":[0,1.01,0]}", "Parts[1]: block hangs in the air, with 1 shapes in all.")]
        [TestCase("{\"Id\":\"block\",\"Position\":[0,2,0],\"Repeat\":2,\"Step\":[2,0,0]}", "Parts[0]: block hangs in the air, with 1 shapes in all.")]
        public void AYardWithAPartThatDoesNotFitNamesIt(string part, string problem)
        {
            StringAssert.StartsWith(problem, Problems($"{Block},{part}", "").Single());
        }

        // Beside, on top, half as large, a quarter turn, and askew on purpose.
        [TestCase("\"Position\":[2.4,0,0]")]
        [TestCase("\"Position\":[0,1.003,0]")]
        [TestCase("\"Position\":[0,0.75,0],\"Scale\":0.5")]
        [TestCase("\"Position\":[0,1.7,0],\"Rotation\":[0,0,0.70710678,0.70710678]")]
        [TestCase("\"Position\":[0,0.9,0],\"Rotation\":[0,0.0998334,0,0.9950042],\"OffAxis\":1")]
        [TestCase("\"Position\":[0,1.5,0],\"Rows\":2,\"RowStep\":[0,1,0]")]
        public void APartThatTouchesHolds(string place)
        {
            CollectionAssert.IsEmpty(Problems($"{Block},{{\"Id\":\"block\",{place}}}", ""));
        }

        [TestCase("{\"On\":\"moon\",\"Light\":\"warm\",\"Strength\":1}", "There is no part called moon")]
        [TestCase("{\"Light\":\"warm\",\"Strength\":1}", "There is no part called")]
        [TestCase("{\"On\":\"first\",\"Light\":\"green\",\"Strength\":1}", "The yard has no light green.")]
        [TestCase("{\"On\":\"first\",\"Light\":\"warm\"}", "A lamp needs a Strength.")]
        [TestCase("{\"On\":\"first\",\"Light\":\"warm\",\"Strength\":1,\"Key\":2}", "Key is 0 or 1.")]
        public void ALampIsAlwaysAPart(string lamp, string problem)
        {
            StringAssert.StartsWith("Lamps[0]: " + problem, Problems(Block, lamp).Single());
        }

        private List<string> Problems(string parts, string lamps, bool supports = true, string more = "")
        {
            var yard = YardDefinition.Read("{\"Version\":1,\"Id\":\"a\",\"Lights\":[{\"Name\":\"warm\",\"Color\":[1,1,1]}]," +
                Zone + $"\"Parts\":[{parts}],\"Lamps\":[{lamps}]{more}}}");
            yard.Turn = -YardDock.Yaw;
            if (supports)
            {
                foreach (var entry in yard.Parts)
                {
                    entry.Support = "Platform";
                }
            }
            var block = PartBake.Bake(PartDefinition.Read("{\"Version\":1,\"Id\":\"block\",\"Color\":\"mint\",\"Out\":[0,1,0],\"Front\":[1,0,0]," +
                "\"Shapes\":[{\"Shape\":\"box\",\"Size\":[2.4,1,1]}]}"));
            _made.Add(block);
            return YardCheck.Problems(yard, new Dictionary<string, BakedPart> { ["block"] = block });
        }

        private static YardDefinition ReadBay()
        {
            return YardDefinition.Read(File.ReadAllText(Bay));
        }

        private static string[] KitIds()
        {
            return Directory.GetFiles(Kit, "*.part").Select(Path.GetFileNameWithoutExtension).ToArray();
        }
    }
}
