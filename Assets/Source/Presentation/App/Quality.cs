using System.Collections.Generic;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Everything that can be turned down for speed or memory, one line for each. A line also brings its row in the cheat
    // menu and its tests. Only drawing reads it, never the simulation, and no value hides what a player needs to know.
    internal static class Quality
    {
        private static readonly List<Dial> Table = new();
        private static readonly bool[] Switch = { false, true };

        // Every level still draws what phones and desktops drew before there were levels.
        internal static readonly Dial<float> Scale = Line(new Dial<float>("quality.scale", "Render scale", Changes.Live,
            phone: 0.8f, desktop: 1f, new[] { 0.5f, 0.6f, 0.7f, 0.8f, 0.9f, 1f, 1.5f }));
        internal static readonly Dial<GlowSize> Glow = Line(new Dial<GlowSize>("quality.glow", "Glow", Changes.Live,
            phone: GlowSize.Quarter, desktop: GlowSize.Half, new[] { GlowSize.Off, GlowSize.Quarter, GlowSize.Half }));
        // Pixels along a side of the shadow map, also in the launcher. In flight the Sun throws no shadows. A build without
        // them would silently draw none anywhere.
        internal static readonly Dial<int> YardShadows = Line(new Dial<int>("quality.yard.shadows", "Yard shadows", Changes.Live,
            phone: 0, desktop: 2048, new[] { 0, 1024, 2048, 4096 }, size => size == 0 || PictureQuality.HasShadows,
            size => size == 0 ? "Off" : $"{size}"));
        internal static readonly Dial<bool> YardEdges = Line(new Dial<bool>("quality.yard.edges", "Smooth yard edges",
            Changes.NextScreen, phone: false, desktop: true, Switch));

        // The last quality level of the project that was looked at, because asking for its name makes garbage.
        private static int _seen = -1;
        private static bool _seenPhone;

        internal static IReadOnlyList<Dial> Dials => Table;
        // Chosen by hand, or null while the device decides.
        internal static PictureLevel? Chosen { get; private set; }
        internal static PictureLevel Highest => Phone ? PictureLevel.High : PictureLevel.Ultra;

        // The editor stands in for a phone while the project's Mobile settings are on.
        internal static bool Phone
        {
            get
            {
                var level = QualitySettings.GetQualityLevel();
                if (level != _seen)
                {
                    (_seen, _seenPhone) = (level, Application.isMobilePlatform || QualitySettings.names[level] == "Mobile");
                }
                return _seenPhone;
            }
        }

        internal static PictureLevel Level
        {
            get
            {
                var wanted = Chosen ?? (Phone ? PictureLevel.Medium : PictureLevel.High);
                return wanted > Highest ? Highest : wanted;
            }
        }

        // Null leaves the level to the device. What was chosen dial by dial gives way.
        internal static void Use(PictureLevel? level)
        {
            Forget();
            Chosen = level;
            Apply();
        }

        internal static void Apply()
        {
            PictureQuality.Apply();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget()
        {
            Chosen = null;
            foreach (var dial in Table)
            {
                dial.Clear();
            }
        }

        private static Dial<T> Line<T>(Dial<T> dial)
        {
            Table.Add(dial);
            return dial;
        }
    }
}
