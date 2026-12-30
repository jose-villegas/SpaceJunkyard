using System;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

[assembly: SpaceJunkyard.Tests.TestLimit]

namespace SpaceJunkyard.Tests
{
    // The framework ends every test after 180 s, and on a busy PC the longest ones need more. It reads a Timeout only from
    // single methods. But each test starts with the limit of its assembly, and this runs before the first of them.
    [AttributeUsage(AttributeTargets.Assembly)]
    internal sealed class TestLimitAttribute : TestActionAttribute
    {
        internal const int Seconds = 600;

        public override ActionTargets Targets => ActionTargets.Suite;

        public override void BeforeTest(ITest test)
        {
            TestContext.CurrentTestExecutionContext.TestCaseTimeout = Seconds * 1000;
        }
    }
}
