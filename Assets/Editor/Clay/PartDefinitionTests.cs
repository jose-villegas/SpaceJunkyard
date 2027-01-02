using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Tests.Ships;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Tests.Clay
{
    public class PartDefinitionTests
    {
        private const string Folder = "Assets/Ships/Resources/Parts/";
        private const string Box = "{\"Shape\":\"box\",\"Size\":[1,1,1]}";
        private const string RoundedBox = "{\"Shape\":\"box\",\"Size\":[1,1,1],\"Round\":0.1}";
        private const string Beam = "{\"Shape\":\"box\",\"Size\":[2.38,0.3,0.3],\"Round\":0.09}," +
            "{\"Shape\":\"box\",\"Size\":[0.18,0.4,0.4],\"Round\":0.06,\"Repeat\":5,\"Step\":[STEP,0,0]}";

        private const string Dented = "{\"Mark\":\"band\",\"Size\":[0.3],\"Depth\":-0.03,\"Soft\":0.13}";

        private readonly List<BakedPart> _parts = new();

        [TestCase("hold.large", ClayShape.LargeHold)]
        [TestCase("tank.standard", ClayShape.Tank)]
        [TestCase("hold.standard", ClayShape.Hold)]
        [TestCase("frame.beam", ClayShape.Beam)]
        [TestCase("drive.booster", ClayShape.Booster)]
        [TestCase("collector.scoop", ClayShape.Collector)]
        public void APartIsBakedToTheNumbersOfTheCode(string id, object shape)
        {
            var part = Load(id);
            var piece = new ShapeReference { Shape = (ClayShape)shape };
            Assert.AreEqual(id, part.name);
            // The code has some of these typed in, so the last digit may differ. Whoever reads them allows far more.
            const float digit = 2.5e-7f;
            Assert.LessOrEqual(math.cmax(math.abs(piece.Size() - part.Size)), digit);
            Assert.AreEqual(piece.Bound(), part.Bound, digit);
            Assert.AreEqual(piece.Reach(), part.Spine + part.Thickness, digit);
            CollectionAssert.AreEqual(Enumerable.Range(0, piece.Parts()).Select(piece.Solid), part.Solids);
            var halves = piece.Banded ? piece.HalfFilledParts() : 0;
            CollectionAssert.AreEqual(Enumerable.Range(0, halves).Select(piece.HalfFilled), part.HalfFilled);
            var random = new Random(7);
            for (var i = 0; i < 20000; i++)
            {
                var point = random.NextFloat3(-1.6f, 1.6f);
                Assert.AreEqual(piece.Distance(point), Distance(part, point), 1e-6f, point.ToString());
            }
        }

        [Test]
        public void TheHullIsBakedToTheNumbersOfTheCode()
        {
            var part = Load("hull.command");
            var shape = part.Shapes.Single();
            Assert.AreEqual(ShapeReference.HullCenter, shape.Place);
            Assert.AreEqual(ShapeReference.HullBlock, new float4(shape.Inner, shape.Round));
        }

        [Test]
        public void OnlyTheBoosterBurns()
        {
            foreach (var path in Directory.GetFiles(Folder, "*.part"))
            {
                var part = AssetDatabase.LoadAssetAtPath<BakedPart>(path);
                // Where the scenes have the nozzle.
                Assert.AreEqual(new float3(part.name == "drive.booster" ? 1.05f : 0, 0, 0), part.Flame, path);
            }
        }

        [Test]
        public void AFlameCannotTurnYet()
        {
            var definition = PartDefinition.Read(Text(Box, ""));
            definition.Flame = new double[] { 0.8, 0, 0 };
            Assert.AreEqual(0.8f, Keep(PartBake.Bake(definition)).Flame.x);
            definition.Flame[0] = -1;
            StringAssert.Contains("below zero", Assert.Throws<FormatException>(() => PartBake.Bake(definition)).Message);
        }

        [Test]
        public void APartCanStandAndCarryARig()
        {
            var plain = Bake(Box);
            Assert.AreEqual((math.up(), math.left(), "", float3.zero), (plain.Out, plain.Front, plain.Rig, plain.RigPlace));
            Assert.AreEqual((float3.zero, float2.zero), (plain.Pivot, plain.Ends));
            var definition = PartDefinition.Read("{\"Version\":1,\"Id\":\"a\",\"Color\":\"mint\",\"Shapes\":[{\"Shape\":\"ball\",\"Size\":[0.48]}]," +
                "\"Out\":[0,1,0],\"Front\":[1,0,0],\"Rig\":{\"Name\":\"solar.wing\",\"Place\":[0,1.73,0]}}");
            foreach (var part in new[] { definition, PartDefinition.Read(UnityEngine.JsonUtility.ToJson(definition)) }.Select(PartBake.Bake))
            {
                Keep(part);
                Assert.AreEqual((math.up(), math.right(), "solar.wing", new float3(0, 1.73f, 0)), (part.Out, part.Front, part.Rig, part.RigPlace));
                Assert.AreEqual(new float3(0.24f), part.Size, "The rig adds no clay");
            }
        }

        [TestCase("\"Out\":[0,1,0]", "both given")]
        [TestCase("\"Front\":[1,0,0]", "both given")]
        [TestCase("\"Out\":[0,0.7,0.7],\"Front\":[1,0,0]", "one axis")]
        [TestCase("\"Out\":[0,2,0],\"Front\":[1,0,0]", "one axis")]
        [TestCase("\"Out\":[0,1,0],\"Front\":[0,-1,0]", "square")]
        [TestCase("\"Rig\":{\"Name\":\"a\"}", "both given")]
        [TestCase("\"Out\":[0,1,0],\"Front\":[1,0,0],\"Rig\":{\"Place\":[0,1,0]}", "needs a Name")]
        [TestCase("\"Out\":[0,1,0],\"Front\":[1,0,0],\"Rig\":{\"Name\":\"a\",\"Place\":[0.1,1,0]}", "straight out")]
        [TestCase("\"Out\":[0,1,0],\"Front\":[1,0,0],\"Rig\":{\"Name\":\"a\",\"Place\":[0,-1,0]}", "straight out")]
        [TestCase("\"Rig\":{\"Glow\":1}", "Rig.Glow")]
        [TestCase("\"Rig\":[1,2,3]", "not what belongs there")]
        public void ARigThatCannotHangIsRefused(string fields, string reason)
        {
            var text = $"{{\"Version\":1,\"Id\":\"a\",\"Color\":\"mint\",\"Shapes\":[{Box}],{fields}}}";
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PartBake.Bake(PartDefinition.Read(text))).Message);
        }

        [TestCase("\"Pivot\":[0,-0.6,0]", "Pivot lies in the clay")]
        [TestCase("\"Pivot\":[0,-0.48,0]", "0.02 of clay")]
        [TestCase("\"Pivot\":[0,0.2,0]", "0.7 of clay")]
        [TestCase("\"Pivot\":[0,0,0.1]", "no z")]
        [TestCase("\"Ends\":[0.2,0.3]", "either side")]
        [TestCase("\"Ends\":[0]", "either side")]
        [TestCase("\"Ends\":[-0.3,0.2,0.3]", "up to two")]
        [TestCase("\"Ends\":[-0.6]", "End lies in the clay")]
        [TestCase("\"Ends\":[-0.48]", "Below the End")]
        [TestCase("\"Flame\":[0.5,0,0],\"Ends\":[0.4]", "Flame")]
        public void AStandThatCannotHoldIsRefused(string fields, string reason)
        {
            StringAssert.Contains(reason, Standing($"\"Out\":[0,1,0],\"Front\":[-1,0,0],{fields}"));
        }

        [Test]
        public void APartStandsWhereItHasClay()
        {
            StringAssert.Contains("no z", Standing("\"Out\":[0,0,1],\"Front\":[-1,0,0]"));
            StringAssert.Contains("along x", Standing("\"Out\":[1,0,0],\"Front\":[0,1,0],\"Ends\":[0.3]"));
            StringAssert.Contains("in a cut", Refusal($"{Box},{{\"Shape\":\"ball\",\"Does\":\"cut\",\"Size\":[0.6]}}"));
            var definition = PartDefinition.Read(Text(Box, "", role: "hull"));
            definition.Pivot = new double[] { 0, -0.2, 0 };
            StringAssert.Contains("stands on nothing", Assert.Throws<FormatException>(() => PartBake.Bake(definition)).Message);
        }

        private static string Standing(string fields)
        {
            var text = $"{{\"Version\":1,\"Id\":\"a\",\"Color\":\"mint\",\"Shapes\":[{Box}],{fields}}}";
            return Assert.Throws<FormatException>(() => PartBake.Bake(PartDefinition.Read(text))).Message;
        }

        // Saves and pictures go by the Id, the build check and whoever looks for it by the file.
        [Test]
        public void AFileWithAnotherIdIsRefusedAndStopsTheBuild()
        {
            const string folder = "Assets/PartImportTest";
            AssetDatabase.CreateFolder("Assets", "PartImportTest");
            LogAssert.ignoreFailingMessages = true;
            try
            {
                Assert.IsNotNull(Import("a"));
                PartBuildCheck.Check();
                Assert.IsNull(Import("other"));
                StringAssert.Contains(folder + "/other.part", Assert.Throws<BuildFailedException>(PartBuildCheck.Check).Message);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
                LogAssert.ignoreFailingMessages = false;
            }
            PartBuildCheck.Check();

            BakedPart Import(string name)
            {
                var path = $"{folder}/{name}.part";
                File.WriteAllText(path, Text(Box, ""));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                return AssetDatabase.LoadAssetAtPath<BakedPart>(path);
            }
        }

        [Test]
        public void AnIdThatIsThereTwiceStopsTheBuildInWhateverFolder()
        {
            const string folder = "Assets/PartTwiceTest";
            AssetDatabase.CreateFolder("Assets", "PartTwiceTest");
            try
            {
                AssetDatabase.CopyAsset("Assets/Kit/frame.panel.part", folder + "/frame.panel.part");
                var message = Assert.Throws<BuildFailedException>(PartBuildCheck.Check).Message;
                StringAssert.Contains("Assets/Kit/frame.panel.part", message);
                StringAssert.Contains(folder + "/frame.panel.part", message);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        // Only a hull may be larger than what travels through the yard, and only up to the space for ships.
        [Test]
        public void AHullMayBeLarger()
        {
            const string large = "{\"Shape\":\"box\",\"Size\":[4.3,1.81,2.54],\"Round\":0.81}";
            StringAssert.Contains("1.45", Refusal(large));
            Assert.IsNotNull(Bake(large, role: "hull"));
            StringAssert.Contains("2.7 is the most", Refusal("{\"Shape\":\"box\",\"Size\":[4.6,3,2]}", role: "hull"));
            StringAssert.Contains("single", Refusal($"{Box},{Box}", role: "hull"));
            StringAssert.Contains("single", Refusal(RoundedBox, Dented, "hull"));
            StringAssert.Contains("captain", Refusal(Box, role: "captain"));
        }

        // Points of the clay itself, for shapes off their axis and with holes: none may lie outside of the bounds or solids.
        [TestCase("{\"Shape\":\"cylinder\",\"Place\":[0.2,0.3,-0.4],\"Size\":[0.8,0.9],\"Round\":0.1}", "0.2,0.3,0")]
        [TestCase("{\"Shape\":\"ring\",\"Place\":[0.1,-0.3,0.35],\"Size\":[1,0.2]}", "0.1,-0.494,0")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,0.8,0.6],\"Round\":0.1},{\"Shape\":\"ring\",\"Does\":\"melt\",\"Soft\":0.3,\"Place\":[0.3,0.1,0],\"Size\":[1.1,0.2]}", "")]
        public void NoClayLiesOutsideOfTheBounds(string shapes, string pivot)
        {
            var part = Bake(shapes, pivot: pivot);
            var random = new Random(11);
            var inside = 0;
            for (var i = 0; i < 40000; i++)
            {
                var point = random.NextFloat3(-1.45f, 1.45f);
                if (Distance(part, point) >= 0)
                {
                    continue;
                }
                inside++;
                Assert.IsTrue(math.all(math.abs(point) <= part.Size), point.ToString());
                Assert.LessOrEqual(math.length(point), part.Bound);
                Assert.LessOrEqual(math.length(point.yz), part.Thickness);
                Assert.IsTrue(part.Solids.Any(solid => Within(solid, point)), point.ToString());
            }
            Assert.Greater(inside, 100);
        }

        // Any other cut would leave clay that no convex part stands for.
        [TestCase("0.36", "", 6, TestName = "A bowl is split")]
        [TestCase("0.36", ",\"Soft\":0.05", 1, TestName = "A bowl with a soft rim counts as filled")]
        [TestCase("0", "", 1, TestName = "A hole without an opening counts as filled")]
        public void OnlyACrispBowlIsSplit(string height, string soft, int solids)
        {
            var part = Bake("{\"Shape\":\"box\",\"Size\":[0.8,0.8,0.8],\"Round\":0.1}," +
                $"{{\"Shape\":\"box\",\"Does\":\"cut\",\"Place\":[0,{height},0],\"Size\":[0.4,0.5,0.4],\"Round\":0.05{soft}}}", pivot: "0,-0.33,0");
            Assert.AreEqual(solids, part.Solids.Length);
            Assert.AreEqual(new float3(0.4f), part.Size, "Its walls go on as they were");
        }

        [Test]
        public void TheFineGroovesOfACrateOnlyBendTheLight()
        {
            var part = Load("hold.large");
            var groove = part.Grooves.Single();
            Assert.AreEqual(1, part.Dents.Length);
            // GrooveHalf and GrooveDepth in ClayGroove.hlsl.
            Assert.AreEqual((0f, 0.05f, 0.02f), (groove.Flat, groove.Soft, groove.Depth));
            Assert.AreEqual((0f, 0.55f, 3), (groove.Place, groove.Step, groove.Copies));
        }

        [TestCase("hold.large", 0, 0, 0.84f, "vanilla", TestName = "A band of the crate")]
        [TestCase("hold.large", 0.55f, -0.64f, 0, "vanilla", TestName = "Its band goes all round")]
        [TestCase("hold.large", 0.3f, 0, 0.84f, "orange", TestName = "Beside the band")]
        [TestCase("hold.large", 0.275f, 0.64f, 0.2f, "navy", TestName = "A hatch on top")]
        [TestCase("hold.large", 0.275f, -0.64f, 0.2f, "orange", TestName = "No hatch below")]
        [TestCase("hold.large", -0.275f, 0.64f, -0.3f, "vanilla", TestName = "The handle covers the hatch")]
        [TestCase("tank.standard", 0, 0.55f, 0, "vanilla", TestName = "The middle of the tank")]
        [TestCase("tank.standard", -0.2f, 0, 0.55f, "paprika", TestName = "A ring of the tank")]
        [TestCase("tank.standard", 0.7f, 0, 0, "navy", TestName = "A valve cap")]
        [TestCase("tank.standard", -0.7f, 0, 0, "navy", TestName = "The mirrored valve cap")]
        public void LaterMarksCoverEarlierOnes(string id, float x, float y, float z, string pigment)
        {
            var part = Load(id);
            var color = part.Color;
            foreach (var mark in part.Marks)
            {
                color = Blocks(mark.Place, mark.Inner, mark.Round, mark.Step, mark.Copies, new float3(x, y, z)) < 0 ? mark.Color : color;
            }
            Assert.AreEqual(PartBake.Pigments[pigment], color);
        }

        [Test]
        public void ThePigmentsAreThoseOfThePaint()
        {
            var paint = File.ReadAllText("Assets/Art/Clay/WorkshopPaint.hlsl");
            foreach (var (name, pigment) in PartBake.Pigments)
            {
                var there = Regex.Match(paint, $@"half3 {name} = half3\((.+), (.+), (.+)\);", RegexOptions.IgnoreCase);
                Assert.IsTrue(there.Success, name);
                for (var i = 0; i < 3; i++)
                {
                    Assert.AreEqual(float.Parse(there.Groups[i + 1].Value, CultureInfo.InvariantCulture), pigment[i], name);
                }
            }
        }

        // The shader paints one that it does not know like a tank.
        [Test]
        public void NoPartWearsThePaintOfAnother()
        {
            Assert.That(PartSheet.Ids().Select(ClayBrushes.Paint), Is.Unique);
        }

        // The hollows are calmer there. Small faces and round parts keep all of them.
        [TestCase("hull.command", 0, 1, 0)]
        [TestCase("hold.large", 1, 1, 1)]
        [TestCase("hold.standard", 0, 0, 0)]
        [TestCase("collector.scoop", 0, 0, 0)]
        [TestCase("frame.beam", 0, 0, 0)]
        [TestCase("drive.booster", 0, 0, 0)]
        [TestCase("tank.standard", 0, 0, 0)]
        [TestCase("solar.wing", 0, 0, 0)]
        public void OnlyLargeFlatFacesAreCalm(string id, float x, float y, float z)
        {
            Assert.IsTrue(PartLibrary.TryFind(id, out var place));
            Assert.AreEqual(new float3(x, y, z), ClayBrushes.LargeFaces(PartTable.Row(place)));
        }

        // The hull is no piece, so the shader has its faces typed in.
        [Test]
        public void TheShaderKnowsTheLargeFacesOfTheHull()
        {
            var faces = ClayBrushes.LargeFaces(PartTable.Row(PartTable.Hull));
            StringAssert.Contains($"HullFaces = float3({faces.x}, {faces.y}, {faces.z});", File.ReadAllText("Assets/Art/Clay/PressedClay.shader"));
        }

        [Test]
        public void EachPieceTellsTheShaderItsLargeFaces()
        {
            var field = ShipClay.Build(ShipBlueprintTests.Mochi("hold.large"));
            var brushes = ClayBrushes.Create();
            try
            {
                ClayBrushes.Write(brushes, field);
                var texels = brushes.GetPixelData<float4>(0);
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    ref readonly var part = ref PartTable.Row(field.Pieces[i].Part);
                    Assert.AreEqual(new float4(part.Paint, ClayBrushes.LargeFaces(part)), texels[2 * ClayField.MaxPieces + i], $"Piece {i}");
                }
            }
            finally
            {
                Object.DestroyImmediate(brushes);
            }
        }

        // Six melts on one spot swell far more than a quarter of one of them.
        [Test]
        public void MeltsOnOneSpotStayInsideTheBounds()
        {
            const string more = ",\"Does\":\"melt\",\"Soft\":0.4}";
            var part = Bake("{\"Shape\":\"ball\",\"Size\":[1]}," +
                string.Join(",", new[] { "1", "1", "1.2", "1.4", "1.6" }.Select(size => $"{{\"Shape\":\"ball\",\"Size\":[{size}]{more}")));
            var point = new float3(0.901f, 0, 0);
            Assert.Less(Distance(part, point), 0, "There is clay");
            Assert.IsTrue(part.Solids.Any(solid => math.length(point - solid.Center) < solid.Radius), "A solid holds it");
            Assert.Greater(part.Size.x, point.x);
            Assert.Greater(part.Spine + part.Thickness, point.x);
            var swell = part.Solids.Select((solid, i) => solid.Radius - part.Shapes[i].Round).ToArray();
            Assert.That(swell, Is.EqualTo(new[] { 0.5f, 0.5f, 0.4f, 0.3f, 0.2f, 0.1f }).Within(1e-6f));
        }

        [Test]
        public void EveryCopyCountsInTheReach()
        {
            var part = Bake(Beam.Replace("STEP", "0.55"));
            var beam = new ShapeReference { Shape = ClayShape.Beam };
            CollectionAssert.AreEqual(Enumerable.Range(0, beam.Parts()).Select(beam.Solid), part.Solids);
            // Its first band alone, or the row's middle, would fit.
            StringAssert.Contains("shape 2 reaches 1.5", Refusal(Beam.Replace("STEP", "0.7")));
        }

        [Test]
        public void ShapesJoinInTheirOrder()
        {
            const string cut = "{\"Shape\":\"ball\",\"Does\":\"cut\",\"Size\":[0.6]}";
            const string ball = "{\"Shape\":\"ball\",\"Size\":[0.4]}";
            Assert.Less(Distance(Bake($"{Box},{cut},{ball}"), 0), 0, "Added after the cut");
            Assert.Greater(Distance(Bake($"{Box},{ball},{cut}", pivot: "0,-0.4,0"), 0), 0, "Cut after it was added");
            var soft = Bake($"{Box},{cut.Replace("}", ",\"Soft\":0.1}")}", pivot: "0,-0.4,0");
            Assert.AreEqual((true, 0.1f), (soft.Shapes[1].Cuts, soft.Shapes[1].Soft));
            Assert.AreEqual(1, soft.Solids.Length, "A cut is no solid");
            Assert.AreEqual(0, soft.Solids[0].Radius, "Nor does it swell");
        }

        // Nothing is copied out before it was refused, so even a huge repeat takes no time or memory.
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":30000,\"Step\":[0.1,0,0]}", "Repeat")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":2000000000,\"Step\":[0.1,0,0]}", "Repeat")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":-2,\"Step\":[0.1,0,0]}", "Repeat")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":2.5,\"Step\":[0.1,0,0]}", "Repeat")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":3}", "Step")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[0,1,1]}", "Size")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,-1,1]}", "Size")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1e999,1]}", "")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,NaN,1]}", "Line 1")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1]}", "3 numbers")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1,1]}", "Shapes[0].Size has 4 entries")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Repeat\":2.0000000000000001,\"Step\":[0.1,0,0]}", "Shapes[0].Repeat")]
        [TestCase("{\"Shape\":\"box\",\"Size\":\"big\"}", "Shapes[0].Size")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Round\":0.6}", "too small")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Round\":-0.1}", "")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[2.8,2.8,2.8]}", "1.45")]
        [TestCase("{\"Shape\":\"ring\",\"Size\":[0.2,0.3]}", "too small")]
        [TestCase("{\"Shape\":\"ring\",\"Size\":[1,0.2],\"Repeat\":2,\"Step\":[0.3,0,0]}", "repeat")]
        [TestCase("{\"Shape\":\"cylinder\",\"Size\":[1,0.5],\"Round\":0.3}", "too small")]
        [TestCase("{\"Shape\":\"knot\",\"Size\":[1]}", "knot")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1],\"Turn\":[0,0,45]}", "Shapes[0].Turn")]
        [TestCase("{\"Shape\":\"box\",\"Size\":[1,1,1]},{\"Shape\":\"ball\",\"Does\":\"explode\",\"Size\":[1]}", "explode")]
        [TestCase("{\"Shape\":\"ball\",\"Does\":\"cut\",\"Size\":[1]}", "first shape")]
        [TestCase("{\"Shape\":\"ball\",\"Size\":[1],\"Size\":[2]}", "twice")]
        [TestCase("", "1 to 8 shapes")]
        public void AShapeThatCannotBeMadeIsRefusedWithAReason(string shapes, string reason)
        {
            StringAssert.Contains(reason, Refusal(shapes));
        }

        [TestCase("{\"Mark\":\"band\",\"Size\":[0.1],\"Color\":\"navy\",\"Repeat\":3,\"Step\":[0,0.2,0]}", "along x")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.1],\"Color\":\"navy\",\"Repeat\":3,\"Step\":[0,0,0.2]}", "along x")]
        [TestCase("{\"Mark\":\"circle\",\"Face\":\"up\",\"Size\":[0.1],\"Color\":\"navy\",\"Repeat\":3,\"Step\":[0,0.2,0]}", "along x or z")]
        [TestCase("{\"Mark\":\"comet\",\"Color\":\"navy\"}", "comet")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.2],\"Color\":\"pink\"}", "pink")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.2],\"Color\":\"navy\",\"For\":\"hold\"}", "Stamps[0].For")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.3],\"Depth\":-0.03,\"Soft\":0.11}", "0.125")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.3],\"Depth\":0.03,\"Soft\":0.13}", "raised")]
        [TestCase("{\"Mark\":\"circle\",\"Size\":[0.3],\"Color\":\"navy\"}", "Face")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.2],\"Color\":\"navy\",\"Repeat\":17,\"Step\":[0.1,0,0]}", "Repeat")]
        public void AStampThatCannotBeMadeIsRefusedWithAReason(string stamp, string reason)
        {
            StringAssert.Contains(reason, Refusal(Box, stamp));
        }

        // Clay at (0.3, 0.395, 0) and (0.3, 0.39, 0) would lie outside of every solid that stands for a half filled dent.
        [TestCase("0.4", "-0.03")]
        [TestCase("0.25", "-0.1")]
        public void ABandIsNotPressedIntoARoundedEnd(string width, string depth)
        {
            var band = $"{{\"Mark\":\"band\",\"Place\":[0.3,0,0],\"Size\":[{width}],\"Soft\":0.125,\"Depth\":{depth}}}";
            StringAssert.Contains("straight sides", Refusal("{\"Shape\":\"ball\",\"Size\":[1]}", band));
        }

        [TestCase("{\"Mark\":\"band\",\"Size\":[0.8],\"Depth\":-0.03,\"Soft\":0.125}", TestName = "A dent up to the end of the straight sides")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.35],\"Depth\":-0.03,\"Soft\":0.125,\"Repeat\":2,\"Step\":[0.35,0,0]}", TestName = "Dents that touch")]
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.01],\"Color\":\"navy\",\"Repeat\":2,\"Step\":[0.01,0,0]}", TestName = "The smallest size and step")]
        public void WhatIsJustWithinTheLimitsIsBaked(string stamp)
        {
            Assert.IsNotNull(Bake(RoundedBox, stamp));
        }

        [Test]
        public void AnIdIsNoLongerThanAShipCanSave()
        {
            // Two bytes each in UTF-8.
            var id = new string('é', 30);
            Assert.IsNotNull(Keep(PartBake.Bake(PartDefinition.Read(Text(Box, "", id + "a")))));
            StringAssert.Contains("61 bytes", Assert.Throws<FormatException>(() => PartBake.Bake(PartDefinition.Read(Text(Box, "", id + "é")))).Message);
        }

        // The Editor would keep it until scripts reload.
        [TestCase("{\"Mark\":\"band\",\"Size\":[0.2],\"Color\":\"pink\"}")]
        [TestCase("{\"Mark\":\"band\",\"Place\":[0.5,0,0],\"Size\":[0.4],\"Depth\":-0.03,\"Soft\":0.125}")]
        public void ARefusedDefinitionLeavesNoAssetBehind(string stamp)
        {
            var before = UnityEngine.Resources.FindObjectsOfTypeAll<BakedPart>().Length;
            Refusal(RoundedBox, stamp);
            Assert.AreEqual(before, UnityEngine.Resources.FindObjectsOfTypeAll<BakedPart>().Length);
        }

        // JSON has no way to say these, but another reader might.
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        public void NoNumberMayBeEndless(double number)
        {
            Assert.IsNotNull(Bake(RoundedBox, Dented), "Only the number is wrong");
            Refused(definition => definition.Shapes[0].Size[1] = number);
            Refused(definition => definition.Shapes[0].Place = new[] { 0, number, 0 });
            Refused(definition => definition.Shapes[0].Round = number);
            Refused(definition => definition.Shapes[0].Soft = number);
            Refused(definition => definition.Shapes[0].Step = new[] { number, 0, 0 });
            Refused(definition => definition.Stamps[0].Size[0] = number);
            Refused(definition => definition.Stamps[0].Depth = number);
            Refused(definition => definition.Stamps[0].Soft = number);
            Refused(definition => definition.Stamps[0].Round = number);
        }

        [TestCase("{\"Version\":2,\"Glow\":1}", "version 1, not 2")]
        [TestCase("{\"Id\":\"a\"}", "version 1, not 0")]
        [TestCase("{\"Version\":1.0000000000000001}", "whole number")]
        [TestCase("{\"Version\":1,\"Glow\":1}", "Glow")]
        [TestCase("{\"Version\":1,\"Shapes\":[[[[[[[[1]]]]]]]]}", "inside each other")]
        [TestCase("{\"Version\":1,\n\"Id\":}", "Line 2")]
        [TestCase("{\"Version\":1} and more", "the end")]
        [TestCase("not a definition", "Line 1")]
        [TestCase("", "Line 1")]
        public void ATextThatIsNoDefinitionIsRefusedWithAReason(string text, string reason)
        {
            StringAssert.Contains(reason, Assert.Throws<FormatException>(() => PartDefinition.Read(text)).Message);
        }

        [Test]
        public void ATextThatIsTooLongIsNotEvenRead()
        {
            var text = new string('[', PartDefinition.MostBytes + 1);
            StringAssert.Contains("longer than 8 KB", Assert.Throws<FormatException>(() => PartDefinition.Read(text)).Message);
        }

        // German writes a comma where a number has its point.
        [TestCase("hold.large")]
        [TestCase("tank.standard")]
        public void ADefinitionStaysTheSameInEveryLanguage(string id)
        {
            var language = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                var definition = PartDefinition.Read(File.ReadAllText($"{Folder}{id}.part"));
                var text = UnityEngine.JsonUtility.ToJson(definition);
                var again = PartDefinition.Read(text);
                Assert.AreEqual(text, UnityEngine.JsonUtility.ToJson(again));
                var part = Keep(PartBake.Bake(again));
                part.name = id;
                Assert.AreEqual(EditorJsonUtility.ToJson(Load(id)), EditorJsonUtility.ToJson(part));
            }
            finally
            {
                CultureInfo.CurrentCulture = language;
            }
        }

        [TearDown]
        public void ThrowAway()
        {
            foreach (var part in _parts)
            {
                Object.DestroyImmediate(part);
            }
            _parts.Clear();
        }

        private BakedPart Keep(BakedPart part)
        {
            _parts.Add(part);
            return part;
        }

        private BakedPart Bake(string shapes, string stamps = "", string role = "", string pivot = "")
        {
            return Keep(PartBake.Bake(PartDefinition.Read(Text(shapes, stamps, role: role, pivot: pivot))));
        }

        private static BakedPart Load(string id)
        {
            var part = AssetDatabase.LoadAssetAtPath<BakedPart>($"{Folder}{id}.part");
            Assert.IsNotNull(part, id);
            return part;
        }

        private static string Text(string shapes, string stamps, string id = "a", string role = "", string pivot = "")
        {
            var stand = role == "hull" ? "" : $",\"Out\":[0,1,0],\"Front\":[-1,0,0],\"Pivot\":[{pivot}]";
            return $"{{\"Version\":1,\"Id\":\"{id}\",\"Role\":\"{role}\",\"Color\":\"mint\",\"Shapes\":[{shapes}],\"Stamps\":[{stamps}]{stand}}}";
        }

        private static string Refusal(string shapes, string stamps = "", string role = "")
        {
            return Assert.Throws<FormatException>(() => PartBake.Bake(PartDefinition.Read(Text(shapes, stamps, role: role)))).Message;
        }

        private static void Refused(Action<PartDefinition> change)
        {
            var definition = PartDefinition.Read(Text(RoundedBox, Dented));
            change(definition);
            Assert.Throws<FormatException>(() => PartBake.Bake(definition));
        }

        // What the numbers of a part mean, one step after the other.
        private static float Distance(BakedPart part, float3 point)
        {
            var distance = 0f;
            for (var i = 0; i < part.Shapes.Length; i++)
            {
                var shape = part.Shapes[i];
                var next = shape.Disc + shape.Ring > 0 ? Round(shape, point - shape.Place)
                    : Blocks(shape.Place, shape.Inner, shape.Round, shape.Step, shape.Copies, point);
                distance = i == 0 ? Pressed(part, point, next)
                    : shape.Cuts ? -ClayField.Melt(-distance, next, shape.Soft) : ClayField.Melt(distance, next, shape.Soft);
            }
            return distance;
        }

        private static float Round(PartShape shape, float3 p)
        {
            Assert.AreEqual(1, shape.Copies);
            var q = new float2(math.abs(p.x) - shape.Inner.x, math.abs(math.length(p.yz) - shape.Ring) - shape.Disc);
            return math.length(math.max(q, 0)) + math.min(math.cmax(q), 0) - shape.Round;
        }

        private static bool Within(SolidPart solid, float3 point)
        {
            var p = math.abs(point - solid.Center);
            p = solid.Disc > 0 ? new float3(p.x, math.max(math.length(p.yz) - solid.Disc, 0), 0) : p;
            return math.length(math.max(p - solid.Inner, 0)) <= solid.Radius;
        }

        private static float Pressed(BakedPart part, float3 point, float distance)
        {
            var first = part.Shapes[0];
            var sides = ClayPiece.RoundedBlock(new float3(0, point.yz), first.Inner, first.Round);
            foreach (var dent in part.Dents)
            {
                for (var copy = 0; copy < dent.Copies; copy++)
                {
                    var place = dent.Place + (copy - (dent.Copies - 1) / 2f) * dent.Step;
                    var slope = math.max(math.abs(point.x - place) - dent.Flat, 0) / dent.Soft;
                    var depth = math.saturate(1 - slope * slope);
                    distance = math.max(distance, (sides + dent.Depth * depth * depth) / dent.Slope);
                }
            }
            return distance;
        }

        private static float Blocks(float3 place, float3 inner, float round, float3 step, int copies, float3 point)
        {
            return Enumerable.Range(0, copies).Min(copy =>
                ClayPiece.RoundedBlock(point - place - (copy - (copies - 1) / 2f) * step, inner, round));
        }
    }
}
