using System.IO;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;

namespace SpaceJunkyard.Tests.Yard
{
    public sealed class YardBakeTests
    {
        [Test]
        public void YardPicturesMatchTheirInputs()
        {
            var problem = YardBake.FreshnessProblem(YardImporter.Bay);
            Assert.IsNull(problem, problem);
        }

        // A new file of the baker has to be put on one side or the other.
        [Test]
        public void EveryFileOfTheBakerDecidesPixelsOrIsNamedHere()
        {
            var others = new[]
            {
                "YardGpuPacer.cs", "YardGpuCard.cs", "YardTileCheckpoint.cs", // How fast, on which card, and what is kept.
                "YardJoints.cs", "YardOverheadLight.cs", "YardImporterEditor.cs" // Checks, the light on the ship, the inspector.
            };
            var files = Directory.GetFiles("Assets/Source/Presentation/Editor", "Yard*").Select(Path.GetFileName).Where(name => !name.EndsWith(".meta"));
            CollectionAssert.AreEquivalent(files, YardBake.Sources.Select(Path.GetFileName).Where(files.Contains).Concat(others));
        }
    }
}
