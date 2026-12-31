using UnityEngine;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // A colour as lightness, x, and the strength and direction of its hue, y and z. The same step looks the same on every colour.
    internal static class Oklab
    {
        internal static Vector3 From(Color color)
        {
            var c = color.linear;
            var l = Mathf.Pow(0.4122214708f * c.r + 0.5363325363f * c.g + 0.0514459929f * c.b, 1 / 3f);
            var m = Mathf.Pow(0.2119034982f * c.r + 0.6806995451f * c.g + 0.1073969566f * c.b, 1 / 3f);
            var s = Mathf.Pow(0.0883024619f * c.r + 0.2817188376f * c.g + 0.6299787005f * c.b, 1 / 3f);
            return new Vector3(0.2104542553f * l + 0.793617785f * m - 0.0040720468f * s, 1.9779984951f * l - 2.428592205f * m + 0.4505937099f * s,
                0.0259040371f * l + 0.7827717662f * m - 0.808675766f * s);
        }

        // Where a screen cannot show it, the hue is weaker and the lightness stays.
        internal static Color To(Vector3 lab)
        {
            lab.x = Mathf.Clamp01(lab.x);
            for (var share = 1f; share > 0; share -= 0.02f)
            {
                var (a, b) = (lab.y * share, lab.z * share);
                var l = Cube(lab.x + 0.3963377774f * a + 0.2158037573f * b);
                var m = Cube(lab.x - 0.1055613458f * a - 0.0638541728f * b);
                var s = Cube(lab.x - 0.0894841775f * a - 1.291485548f * b);
                var red = 4.0767416621f * l - 3.3077115913f * m + 0.2309699292f * s;
                var green = -1.2684380046f * l + 2.6097574011f * m - 0.3413193965f * s;
                var blue = -0.0041960863f * l - 0.7034186147f * m + 1.707614701f * s;
                if (Mathf.Min(red, Mathf.Min(green, blue)) >= -0.0005f && Mathf.Max(red, Mathf.Max(green, blue)) <= 1.0005f)
                {
                    return new Color(Mathf.Clamp01(red), Mathf.Clamp01(green), Mathf.Clamp01(blue)).gamma;
                }
            }
            return new Color(Cube(lab.x), Cube(lab.x), Cube(lab.x)).gamma;
        }

        private static float Cube(float value) => value * value * value;
    }
}
