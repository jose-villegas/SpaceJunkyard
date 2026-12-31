using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    // One flat lump of a cloud.
    internal struct CloudLump
    {
        public int Bank;
        public float3 Middle;
        public float Radius;
    }

    // Clouds as one mesh: every lump is a flat ball, and where lumps of a bank meet they melt together.
    internal static class PlanetClouds
    {
        internal const float Flat = 1.5f;
        private const float Soft = 0.45f;
        // A corner this deep inside its bank is hidden by the other lumps.
        private const float Hidden = 0.12f;
        private const float Nudge = 0.02f;
        private const int Steps = 3;

        internal static (List<float3> Points, List<float3> Normals, List<int> Corners) Make(CloudLump[] lumps)
        {
            var (points, normals, corners) = (new List<float3>(), new List<float3>(), new List<int>());
            var (ball, faces) = Ball();
            foreach (var bank in lumps.GroupBy(lump => lump.Bank).Select(group => group.ToArray()))
            {
                foreach (var lump in bank)
                {
                    Add(lump, bank);
                }
            }
            return (points, normals, corners);

            void Add(CloudLump lump, CloudLump[] bank)
            {
                var up = math.normalize(lump.Middle);
                var side = math.normalize(math.cross(math.abs(up.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0), up));
                var turned = new float3x3(side, up / Flat, math.cross(side, up));
                var places = ball.Select(corner => lump.Middle + math.mul(turned, corner) * lump.Radius).ToArray();
                var hidden = places.Select(place => Way(bank, place) < -Hidden).ToArray();
                var kept = new Dictionary<int, int>();
                foreach (var face in faces.Where(face => !(hidden[face.x] && hidden[face.y] && hidden[face.z])))
                {
                    corners.Add(Keep(face.x));
                    corners.Add(Keep(face.y));
                    corners.Add(Keep(face.z));
                }

                int Keep(int corner)
                {
                    if (!kept.TryGetValue(corner, out var index))
                    {
                        index = points.Count;
                        kept.Add(corner, index);
                        var place = hidden[corner] ? places[corner] : Onto(bank, places[corner]);
                        points.Add(place);
                        normals.Add(Outward(bank, place));
                    }
                    return index;
                }
            }
        }

        // Out to the skin of the whole bank, which bulges where two lumps meet.
        private static float3 Onto(CloudLump[] bank, float3 place)
        {
            for (var i = 0; i < Steps; i++)
            {
                place -= Outward(bank, place) * Way(bank, place);
            }
            return place;
        }

        private static float3 Outward(CloudLump[] bank, float3 place)
        {
            var (x, y, z) = (new float3(Nudge, 0, 0), new float3(0, Nudge, 0), new float3(0, 0, Nudge));
            return math.normalize(new float3(Way(bank, place + x) - Way(bank, place - x), Way(bank, place + y) - Way(bank, place - y),
                Way(bank, place + z) - Way(bank, place - z)));
        }

        // Negative inside. Never more than the true way.
        private static float Way(CloudLump[] bank, float3 place)
        {
            var way = 1000f;
            foreach (var lump in bank)
            {
                var off = place - lump.Middle;
                var up = math.normalize(lump.Middle);
                var rise = math.dot(off, up);
                var next = math.length(off + up * (rise * (Flat - 1))) - lump.Radius;
                way = ClayField.Melt(way, next / Flat, Soft);
            }
            return way;
        }

        // Eighty triangles: twenty of them, each cut into four.
        private static (float3[] Corners, int3[] Faces) Ball()
        {
            var golden = (1 + math.sqrt(5f)) / 2;
            var corners = new List<float3>();
            for (var i = 0; i < 12; i++)
            {
                var axis = i / 4;
                corners.Add(math.normalize(new float3 { [axis] = i % 2 * 2 - 1, [(axis + 1) % 3] = (i / 2 % 2 * 2 - 1) * golden }));
            }
            var edge = 2.1f / math.sqrt(1 + golden * golden);
            var faces = new List<int3>();
            for (var a = 0; a < 12; a++)
            {
                for (var b = a + 1; b < 12; b++)
                {
                    for (var c = b + 1; c < 12; c++)
                    {
                        if (Near(a, b) && Near(b, c) && Near(a, c))
                        {
                            Split(math.dot(math.cross(corners[b] - corners[a], corners[c] - corners[a]), corners[a]) > 0 ? new int3(a, b, c) : new int3(a, c, b));
                        }
                    }
                }
            }
            return (corners.ToArray(), faces.ToArray());

            bool Near(int a, int b)
            {
                return math.distance(corners[a], corners[b]) < edge;
            }

            void Split(int3 face)
            {
                var middle = new int3(Middle(face.x, face.y), Middle(face.y, face.z), Middle(face.z, face.x));
                faces.Add(new int3(face.x, middle.x, middle.z));
                faces.Add(new int3(face.y, middle.y, middle.x));
                faces.Add(new int3(face.z, middle.z, middle.y));
                faces.Add(middle);
            }

            int Middle(int a, int b)
            {
                var place = math.normalize(corners[a] + corners[b]);
                var known = corners.FindIndex(corner => math.distancesq(corner, place) < 0.0001f);
                if (known < 0)
                {
                    known = corners.Count;
                    corners.Add(place);
                }
                return known;
            }
        }
    }
}
