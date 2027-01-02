using NUnit.Framework;
using SpaceJunkyard.Presentation.Editor;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace SpaceJunkyard.Tests.Yard
{
    // The last step of the yard's bake. It runs on the processor, so it needs no card.
    public sealed class YardDenoiserTests
    {
        private const int Width = 256;
        private const int Height = 128;
        private const float Lamp = 40;

        // Two paints side by side in even light: the grain goes, the edge and the light stay, and lamps are left out.
        [Test]
        public void TheGrainGoesAndTheEdgeStays()
        {
            var random = new Random(7);
            using var layers = new YardDenoiser(new Vector2Int(Width, Height), true, true);
            var before = 0.0;
            for (var i = 0; i < Width * Height; ++i)
            {
                var clean = Clean(i);
                // Mostly a little too dark, now and then far too bright, as light from few paths is.
                var light = clean * -math.log(1 - random.NextFloat3());
                before += math.csum(math.abs(light - clean));
                layers.Put(i, new YardSavedPixel { Light = new float4(light + Lamp, 1), Emission = Lamp, Key = light.x, Over = light.y, Paint = clean, Face = new float3(0, 1, 0) });
            }
            layers.Clean();
            double after = 0, sum = 0, whole = 0, key = 0, over = 0, edge = 0;
            for (var i = 0; i < Width * Height; ++i)
            {
                var (clean, seen) = (Clean(i), layers.Take(i));
                after += math.csum(math.abs(seen.Light - clean));
                sum += math.csum(seen.Light);
                whole += math.csum(clean);
                key += math.abs(seen.Key - clean.x);
                over += math.abs(seen.Over - clean.y);
                edge += math.abs(i % Width - Width / 2 + 0.5) < 1 ? math.abs(seen.Light.x - clean.x) : 0;
            }
            Assert.Less(after, before / 8);
            Assert.AreEqual(whole, sum, whole * 0.03);
            Assert.Less(key / (Width * Height), 0.03, "The key's part.");
            Assert.Less(over / (Width * Height), 0.03, "The part from above.");
            Assert.Less(edge / (2 * Height), 0.08, "Beside the edge.");
        }

        private static float3 Clean(int place) => place % Width < Width / 2 ? new float3(0.1f, 0.1f, 0.1f) : new float3(0.5f, 0.4f, 0.2f);
    }
}
