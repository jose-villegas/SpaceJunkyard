using System;
using System.Collections.Generic;
using System.Linq;

namespace SpaceJunkyard.Presentation
{
    internal enum PictureLevel
    {
        Low,
        Medium,
        High,
        // Desktops only.
        Ultra
    }

    // When a new value shows.
    internal enum Changes
    {
        Live,
        NextScreen
    }

    // One value for each level. A single value stands for all of them.
    internal readonly struct Levels<T>
    {
        private readonly T _low;
        private readonly T _medium;
        private readonly T _high;
        private readonly T _ultra;

        internal T this[PictureLevel level] => level switch
        {
            PictureLevel.Low => _low,
            PictureLevel.Medium => _medium,
            PictureLevel.High => _high,
            _ => _ultra
        };

        internal Levels(T low, T medium, T high, T ultra)
        {
            (_low, _medium, _high, _ultra) = (low, medium, high, ultra);
        }

        internal Levels(T low, T medium, T high) : this(low, medium, high, high)
        {
        }

        public static implicit operator Levels<T>(T value)
        {
            return new Levels<T>(value, value, value);
        }
    }

    // Something that costs time or memory and can be turned down.
    internal abstract class Dial
    {
        internal string Key { get; }
        internal string Name { get; }
        internal Changes When { get; }
        // What can be chosen here, the cheapest first.
        internal abstract string[] Steps { get; }
        // The step in use, or -1 if the table names a value that is no step.
        internal abstract int Step { get; }
        // The step chosen by hand, or -1 while the level decides.
        internal abstract int Picked { get; }

        protected Dial(string key, string name, Changes when)
        {
            (Key, Name, When) = (key, name, when);
        }

        internal abstract void Pick(int step);
        // Leaves it to the level again. Whoever clears applies.
        internal abstract void Clear();
    }

    internal sealed class Dial<T> : Dial
    {
        private readonly Levels<T> _phone;
        private readonly Levels<T> _desktop;
        private readonly T[] _steps;
        private readonly Func<T, bool> _held;
        private T _choice;
        private bool _chosen;

        internal T Value
        {
            get
            {
                var wanted = _chosen ? _choice : (Quality.Phone ? _phone : _desktop)[Quality.Level];
                return Holds(wanted) ? wanted : _steps[0];
            }
        }

        // Without the steps that this build cannot draw.
        internal T[] Values => _steps.Where(Holds).ToArray();
        internal override string[] Steps => Values.Select(Text).ToArray();
        internal override int Step => Array.IndexOf(Values, Value);
        internal override int Picked => _chosen ? Array.IndexOf(Values, _choice) : -1;

        // Held tells whether the build has what a value needs. The cheapest step needs nothing.
        internal Dial(string key, string name, Changes when, Levels<T> phone, Levels<T> desktop, T[] steps,
            Func<T, bool> held = null) : base(key, name, when)
        {
            (_phone, _desktop, _steps, _held) = (phone, desktop, steps, held);
        }

        internal override void Pick(int step)
        {
            Choose(Values[step]);
        }

        internal override void Clear()
        {
            _chosen = false;
        }

        internal void Choose(T value)
        {
            (_choice, _chosen) = (value, true);
            Quality.Apply();
        }

        private bool Holds(T value)
        {
            return _held == null || _held(value);
        }

        private static string Text(T value)
        {
            return value switch
            {
                bool on => on ? "On" : "Off",
                float share => $"{share * 100:0}%",
                int and 0 => "Off",
                _ => value.ToString()
            };
        }
    }
}
