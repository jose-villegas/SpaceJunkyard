using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.World.Ships;
using UnityEditor;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The yard is built from parts alone, and nothing in it floats.
    public class YardTests
    {
        private const string Bay = "Assets/Yards/yard.bay.yard";
        private const string Kit = "Assets/Kit";
        // Three units long and one high.
        private const string Block = "{\"Id\":\"block\",\"Name\":\"first\"}";

        private readonly List<BakedPart> _made = new();

        [TearDown]
        public void ThrowAway()
        {
            _made.ForEach(UnityEngine.Object.DestroyImmediate);
            _made.Clear();
        }

        [Test]
        public void TheYardIsBuiltFromPartsThatHangTogether()
        {
            CollectionAssert.IsEmpty(YardCheck.Problems(ReadBay(), YardCheck.AllParts()));
        }

        [Test]
        public void EveryPartOfTheKitIsInTheYard()
        {
            CollectionAssert.IsSubsetOf(KitIds(), ReadBay().Parts.Select(entry => entry.Id));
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

        [TestCase("{\"Id\":\"nothing\"}", "Parts[1]: There is no part nothing.")]
        [TestCase("{\"Id\":\"block\",\"Tint\":\"pink\"}", "Parts[1]: The yard has no tint pink.")]
        [TestCase("{\"Id\":\"block\",\"Name\":\"first\"}", "Two parts are called first.")]
        [TestCase("{\"Id\":\"block\",\"Rotation\":[0,1,0,1]}", "Parts[1]: A Rotation has a length of 1.")]
        [TestCase("{\"Id\":\"block\",\"Rotation\":[0,0.0998334,0,0.9950042]}", "Parts[1]: It is askew and does not say OffAxis.")]
        [TestCase("{\"Id\":\"block\",\"Repeat\":2}", "Parts[1]: Copies need a Step")]
        [TestCase("{\"Id\":\"block\",\"Step\":[1,0,0]}", "Parts[1]: Copies need a Step")]
        [TestCase("{\"Id\":\"block\",\"Scale\":9}", "Parts[1]: A Scale")]
        [TestCase("{\"Id\":\"block\",\"Position\":[0,1.01,0]}", "Parts[1]: block hangs in the air, with 1 shapes in all.")]
        [TestCase("{\"Id\":\"block\",\"Position\":[0,2,0],\"Repeat\":2,\"Step\":[2,0,0]}", "Parts[1]: block hangs in the air, with 2 shapes in all.")]
        public void AYardWithAPartThatDoesNotFitNamesIt(string part, string problem)
        {
            StringAssert.StartsWith(problem, Problems($"{Block},{part}", "").Single());
        }

        // Beside, on top, half as large, a quarter turn, and askew on purpose.
        [TestCase("\"Position\":[3,0,0]")]
        [TestCase("\"Position\":[0,1.003,0]")]
        [TestCase("\"Position\":[0,0.75,0],\"Scale\":0.5")]
        [TestCase("\"Position\":[0,2,0],\"Rotation\":[0,0,0.70710678,0.70710678]")]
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
        public void ALampIsAlwaysAPart(string lamp, string problem)
        {
            StringAssert.StartsWith("Lamps[0]: " + problem, Problems(Block, lamp).Single());
        }

        private List<string> Problems(string parts, string lamps)
        {
            var yard = YardDefinition.Read("{\"Version\":1,\"Id\":\"a\",\"Lights\":[{\"Name\":\"warm\",\"Color\":[1,1,1]}]," +
                $"\"Parts\":[{parts}],\"Lamps\":[{lamps}]}}");
            var block = PartBake.Bake(PartDefinition.Read("{\"Version\":1,\"Id\":\"block\",\"Color\":\"mint\",\"Out\":[0,1,0],\"Front\":[1,0,0]," +
                "\"Shapes\":[{\"Shape\":\"box\",\"Size\":[3,1,1]}]}"));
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
