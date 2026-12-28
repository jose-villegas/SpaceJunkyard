using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace SpaceJunkyard.Tests
{
    // How long something takes also depends on what else the machine does. So a time only fails a run that asks for it, on a
    // quiet machine. Every other run writes it down, and the tests count the work instead.
    internal static class MachineTime
    {
        internal const string Variable = "SPACEJUNKYARD_TIMES";

        private static bool Enforced => Environment.GetEnvironmentVariable(Variable) == "1";

        // In milliseconds.
        internal static void Under(double most, double taken, string what)
        {
            var words = FormattableString.Invariant($"{what}: {taken:0.000} ms, has to be under {most} ms");
            TestContext.WriteLine($"TIME {words}");
            Check(taken < most ? Array.Empty<string>() : new[] { words }, "Too slow");
        }

        // Takes whatever was over its time.
        internal static void Check(IReadOnlyCollection<string> slow, string limit)
        {
            if (Enforced)
            {
                Assert.IsEmpty(slow, limit);
            }
            else if (slow.Count > 0)
            {
                TestContext.WriteLine($"TIME not enforced. {limit}, but: {string.Join("; ", slow)}");
            }
        }
    }
}
