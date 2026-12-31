using System;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // What the bakes check a definition with. All of it throws a FormatException that says what is wrong.
    internal static class DefinitionChecks
    {
        private const int Axes = 3;

        internal static void Expect(bool right, string otherwise)
        {
            if (!right)
            {
                throw new FormatException(otherwise);
            }
        }

        // Neither infinite nor NaN is within anything.
        internal static float Within(double number, double least, double most, string what)
        {
            Expect(number >= least && number <= most, $"A {what} is between {Say(least)} and {Say(most)}, not {Say(number)}.");
            return (float)number;
        }

        // Three numbers up to this far from zero, or zero without any.
        internal static float3 Vector(double[] numbers, double most, string what)
        {
            if (numbers is null or { Length: 0 })
            {
                return 0;
            }
            Expect(numbers.Length == Axes, $"A {what} needs {Axes} numbers.");
            return new float3(Within(numbers[0], -most, most, what), Within(numbers[1], -most, most, what), Within(numbers[2], -most, most, what));
        }

        internal static string Say(double number)
        {
            return FormattableString.Invariant($"{number:0.###}");
        }

        // Makes something of every entry. Whatever is wrong with one is said with its place in the list.
        internal static TMade[] Each<TEntry, TMade>(TEntry[] entries, string list, Func<TEntry, TMade> make)
        {
            var made = new TMade[entries?.Length ?? 0];
            for (var i = 0; i < made.Length; i++)
            {
                try
                {
                    made[i] = make(entries[i]);
                }
                catch (FormatException e)
                {
                    throw new FormatException($"{list}[{i}]: {e.Message}");
                }
            }
            return made;
        }
    }
}
