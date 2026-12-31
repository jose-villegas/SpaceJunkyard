using System;
using NUnit.Framework;

namespace SpaceJunkyard.Tests.App
{
    public class MachineTimeTests
    {
        private string _before;

        [SetUp]
        public void Remember()
        {
            _before = Environment.GetEnvironmentVariable(MachineTime.Variable);
        }

        [TearDown]
        public void PutBack()
        {
            Environment.SetEnvironmentVariable(MachineTime.Variable, _before);
        }

        [Test]
        public void ATimeFailsARunThatAsksForIt()
        {
            Environment.SetEnvironmentVariable(MachineTime.Variable, "1");
            MachineTime.Under(2, 1.9, "Quick");
            MachineTime.Check(Array.Empty<string>(), "Limit");
            Assert.Throws<AssertionException>(() => MachineTime.Under(2, 2, "Slow"));
            Assert.Throws<AssertionException>(() => MachineTime.Under(2, double.NaN, "Never measured"));
            Assert.Throws<AssertionException>(() => MachineTime.Check(new[] { "Slow" }, "Limit"));
        }

        [TestCase(null)]
        [TestCase("0")]
        public void AnyOtherRunOnlyWritesItDown(string asked)
        {
            Environment.SetEnvironmentVariable(MachineTime.Variable, asked);
            MachineTime.Under(2, 3, "Slow");
            MachineTime.Check(new[] { "Slow" }, "Limit");
        }
    }
}
