using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // What the ship gets of the light over its yard. The game lights the ship with this, so that it fits the baked hall.
    internal readonly struct YardOverheadLight
    {
        private const int Side = 48;
        private const int Steps = 96;

        // Falls on a face that looks at it, in the units of the picture.
        internal readonly float3 Light;
        // Towards it, in the dock's own space.
        internal readonly float3 Way;
        // How far it reaches around that way, for each unit of height: the radius of an even disc that is as soft.
        internal readonly float Spread;

        private YardOverheadLight(float3 light, float3 way, float spread)
        {
            (Light, Way, Spread) = (light, way, spread);
        }

        // At the middle of the dock, above which the ship turns. Nothing of the yard is in the way there.
        internal static YardOverheadLight OnShip(YardDefinition yard, float3 hue)
        {
            var light = yard.Overhead;
            var (middle, reach) = YardCheck.OverheadPlace(light);
            var (beam, media) = (YardCheck.Beam(light), new YardMedia(yard));
            // For each of the places that are looked at.
            var bright = YardCheck.Brightness(light) * 4 * reach.x * reach.y / (Side * Side); // literal-ok: both halves of both sides
            float3 sum = 0, slopes = 0;
            float all = 0, squares = 0;
            for (var i = 0; i < Side * Side; i++)
            {
                var at = new float2(i % Side + 0.5f, i / Side + 0.5f) * 2 / Side - 1;
                var to = middle + new float3(at.x * reach.x, 0, at.y * reach.y);
                var far = math.length(to);
                var way = to / far;
                var much = bright * math.pow(way.y, beam) / (far * far) * math.exp(-Dimmed(media, to));
                sum += much * way;
                var slope = new float3(way.x, 0, way.z) / way.y;
                (slopes, squares, all) = (slopes + much * slope, squares + much * math.lengthsq(slope), all + much);
            }
            // Of an even disc the mean square is half the radius squared.
            var spread = math.sqrt(2 * math.max(0, squares / all - math.lengthsq(slopes / all)));
            var turn = float3x3.RotateY(-math.radians((float)yard.Turn));
            return new YardOverheadLight(hue * math.length(sum), math.mul(turn, math.normalize(sum)), spread);
        }

        // Dust that throws light mostly onwards takes little of it away: what it turns still comes from above. Only the rest
        // counts as lost, as similarity theory has it.
        private static float Dimmed(in YardMedia media, float3 to)
        {
            var lost = media.Absorption + media.Scattering * (1 - media.Forward);
            if (lost <= 0)
            {
                return 0;
            }
            var dust = 0f;
            for (var i = 0; i < Steps; i++)
            {
                var p = to * ((i + 0.5f) / Steps);
                if (math.all(p > media.Low) && math.all(p < media.High))
                {
                    var open = media.Shell.x > 0 ? math.smoothstep(media.Shell.x * media.Shell.x, media.Shell.y * media.Shell.y, math.lengthsq(p)) : 1;
                    dust += open * (media.Fade > 0 ? math.smoothstep(0, media.Fade, p.y - media.Low.y) : 1);
                }
            }
            return lost * dust * math.length(to) / Steps;
        }
    }
}
