using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // Rests for a moment on every even step and still passes through everything in between, so no value is out of reach.
    // A whole pull ends at most two rests from where the finger alone would take it.
    internal static class LightSnap
    {
        // Where a pull has to start to go on from this value without a jump.
        internal static float Release(float value, float step, float rest)
        {
            var even = Mathf.Round(value / step) * step;
            var off = value - even;
            return Mathf.Abs(off) < 1e-4f * step
                ? even
                : even + Mathf.Sign(off) * (rest + Mathf.Abs(off) * (step - 2 * rest) / step);
        }

        internal static float Settle(float pulled, float step, float rest)
        {
            var even = Mathf.Round(pulled / step) * step;
            var off = pulled - even;
            return even + Mathf.Sign(off) * Mathf.Max(0, Mathf.Abs(off) - rest) * step / (step - 2 * rest);
        }
    }
}
