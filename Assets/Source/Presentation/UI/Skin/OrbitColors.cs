using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // The orbits have the same colours on the map and in space. Palette.uss names them, and the root of a screen knows them.
    internal sealed class OrbitColors
    {
        private static readonly CustomStyleProperty<Color> OrbitName = new("--orbit");
        private static readonly CustomStyleProperty<Color> OrbitLineName = new("--orbit-line");
        private static readonly CustomStyleProperty<Color> TargetName = new("--target");
        private static readonly CustomStyleProperty<Color> TargetLineName = new("--target-line");
        private static readonly CustomStyleProperty<Color> ShadowName = new("--shadow");
        private static readonly CustomStyleProperty<Color> PlanetName = new("--map-planet");
        private static readonly CustomStyleProperty<Color> RimName = new("--map-rim");
        private static readonly CustomStyleProperty<Color> ShipName = new("--map-ship");
        private static readonly CustomStyleProperty<Color> BeadTipName = new("--bead-tip");
        private static readonly CustomStyleProperty<Color> BeadShadowName = new("--bead-shadow");
        private static readonly CustomStyleProperty<Color> FlameName = new("--flame");

        internal Color Orbit { get; private set; }
        // In space the lines let a little of it through.
        internal Color OrbitLine { get; private set; }
        internal Color Target { get; private set; }
        internal Color TargetLine { get; private set; }
        internal Color Shadow { get; private set; }
        internal Color Planet { get; private set; }
        internal Color Rim { get; private set; }
        internal Color Ship { get; private set; }
        internal Color BeadTip { get; private set; }
        internal Color BeadShadow { get; private set; }
        internal Color Flame { get; private set; }

        // No colour of its own: it dims what it is multiplied with, and lets what lies behind show through.
        internal static Color Tint(float opacity, float light = 1) => new(light, light, light, opacity);

        // Nothing before the style sheets of the screen have arrived.
        internal static OrbitColors Read(ICustomStyle style)
        {
            return style.TryGetValue(OrbitName, out var orbit) && style.TryGetValue(OrbitLineName, out var orbitLine) &&
                style.TryGetValue(TargetName, out var target) && style.TryGetValue(TargetLineName, out var targetLine) &&
                style.TryGetValue(ShadowName, out var shadow) && style.TryGetValue(PlanetName, out var planet) &&
                style.TryGetValue(RimName, out var rim) && style.TryGetValue(ShipName, out var ship) &&
                style.TryGetValue(BeadTipName, out var tip) && style.TryGetValue(BeadShadowName, out var beadShadow) &&
                style.TryGetValue(FlameName, out var flame)
                    ? new OrbitColors
                    {
                        Orbit = orbit, OrbitLine = orbitLine, Target = target, TargetLine = targetLine, Shadow = shadow,
                        Planet = planet, Rim = rim, Ship = ship, BeadTip = tip, BeadShadow = beadShadow, Flame = flame
                    }
                    : null;
        }
    }
}
