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
    }
}
