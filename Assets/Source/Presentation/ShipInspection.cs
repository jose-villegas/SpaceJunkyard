using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation
{
    // Everything that keeps a design on the ground.
    internal struct ShipInspection
    {
        internal ShipNeeds Missing;
        internal int Over;
        // One bit for each entry in the blueprint's parts list.
        internal uint Loose;
        internal bool WingsBlocked;
        internal bool Stranded;

        internal readonly bool Ready =>
            Missing == ShipNeeds.None && Over <= 0 && Loose == 0 && !WingsBlocked && !Stranded;

        // Expects a blueprint that passed TryDerive with these specs.
        internal static ShipInspection Of(ShipBlueprint blueprint, in ShipSpecs specs, int funds)
        {
            var job = new FitJob
            {
                Field = ShipClay.Build(blueprint), Result = new NativeReference<Fit>(Allocator.TempJob)
            };
            foreach (var part in blueprint.Parts)
            {
                if (part.Id == ShipClay.Wings)
                {
                    job.Wings.Add(ShipClay.Mount(part));
                }
            }
            job.Run();
            var fit = job.Result.Value;
            job.Result.Dispose();
            return new ShipInspection
            {
                Missing = specs.Missing,
                Over = specs.Price - funds,
                Loose = FindLoose(blueprint, fit),
                WingsBlocked = fit.Blocked,
                Stranded = specs.Flightworthy && !FirstTrip.CanFinish(specs)
            };
        }

        private static uint FindLoose(ShipBlueprint blueprint, in Fit fit)
        {
            var loose = 0u;
            var clay = 0;
            var wings = 0;
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                var attached = id == ShipClay.Hull ||
                    (id == ShipClay.Wings ? fit.Wings >> wings++ & 1 : fit.Clay >> clay++ & 1) != 0;
                loose |= attached ? 0 : 1u << i;
            }
            return loose;
        }

        // Attached clay modules and wings, in the order they were added to the job.
        private struct Fit
        {
            internal uint Clay;
            internal uint Wings;
            internal bool Blocked;
        }

        private struct Solid
        {
            internal ClayPiece Piece;
            // Inner half size and corner radius. Zero for a clay module, which has its own shape.
            internal float4 Block;

            internal readonly float Distance(float3 point)
            {
                return Block.w > 0
                    ? ClayPiece.RoundedBlock(Piece.Local(point), Block.xyz, Block.w)
                    : Piece.Distance(point);
            }

            // Closest point on the surface, or the point itself if it is already inside.
            internal readonly float3 Pull(float3 point)
            {
                var distance = Distance(point);
                if (distance <= 0)
                {
                    return point;
                }
                var slope = float3.zero;
                for (var axis = 0; axis < 3; axis++)
                {
                    var step = float3.zero;
                    step[axis] = 0.002f;
                    slope[axis] = Distance(point + step) - Distance(point - step);
                }
                return point - distance * math.normalizesafe(slope);
            }
        }

        [BurstCompile]
        private struct FitJob : IJob
        {
            private const float Contact = 0.01f;
            private const int Turns = 24;
            private const int Steps = 6;

            internal ClayField Field;
            internal FixedList512Bytes<ClayPiece> Wings;
            internal NativeReference<Fit> Result;

            public void Execute()
            {
                var fit = new Fit { Clay = AttachClay() };
                for (var i = 0; i < Wings.Length; i++)
                {
                    // Both arms need a hold. Wings never hold up other parts.
                    if (Holds(Spar(Wings[i], 1), fit.Clay, 0) && Holds(Spar(Wings[i], -1), fit.Clay, 0))
                    {
                        fit.Wings |= 1u << i;
                    }
                    fit.Blocked |= Blocked(i);
                }
                Result.Value = fit;
            }

            private readonly uint AttachClay()
            {
                // Soft clay bridges a gap of half the blend distance. Stop a little short of the thinnest thread.
                var bridge = 0.45f * Field.Blend;
                var attached = 0u;
                uint previous;
                do
                {
                    previous = attached;
                    for (var i = 0; i < Field.Pieces.Length; i++)
                    {
                        if ((attached >> i & 1) == 0 && Holds(new Solid { Piece = Field.Pieces[i] }, attached, bridge))
                        {
                            attached |= 1u << i;
                        }
                    }
                }
                while (attached != previous);
                return attached;
            }

            private readonly bool Holds(in Solid part, uint attached, float bridge)
            {
                if (Gap(part, Fixed(ClayField.HullCenter, ClayField.HullBlock)) <= bridge + Contact ||
                    Gap(part, Cabin()) <= Contact || Gap(part, Tail()) <= Contact)
                {
                    return true;
                }
                for (var i = 0; i < Field.Pieces.Length; i++)
                {
                    if ((attached >> i & 1) != 0 &&
                        Gap(part, new Solid { Piece = Field.Pieces[i] }) <= bridge + Contact)
                    {
                        return true;
                    }
                }
                return false;
            }

            // Bouncing between the two surfaces closes in on the shortest gap.
            private static float Gap(in Solid a, in Solid b)
            {
                var point = a.Piece.Center;
                var gap = float.MaxValue;
                for (var i = 0; i < 40 && gap > 0.001f; i++)
                {
                    point = b.Pull(point);
                    gap = math.min(gap, math.max(0, a.Distance(point)));
                    point = a.Pull(point);
                }
                return gap;
            }

            // Follows the panels from folded to open while the Sun circles the ship.
            private readonly bool Blocked(int wing)
            {
                for (var step = 0; step <= Steps; step++)
                {
                    var deployment = (float)step / Steps;
                    // The folded stack ignores the Sun.
                    var turns = deployment > SolarAim.TiltStart ? Turns : 1;
                    for (var turn = 0; turn < turns; turn++)
                    {
                        math.sincos(math.PI2 * turn / turns, out var x, out var z);
                        var sun = new float3(x, 0, z);
                        for (var leaf = 0; leaf < 2 * SolarLeaf.Count; leaf++)
                        {
                            if (Collides(wing, Leaf(Wings[wing], leaf, deployment, sun), deployment, sun))
                            {
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            private readonly bool Collides(int wing, in ClayPiece leaf, float deployment, float3 sun)
            {
                var reach = math.length(SolarLeaf.Size);
                var nearShip = Obstacle(leaf.Center) < reach;
                for (var x = -2; x <= 2 && nearShip; x++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        if (Obstacle(Sample(leaf, x, z)) < 0)
                        {
                            return true;
                        }
                    }
                }
                for (var i = 0; i < Wings.Length; i++)
                {
                    if (i != wing && Tangles(leaf, Wings[i], deployment, sun))
                    {
                        return true;
                    }
                }
                return false;
            }

            private static bool Tangles(in ClayPiece leaf, in ClayPiece other, float deployment, float3 sun)
            {
                var near = Spar(other, 1);
                var far = Spar(other, -1);
                for (var i = 0; i < 2 * SolarLeaf.Count; i++)
                {
                    var blade = Leaf(other, i, deployment, sun);
                    for (var x = -2; x <= 2; x++)
                    {
                        for (var z = -1; z <= 1; z++)
                        {
                            var point = Sample(leaf, x, z);
                            if (math.all(math.abs(blade.Local(point)) < SolarLeaf.Size) ||
                                near.Distance(point) < 0 || far.Distance(point) < 0)
                            {
                                return true;
                            }
                        }
                    }
                }
                return false;
            }

            // A grid over the middle of the panel, out to its edges.
            private static float3 Sample(in ClayPiece leaf, int x, int z)
            {
                return leaf.Center + math.rotate(leaf.Rotation, new float3(0.5f * x, 0, z) * SolarLeaf.Size);
            }

            private readonly float Obstacle(float3 point)
            {
                return math.min(math.min(Field.Distance(point), Cabin().Distance(point)),
                    math.min(Tail().Distance(point), Antenna().Distance(point)));
            }

            private static ClayPiece Leaf(in ClayPiece wing, int index, float deployment, float3 sun)
            {
                var side = index < SolarLeaf.Count ? 1 : -1;
                var mount = math.mul(wing.Rotation, quaternion.RotateY(side > 0 ? 0 : math.PI));
                var tilt = SolarAim.Tilt(math.rotate(math.conjugate(mount), sun), deployment);
                var pose = new SolarLeaf { Index = index % SolarLeaf.Count, Pitch = SolarLeaf.DefaultPitch }
                    .Pose(deployment, tilt);
                return new ClayPiece
                {
                    Center = wing.Center + math.rotate(wing.Rotation, new float3(0, 0, side * ShipClay.HingeDistance)) +
                        math.rotate(mount, pose.Position),
                    Rotation = math.mul(mount, pose.Rotation)
                };
            }

            private static Solid Spar(in ClayPiece wing, int side)
            {
                var spar = Fixed(wing.Center + math.rotate(wing.Rotation, new float3(0, 0, 2 * side)), ShipClay.Spar);
                spar.Piece.Rotation = wing.Rotation;
                return spar;
            }

            // The details modelled onto every hull, as rounded boxes around their meshes.
            private static Solid Cabin()
            {
                return Fixed(new float3(-0.92f, 1, 0), new float4(0.9f, 0.2f, 0.73f, 0.6f));
            }

            private static Solid Tail()
            {
                return Fixed(new float3(1.42f, 0.98f, 0), new float4(0.54f, 0.66f, 0.04f, 0.2f));
            }

            private static Solid Antenna()
            {
                return Fixed(new float3(0.07f, 2.1f, 0.17f), new float4(0.1f, 0.33f, 0.01f, 0.2f));
            }

            private static Solid Fixed(float3 center, float4 block)
            {
                return new Solid
                {
                    Piece = new ClayPiece { Center = center, Rotation = quaternion.identity }, Block = block
                };
            }
        }
    }
}
