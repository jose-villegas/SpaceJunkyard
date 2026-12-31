using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Models;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using static SpaceJunkyard.Presentation.Editor.DefinitionChecks;

namespace SpaceJunkyard.Presentation.Editor
{
    // Works a planet definition out to its meshes and its map. Checks everything before anything is made, and refuses what it
    // cannot make with a FormatException that says why.
    internal static class PlanetBake
    {
        internal const int MapSize = 1024;
        // Squares along one side of the cube. 12,288 triangles, as many as the planet before had.
        internal const int Cells = 32;
        // How wide the edges between colours are to each side: in the map less than a texel, at the corners as much as needed.
        private const float MapEdge = 0.02f;
        private const float CornerEdge = 0.05f;
        internal const float MostMountain = 2;
        // In radii, 18.85 for a Ball of 34. The camera keeps farther away, see FlightLook.Clearance.
        internal const float MostHigh = 1.1088f;
        private const int Batch = 64;

        internal static BakedPlanet Bake(PlanetDefinition definition, int mapSize = MapSize)
        {
            Expect(!string.IsNullOrEmpty(definition.Id), "A planet needs an Id.");
            var radius = Within(definition.Ball, 10, 100, "Ball") / 2;
            var look = definition.Look ?? throw new FormatException("A planet needs a Look.");
            ExpectColors(definition.Colors ?? throw new FormatException("A planet needs Colors."));
            var forms = Each(definition.Shapes, "Shapes", shape => (shape.Tag, Form: Form(shape, radius)));
            var shapes = forms.ToLookup(form => form.Tag, form => form.Form);
            foreach (var tag in shapes.Select(group => group.Key))
            {
                Expect(tag == "mountain" || !shapes[tag].First().Cuts, $"The first {tag} can only be added.");
            }
            Expect(shapes["continent"].Any(), "A planet needs a continent. Others do not work yet.");
            var lumps = Each(definition.Clouds, "Clouds", lump => Lump(lump, radius));
            Expect(lumps.Length > 0, "A planet needs Clouds. Others do not work yet.");
            var height = Height(look, radius);
            using var continents = Forms("continent");
            using var woods = Forms("wood");
            using var dryLands = Forms("dry");
            using var ices = Forms("ice");
            using var mountains = Forms("mountain");
            (height.Continents, height.Woods, height.DryLands, height.Ices, height.Mountains) = (continents, woods, dryLands, ices, mountains);
            var paint = PlanetPaint.From(definition.Colors);
            var ground = Ground(height, paint);
            var clouds = PlanetClouds.Make(lumps);
            var (texels, highest) = Texels(height, paint, mapSize);
            highest = math.max(radius + highest, ground.Points.Concat(clouds.Points).Max(math.length));
            Expect(highest <= MostHigh * radius,
                FormattableString.Invariant($"The planet reaches {highest:0.####} from its middle. {MostHigh * radius:0.####} is the most, or the camera could get into it."));
            // Only now, because nobody would throw away the assets of a definition that was refused.
            var planet = ScriptableObject.CreateInstance<BakedPlanet>();
            (planet.Radius, planet.Highest) = (radius, highest);
            planet.Map = Map(texels, mapSize);
            planet.Ground = Shape("Ground", radius, ground.Points, ground.Normals, ground.Corners);
            planet.Ground.SetColors(ground.Colors);
            planet.Clouds = Shape("Clouds", radius, clouds.Points, clouds.Normals, clouds.Corners);
            return planet;

            NativeArray<PlanetForm> Forms(string tag)
            {
                return new NativeArray<PlanetForm>(shapes[tag].ToArray(), Allocator.TempJob);
            }
        }

        internal static PlanetHeight Height(PlanetLook look, float radius)
        {
            return new PlanetHeight
            {
                Radius = radius,
                Wobble = Within(look.Wobble, 0, 2, "Wobble"),
                WobbleScale = Within(look.WobbleScale, 0, 2, "WobbleScale"),
                LandHigh = Within(look.LandHigh, 0, 2, "LandHigh"),
                LandRound = Within(look.LandRound, 0.05, 2, "LandRound"),
                LandRise = Within(look.LandRise, 0, 2, "LandRise"),
                LandDents = Within(look.LandDents, 0, 1, "LandDents"),
                Beach = Within(look.Beach, 0, 2, "Beach"),
                WoodHigh = Within(look.WoodHigh, 0, 1, "WoodHigh"),
                DryHigh = Within(look.DryHigh, 0, 1, "DryHigh"),
                IceHigh = Within(look.IceHigh, 0, 2, "IceHigh"),
                Peak = Within(look.Peak, 0, 1, "Peak")
            };
        }

        private static void ExpectColors(PlanetColors colors)
        {
            Within(colors.AirThick, 0.001, 0.2, "AirThick");
            foreach (var (name, color) in new[]
            {
                ("Sea", colors.Sea), ("Shallow", colors.Shallow), ("Sand", colors.Sand), ("Land", colors.Land), ("Wood", colors.Wood),
                ("Dry", colors.Dry), ("Rock", colors.Rock), ("Snow", colors.Snow), ("Ice", colors.Ice), ("Cloud", colors.Cloud),
                ("Air", colors.Air), ("DayLine", colors.DayLine)
            })
            {
                Expect(color?.Length == 3, $"The colour {name} needs red, green and blue.");
                foreach (var share in color)
                {
                    Within(share, 0, 1, name);
                }
            }
        }

        internal static PlanetForm Form(PlanetShape shape, float radius)
        {
            Expect(shape.Tag is "continent" or "wood" or "dry" or "ice" or "mountain", $"This game does not know the tag {shape.Tag}.");
            var mountain = shape.Tag == "mountain";
            var ends = shape.To is { Length: > 0 };
            Expect(shape.Does is null or "" or "cut", $"This game does not know what a shape does that says {shape.Does}.");
            Expect(!mountain || !ends && shape.Does != "cut" && shape.Soft == 0, "A mountain has no To, no Does and no Soft.");
            Expect(mountain || shape.High == 0, "Only a mountain has a High.");
            var form = new PlanetForm { From = Direction(shape.Place, "Place") * radius, Long = ends, Cuts = shape.Does == "cut" };
            form.To = ends ? Direction(shape.To, "To") * radius : form.From;
            Expect(!ends || math.distance(form.From, form.To) is var length && length > 0.01f && length < 1.9f * radius,
                "The ends of a long shape are neither in one place nor on opposite sides.");
            form.Radius = Within(shape.Size, 0.3, 30, "Size") / 2;
            form.Soft = Within(shape.Soft, 0, 2, "Soft");
            form.High = mountain ? Within(shape.High, 0.1, MostMountain, "High") : 0;
            return form;
        }

        private static CloudLump Lump(PlanetLump lump, float radius)
        {
            return new CloudLump
            {
                Bank = lump.Bank,
                Middle = Direction(lump.Place, "Place") * (radius + Within(lump.Up, 0, 5, "Up")),
                Radius = Within(lump.Size, 0.3, 10, "Size") / 2
            };
        }

        // Not compressed yet: the import does that for its platform.
        private static Cubemap Map(Color32[] texels, int size)
        {
            var map = new Cubemap(size, GraphicsFormat.R8G8B8A8_SRGB, TextureCreationFlags.MipChain)
            {
                name = "Map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear
            };
            for (var side = 0; side < 6; side++)
            {
                map.SetPixelData(texels, 0, (CubemapFace)side, side * size * size);
            }
            map.Apply(true, false);
            return map;
        }

        // Side after side, row after row from the top.
        internal static (Color32[] Texels, float Highest) Texels(PlanetHeight height, PlanetPaint paint, int size)
        {
            using var texels = new NativeArray<Color32>(6 * size * size, Allocator.TempJob);
            using var heights = new NativeArray<float>(texels.Length, Allocator.TempJob);
            new MapJob { Height = height, Paint = paint, Size = size, Texels = texels, Heights = heights }.Schedule(texels.Length, Batch).Complete();
            return (texels.ToArray(), heights.Max());
        }

        private static Color32 Bytes(float3 color, float last)
        {
            var bytes = (int4)math.round(255 * new float4(color, last));
            return new Color32((byte)bytes.x, (byte)bytes.y, (byte)bytes.z, (byte)bytes.w);
        }

        private static (float3[] Points, float3[] Normals, int[] Corners, Color32[] Colors) Ground(PlanetHeight height, PlanetPaint paint)
        {
            var (directions, squares) = PlanetGrid.Make(Cells);
            using var places = new NativeArray<float3>(directions, Allocator.TempJob);
            using var corners = new NativeArray<GroundCorner>(directions.Length, Allocator.TempJob);
            using var still = new NativeArray<bool>(directions.Length, Allocator.TempJob);
            var job = new GroundJob { Height = height, Paint = paint, Directions = places, Still = still, Corners = corners, Cell = 0.5f * math.PI * height.Radius / Cells };
            job.Schedule(corners.Length, Batch).Complete();
            var made = corners.ToArray();
            var triangles = squares.SelectMany(Halves).ToArray();
            // Where corners moved onto a coast a triangle can fold over. Back where they came from none can, because the ground
            // only rises straight up.
            while (Folded().Where(corner => !job.Still[corner]).ToArray() is { Length: > 0 } folded)
            {
                foreach (var corner in folded)
                {
                    job.Still[corner] = true;
                }
                job.Schedule(corners.Length, Batch).Complete();
                made = corners.ToArray();
                triangles = squares.SelectMany(Halves).ToArray();
            }
            return (made.Select(corner => corner.Place).ToArray(), made.Select(corner => corner.Normal).ToArray(), triangles,
                made.Select(corner => corner.Color).ToArray());

            IEnumerable<int> Folded()
            {
                for (var i = 0; i < triangles.Length; i += 3)
                {
                    var (a, b, c) = (made[triangles[i]].Place, made[triangles[i + 1]].Place, made[triangles[i + 2]].Place);
                    if (math.dot(math.cross(b - a, c - a), a) <= 0)
                    {
                        yield return triangles[i];
                        yield return triangles[i + 1];
                        yield return triangles[i + 2];
                    }
                }
            }

            // Cut from corner to corner where they are more alike, so that a cut follows the coast instead of crossing it.
            int[] Halves(int4 square)
            {
                var (one, other) = (Step(square.x, square.z), Step(square.y, square.w));
                return one <= other
                    ? new[] { square.x, square.y, square.z, square.x, square.z, square.w }
                    : new[] { square.y, square.z, square.w, square.y, square.w, square.x };
            }

            float Step(int a, int b)
            {
                return math.abs(math.length(made[a].Place) - math.length(made[b].Place));
            }
        }

        private static Mesh Shape(string name, float radius, IEnumerable<float3> points, IEnumerable<float3> normals, IEnumerable<int> corners)
        {
            // The most lumps a definition may have, and the ground, have far fewer corners than such a mesh can.
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(points.Select(point => (Vector3)(point / (2 * radius))).ToArray());
            mesh.SetNormals(normals.Select(normal => (Vector3)normal).ToArray());
            mesh.SetTriangles(corners.ToArray(), 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // North is up. Seen from above the north, longitudes go round against the clock, as on a map.
        internal static float3 Direction(double[] place, string what)
        {
            Expect(place?.Length == 2, $"A {what} needs a latitude and a longitude.");
            Within(place[0], -90, 90, "latitude");
            Within(place[1], -180, 180, "longitude");
            var (up, outward) = Turn(place[0]);
            var (side, ahead) = Turn(place[1]);
            return math.normalize(new float3((float)(outward * ahead), (float)up, (float)(outward * side)));
        }

        // Sine and cosine, summed up by hand: those of the system differ in the last digit from one machine to the next.
        private static (double Sine, double Cosine) Turn(double degrees)
        {
            var angle = degrees * (Math.PI / 180);
            var (sine, cosine, term) = (0.0, 0.0, 1.0);
            for (var i = 0; i < 40; i += 2)
            {
                cosine += term;
                term *= angle / (i + 1);
                sine += term;
                term *= -angle / (i + 2);
            }
            return (sine, cosine);
        }

        private struct GroundCorner
        {
            public float3 Place;
            public float3 Normal;
            public Color32 Color;
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        private struct MapJob : IJobParallelFor
        {
            public PlanetHeight Height;
            public PlanetPaint Paint;
            public int Size;
            [WriteOnly] public NativeArray<Color32> Texels;
            [WriteOnly] public NativeArray<float> Heights;

            public void Execute(int index)
            {
                var inSide = index % (Size * Size);
                var point = Height.At(PlanetGrid.Texel(index / (Size * Size), inSide % Size, inSide / Size, Size));
                var paint = Paint.At(point, MapEdge);
                Texels[index] = Bytes(PlanetPaint.Stored(paint.xyz), paint.w);
                Heights[index] = point.Height;
            }
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        private struct GroundJob : IJobParallelFor
        {
            // How far to each side the slope is measured.
            private const float Nudge = 0.12f;
            private const float SnapNudge = 0.03f;
            private const int SnapSteps = 3;
            // In cells. Farther, and near the corners of the cube a triangle would fold over.
            private const float MostMove = 0.35f;

            public PlanetHeight Height;
            public PlanetPaint Paint;
            [ReadOnly] public NativeArray<float3> Directions;
            // Corners that may not move onto a coast.
            [ReadOnly] public NativeArray<bool> Still;
            [WriteOnly] public NativeArray<GroundCorner> Corners;
            // How far apart the corners are.
            public float Cell;

            public void Execute(int index)
            {
                var direction = Still[index] ? Directions[index] : Snap(Directions[index]);
                var (x, y) = Across(direction);
                var point = Height.At(direction);
                var step = Nudge / Height.Radius;
                var normal = math.cross(Place(direction + x * step) - Place(direction - x * step), Place(direction + y * step) - Place(direction - y * step));
                Corners[index] = new GroundCorner
                {
                    Place = direction * (Height.Radius + point.Height),
                    Normal = math.normalize(normal),
                    // Roots lose less of a dark colour in a byte.
                    Color = Bytes(math.sqrt(Paint.Plain(point, CornerEdge)), Open(direction, x, y, point.Height))
                };
            }

            // Corners close to a coast or to the edge of the ice move onto it. Between them the edge would be a saw.
            private float3 Snap(float3 direction)
            {
                var point = Height.At(direction);
                var ice = math.abs(point.Ice) < math.abs(point.Land);
                if (math.abs(ice ? point.Ice : point.Land) > MostMove * Cell)
                {
                    return direction;
                }
                var start = direction;
                for (var i = 0; i < SnapSteps; i++)
                {
                    var (x, y) = Across(direction);
                    var way = Way(direction, ice);
                    var slope = new float2(Way(math.normalize(direction + x * (SnapNudge / Height.Radius)), ice) - way,
                        Way(math.normalize(direction + y * (SnapNudge / Height.Radius)), ice) - way) / SnapNudge;
                    var move = way / math.max(0.2f, math.lengthsq(slope)) / Height.Radius;
                    direction = math.normalize(direction - (x * slope.x + y * slope.y) * move);
                }
                return math.distance(start, direction) * Height.Radius < MostMove * Cell ? direction : start;
            }

            private float Way(float3 direction, bool ice)
            {
                var point = Height.At(direction);
                return ice ? point.Ice : point.Land;
            }

            private float3 Place(float3 toward)
            {
                var direction = math.normalize(toward);
                return direction * (Height.Radius + Height.At(direction).Height);
            }

            // How much of the sky the ground around leaves free: three rings of eight points, each ring turned a little.
            private float Open(float3 direction, float3 x, float3 y, float height)
            {
                var covered = 0f;
                for (var ring = 0; ring < 3; ring++)
                {
                    var far = ring == 0 ? 0.18f : ring == 1 ? 0.45f : 0.9f;
                    var turn = ring == 0 ? new float2(1, 0) : ring == 1 ? new float2(0.96f, 0.28f) : new float2(0.8f, 0.6f);
                    for (var i = 0; i < 8; i++)
                    {
                        turn = i == 4 ? new float2(turn.x - turn.y, turn.x + turn.y) * math.SQRT2 / 2 : new float2(-turn.y, turn.x);
                        var there = Height.At(math.normalize(direction + (x * turn.x + y * turn.y) * (far / Height.Radius))).Height;
                        covered += math.saturate((there - height) / far - 0.06f);
                    }
                }
                return math.saturate(1 - covered / 16);
            }

            private static (float3 X, float3 Y) Across(float3 direction)
            {
                var x = math.normalize(math.cross(math.abs(direction.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0), direction));
                return (x, math.cross(direction, x));
            }
        }
    }
}
