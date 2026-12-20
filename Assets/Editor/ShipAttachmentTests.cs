using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Parts hold on to each other exactly where the visible surface joins them.
    public class ShipAttachmentTests
    {
        private static readonly string[] Ids =
        {
            "tank.standard", "drive.booster", "collector.scoop", "hold.standard", "hold.large"
        };

        // Two soft tanks, each just short of a hard one. Where they melt together, they sink into it.
        [TestCase(1.52f, true)]
        [TestCase(1.38f, false)]
        public void SoftPartsThatMeltTogetherRestOnAHardOne(float z, bool held)
        {
            var hard = Tank(0, z, ClayJoin.Hard);
            var left = Tank(-0.36f, 2.65f);
            var right = Tank(0.36f, 2.65f);
            foreach (var order in new[]
                     {
                         new[] { hard, left, right }, new[] { hard, right, left }, new[] { left, hard, right },
                         new[] { right, hard, left }, new[] { left, right, hard }, new[] { right, left, hard }
                     })
            {
                CollectionAssert.AreEquivalent(held ? Array.Empty<ShipPart>() : new[] { left, right }, Loose(order));
            }
            CollectionAssert.AreEqual(new[] { left }, Loose(hard, left), "Alone it stays short of the hard tank");
            CollectionAssert.AreEqual(new[] { right }, Loose(hard, right), "Alone it stays short of the hard tank");
        }

        [TestCase(2.081333f, 0u)]
        [TestCase(2.1f, 0b100u)]
        public void AShallowContactIsFound(float z, uint loose)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(0.1660361f, -0.14f, z), Quaternion.Euler(0, -41, 0));
            tank.Join = ClayJoin.Hard;
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(PartJoinTests.Swollen(tank)).Loose);
        }

        // The raised collar of a booster reaches further than its body.
        [TestCase(1.842f, 0u)]
        [TestCase(1.9f, 0b10u)]
        public void ABoosterHoldsOnToTheHullByItsCollar(float z, uint loose)
        {
            var booster = ShipLaunchTests.Part("drive.booster", new Vector3(0, 0.378f, z));
            booster.Join = ClayJoin.Hard;
            Assert.AreEqual(loose, ShipLaunchTests.Inspect(Ship(booster)).Loose);
        }

        [TestCase(2.69f, true)]
        [TestCase(2.75f, false)]
        public void ABoosterHoldsOnToAHardPartByItsCollar(float z, bool held)
        {
            var tank = Tank(0, 1.5f, ClayJoin.Hard);
            var booster = ShipLaunchTests.Part("drive.booster", new Vector3(-0.89f, -0.14f, z));
            booster.Join = ClayJoin.Hard;
            var expected = held ? Array.Empty<ShipPart>() : new[] { booster };
            CollectionAssert.AreEqual(expected, Loose(tank, booster));
            CollectionAssert.AreEqual(expected, Loose(booster, tank));
        }

        // Faces that almost touch used to be searched all over.
        [TestCase(0, 1.03f, "hold.large", 1.6902f)]
        [TestCase(10, 1.2f, "hold.standard", 1.4702f)]
        public void NearMissesAreRuledOutEarly(float turn, float z, string id, float apart)
        {
            var rotation = Quaternion.Euler(0, turn, 0);
            var soft = ShipLaunchTests.Part("hold.large", new Vector3(0, -0.14f, z), rotation);
            var hard = ShipLaunchTests.Part(id, soft.Position + rotation * new Vector3(0, 0, apart), rotation);
            hard.Join = ClayJoin.Hard;
            var inspection = ShipLaunchTests.Inspect(Ship(soft, hard));
            Assert.AreEqual(0b100u, inspection.Loose);
            Assert.Less(inspection.Boxes, 200);
            hard.Position -= rotation * new Vector3(0, 0, 0.001f);
            Assert.AreEqual(0u, ShipLaunchTests.Inspect(Ship(soft, hard)).Loose, "Within reach");
        }

        [TestCase(57u, 150, 7)]
        [TestCase(60u, 150, 7)]
        [TestCase(91u, 60, 15)]
        public void WholeShipsHoldTogetherWhereTheirVisibleClayDoes(uint seed, int count, int most)
        {
            var random = new Unity.Mathematics.Random(seed);
            var ships = new List<ShipBlueprint>();
            using var fields = new NativeArray<ClayField>(count, Allocator.TempJob);
            using var joined = new NativeArray<uint3>(count, Allocator.TempJob);
            var input = fields;
            for (var i = 0; i < count; i++)
            {
                ships.Add(Cluster(ref random, most));
                input[i] = ShipClay.Build(ships[i]);
            }
            new FloodJob { Fields = fields, Joined = joined }.Schedule(count, 1).Complete();
            var undecided = 0;
            // Three soft parts can melt together across gaps that no two of them bridge. The rule for soft parts looks at
            // two at a time and lets go of them, and so of whatever only they hold up.
            var bridged = 0;
            var bridging = new List<(int Ship, uint Held, uint Bridged)>();
            var attached = 0;
            var loose = 0;
            var wrong = new List<string>();
            for (var i = 0; i < count; i++)
            {
                if (HasThinThread(fields[i]))
                {
                    undecided++;
                    continue;
                }
                var all = (1u << fields[i].Pieces.Length) - 1;
                // The hull comes first and is no piece.
                var held = ~(ShipLaunchTests.Inspect(ships[i]).Loose >> 1) & all;
                var (surely, possibly) = (joined[i].x, joined[i].y);
                undecided += surely == possibly ? 0 : 1;
                attached += math.countbits(surely);
                loose += math.countbits(all & ~possibly);
                // Parts that are certain count even if another part of the same ship is too close to call.
                var past = joined[i].z & ~held;
                if (past != 0)
                {
                    bridged += math.countbits(past);
                    bridging.Add((i, held, past));
                }
                if (past == 0 && (surely & ~held) != 0 || (held & ~possibly) != 0)
                {
                    wrong.Add($"{i}: held {Bits(held)}, surely {Bits(surely)}, possibly {Bits(possibly)} {JsonUtility.ToJson(ships[i])}");
                }
            }
            CheckWithoutBridges(fields, bridging, wrong);
            Debug.Log($"Compared {count - undecided} of {count} whole ships with up to {most} added parts, {undecided} too close to call, " +
                $"{bridged} parts in {bridging.Count} ships past the soft bridge. " +
                $"{attached} parts surely attached, {loose} surely loose, {wrong.Count} ships wrong");
            Assert.IsEmpty(wrong, string.Join("\n", wrong));
            Assert.Greater(count - undecided, count / 2);
            Assert.Greater(attached, 200);
            Assert.Greater(loose, count / 8);
            Assert.LessOrEqual(bridging.Count, count / 30, "Known exceptions");
        }

        // What still holds together without the known exceptions has to be attached all the same.
        private static void CheckWithoutBridges(NativeArray<ClayField> fields, List<(int Ship, uint Held, uint Bridged)> bridging,
            List<string> wrong)
        {
            using var rest = new NativeArray<ClayField>(bridging.Count, Allocator.TempJob);
            using var joined = new NativeArray<uint3>(bridging.Count, Allocator.TempJob);
            var input = rest;
            for (var i = 0; i < bridging.Count; i++)
            {
                var field = fields[bridging[i].Ship];
                for (var piece = field.Pieces.Length - 1; piece >= 0; piece--)
                {
                    if ((bridging[i].Bridged >> piece & 1) != 0)
                    {
                        field.Pieces.RemoveAt(piece);
                    }
                }
                input[i] = field;
            }
            new FloodJob { Fields = rest, Joined = joined }.Schedule(bridging.Count, 1).Complete();
            for (var i = 0; i < bridging.Count; i++)
            {
                var (ship, held, bridged) = bridging[i];
                for (int piece = 0, next = 0; piece < fields[ship].Pieces.Length; piece++)
                {
                    if ((bridged >> piece & 1) == 0 && (joined[i].x >> next++ & 1) != 0 && (held >> piece & 1) == 0)
                    {
                        wrong.Add($"{ship}: piece {piece} is held without the bridge {Bits(bridged)}, but counts as loose");
                    }
                }
            }
        }

        // Soft clay really parts at half the blend. The rule lets go a little earlier, so in between the two disagree.
        private static bool HasThinThread(in ClayField field)
        {
            var soft = new List<ShipSolid> { ShipSolid.Hull };
            foreach (var piece in field.Pieces)
            {
                foreach (var other in soft)
                {
                    var gap = piece.Hard ? 0 : new ShipSolid { Piece = piece }.Gap(other);
                    if (gap > 0.45f * field.Blend + 0.01f && gap < 0.5f * field.Blend + 0.005f)
                    {
                        return true;
                    }
                }
                if (!piece.Hard)
                {
                    soft.Add(new ShipSolid { Piece = piece });
                }
            }
            return false;
        }

        // Parts placed one after another close to the hull or an earlier part, then listed in any order.
        private static ShipBlueprint Cluster(ref Unity.Mathematics.Random random, int most)
        {
            var ship = Ship();
            var solids = new List<ShipSolid> { ShipSolid.Hull };
            var parts = random.NextInt(2, most + 1);
            var anchor = solids[0];
            var join = ClayJoin.Soft;
            var gap = 0f;
            var direction = random.NextFloat3Direction();
            while (ship.Parts.Count <= parts)
            {
                var part = ShipLaunchTests.Part(Ids[random.NextInt(Ids.Length)], Vector3.zero,
                    random.NextBool() ? Quaternion.identity : (Quaternion)random.NextQuaternionRotation());
                // Half of them go right beside the last one with the same join and gap, where the two may melt together.
                var beside = random.NextBool();
                join = beside ? join : random.NextBool() ? ClayJoin.Hard : ClayJoin.Soft;
                part.Join = join;
                gap = beside ? gap : random.NextFloat(-0.05f, random.NextBool() ? 0.08f : 0.5f);
                anchor = beside ? anchor : solids[random.NextInt(solids.Count)];
                direction = math.normalize(random.NextFloat3Direction() + (beside ? 1.5f * direction : 0));
                var near = 0f;
                var far = 5f;
                for (var i = 0; i < 12; i++)
                {
                    var middle = (near + far) / 2;
                    part.Position = anchor.Piece.Center + direction * middle;
                    (near, far) = Solid(part).Gap(anchor) > 0.001f ? (near, middle) : (middle, far);
                }
                part.Position = anchor.Piece.Center + direction * (far + gap);
                if (math.any(math.abs((float3)part.Position) > ShipBlueprint.Reach))
                {
                    continue;
                }
                solids.Add(Solid(part));
                ship.Parts.Insert(random.NextInt(1, ship.Parts.Count + 1), part);
            }
            return ship;
        }

        private static ShipPart Tank(float x, float z, ClayJoin join = ClayJoin.Soft)
        {
            var tank = ShipLaunchTests.Part("tank.standard", new Vector3(x, -0.14f, z));
            tank.Join = join;
            return tank;
        }

        private static ShipBlueprint Ship(params ShipPart[] others)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            ship.Parts.AddRange(others);
            return ship;
        }

        private static List<ShipPart> Loose(params ShipPart[] parts)
        {
            var ship = Ship(parts);
            var loose = ShipLaunchTests.Inspect(ship).Loose;
            return ship.Parts.FindAll(part => (loose >> ship.Parts.IndexOf(part) & 1) != 0);
        }

        private static ShipSolid Solid(ShipPart part)
        {
            return new ShipSolid { Piece = PartJoinTests.Piece(part) };
        }

        private static string Bits(uint mask)
        {
            return Convert.ToString(mask, 2);
        }

        // Walks through the clay from the hull on a grid, and notes which pieces it surely reaches, which ones it might, and
        // which ones it surely reaches through soft clay alone.
        [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
        private struct FloodJob : IJobParallelFor
        {
            private const float Step = 0.03f;

            [ReadOnly] internal NativeArray<ClayField> Fields;
            [WriteOnly] internal NativeArray<uint3> Joined;

            public void Execute(int index)
            {
                var field = Fields[index];
                // Distances change no faster than the point moves. Two neighbours this deep have clay all the way between
                // them. No seam or contact, which may be 0.01 wide, slips through the second grid.
                var soft = new ClayField { Blend = field.Blend };
                foreach (var piece in field.Pieces)
                {
                    if (!piece.Hard)
                    {
                        soft.Pieces.Add(piece);
                    }
                }
                var alone = Flood(soft, -Step / 2, false);
                var reached = 0u;
                for (int i = 0, next = 0; i < field.Pieces.Length; i++)
                {
                    reached |= field.Pieces[i].Hard ? 0 : (alone >> next++ & 1) << i;
                }
                Joined[index] = new uint3(Flood(field, -Step / 2, false), Flood(field, Step * 0.867f + 0.005f, true), reached);
            }

            private static uint Flood(ClayField field, float level, bool diagonal)
            {
                var reach = new float3(2.4f, 2.2f, 1.4f);
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    reach = math.max(reach, math.abs(field.Pieces[i].Center) + field.Pieces[i].Extents());
                }
                var edge = (int3)math.ceil((reach + 0.2f) / Step);
                var size = 2 * edge + 1;
                var seen = new NativeBitArray(size.x * size.y * size.z, Allocator.Temp);
                var open = new NativeList<int3>(4096, Allocator.Temp);
                open.Add(edge);
                seen.Set(Index(edge, size), true);
                while (open.Length > 0)
                {
                    var cell = open[^1];
                    open.Length--;
                    for (var i = 0; i < 27; i++)
                    {
                        var offset = new int3(i % 3, i / 3 % 3, i / 9) - 1;
                        var next = cell + offset;
                        if (!diagonal && math.csum(math.abs(offset)) != 1 || math.any(next < 0 | next >= size) ||
                            seen.IsSet(Index(next, size)))
                        {
                            continue;
                        }
                        seen.Set(Index(next, size), true);
                        var point = (float3)(next - edge) * Step;
                        if (math.min(field.Distance(point),
                                math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point))) <= level)
                        {
                            open.Add(next);
                        }
                    }
                }
                var found = 0u;
                for (var i = 0; i < field.Pieces.Length; i++)
                {
                    var center = (int3)math.round(field.Pieces[i].Center / Step) + edge;
                    found |= seen.IsSet(Index(center, size)) ? 1u << i : 0;
                }
                return found;
            }

            private static int Index(int3 cell, int3 size)
            {
                return cell.x + size.x * (cell.y + size.y * cell.z);
            }
        }
    }
}
