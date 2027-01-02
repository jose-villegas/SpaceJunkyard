using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // How many of a part there are, itself among them, and what they stand around. Two are left and right of the ship, more are
    // in a ring. None says nothing about where the part goes, not even that one belongs in the middle.
    internal struct Symmetry
    {
        // Degrees between the places around the line that a part and its copies can take, counted from the top of the ship, so a step is always
        // the same place. This many divide evenly into every ring. 0 leaves them free, and less than 12 are too many to show.
        internal const float Step = 15;
        // A part this near to a step is on it. The clay can hold it a little beside.
        private const float On = 2;

        // Places around the ship, with those of copies that were removed. Such a gap is a bit here, counted from the first one.
        internal int Count;
        internal uint Gaps;
        // In the middle, where they would touch, they become one. Not with others hanging on them.
        internal bool Joins;
        internal CoreLine Core;

        // For copies that have these places in a ring of so many, seen from this one of them.
        internal static Symmetry Around(int ring, IReadOnlyList<int> slots, int first)
        {
            var gaps = ~0u;
            foreach (var slot in slots)
            {
                gaps &= ~(1u << (slot - slots[first] + ring) % ring);
            }
            return new Symmetry { Count = ring, Gaps = gaps };
        }

        // The place that this one of the copies has.
        internal readonly int Number(int copy)
        {
            var number = 0;
            while (number < Count && (IsGap(number) || copy-- > 0))
            {
                number++;
            }
            return number;
        }

        private readonly bool IsGap(int number)
        {
            return (Gaps >> number & 1) != 0;
        }

        // Where the copy with this number goes from here as the first one goes from there to there, turning about this point of
        // the part, its centre of mass: the same way, mirrored or turned around the ship.
        internal readonly Pose Move(Pose first, Pose to, Pose copy, int number, float3 mass)
        {
            var turn = math.normalize(math.mul(to.rotation, math.conjugate(first.rotation)));
            var arm = math.rotate(first.rotation, mass);
            var way = (float3)(to.position - first.position) - arm + math.rotate(turn, arm);
            if (Count == 2)
            {
                (way.z, arm.z) = (-way.z, -arm.z);
                turn.value *= new float4(-1, -1, 1, 1);
            }
            else
            {
                var round = Round(Core.At(first.position), number);
                way = math.rotate(round, way);
                turn = math.mul(math.mul(round, turn), math.conjugate(round));
                arm = math.rotate(copy.rotation, mass);
            }
            return new Pose((float3)copy.position + way + arm - math.rotate(turn, arm), math.normalize(math.mul(turn, copy.rotation)));
        }

        internal readonly quaternion Round(in FoldLine line, int number)
        {
            return quaternion.AxisAngle(line.Way, number * 2 * math.PI / Count);
        }

        // Whether the first one at this angle or a copy of it is at this step.
        internal readonly bool Has(float step, float angle)
        {
            for (var i = 0; i < Count; i++)
            {
                var copy = Count == 2 && i == 1 ? -angle : angle + i * 360f / Count;
                if (!IsGap(i) && Between(step, copy) < On)
                {
                    return true;
                }
            }
            return false;
        }

        // How far apart two angles are, in degrees.
        internal static float Between(float a, float b)
        {
            return math.abs(math.fmod(a - b + 900, 360) - 180);
        }
    }

    // Where the copies of a part in hand go, and where that itself goes because it has some.
    internal partial struct HandSeat
    {
        // One part alone is drawn to the middle from this near.
        private const float Drawn = 0.12f;
        // Copies become one from here on at least, however small they are, and come apart a little later.
        private const float Joined = 0.35f;
        private const float Apart = 1.15f;
        // A step this near to the finger catches the part, and lets go of it a little later. On the open hull nearly all are
        // nearer. Farther ones are on other clay, or up or down the fin.
        private const float Caught = 0.25f;
        private const float Kept = 0.3f;
        // By how much another part has to be nearer than the hull before the part leaves its step for that.
        private const float Over = 0.03f;
        // By how much the next step has to be nearer.
        private const float Stays = 0.06f;
        // The way out to a copy may be longer than that to the part in hand by this share and this much.
        private const float Longer = 0.5f;
        private const float Slack = 0.15f;
        // The middle of a ring is on clay that faces along the line, as at the nose and the tail.
        private const float Facing = 0.7071f;
        // So often all of them are moved back into the build area, one after the other, until none is outside.
        private const int Rounds = 16;

        internal Symmetry Symmetry;
        // Where a finger has picked it up, and its angle around the line, or none on other clay than the hull. It rests there as it
        // does on a step or in the middle.
        private bool _taken;
        private float3 _from;
        private float _angle;
        // From where a copy in a ring would go by itself to where it stood as it was picked up, seen from there. It keeps that in the
        // air, and on the clay if it was taken from there. Taken in the air it can hold the shape of the clay that it once stood on,
        // which would count twice.
        private bool _apart;
        private bool _grounded;
        private Pose _own;

        // A finger has the first of these here now, so that none moves before that does.
        internal static void TakeUp(HandSeat[] seats, in Held first)
        {
            using var hands = new NativeArray<HandSeat>(seats, Allocator.TempJob);
            var job = new TakeUpJob { Seats = hands, First = first };
            job.Run();
            hands.CopyTo(seats);
        }

        // Puts all copies where they go with the first of these, beside others of the ring that stay where they are. False if one has no room for its turn there, so none may move.
        internal static bool TryCopy(HandSeat[] seats, Held[] held, params Pose[] standing)
        {
            using var hands = new NativeArray<HandSeat>(seats, Allocator.TempJob);
            using var places = new NativeArray<Held>(held, Allocator.TempJob);
            using var kept = new NativeReference<bool>(true, Allocator.TempJob);
            using var others = new NativeArray<Pose>(standing, Allocator.TempJob);
            var job = new CopyJob { Seats = hands, Held = places, Standing = others, Kept = kept };
            job.Run();
            places.CopyTo(held);
            return kept.Value;
        }

        // Just where they were put, one after the other as they are kept, so that two copies cannot be too deep in each other.
        internal static void Stand(HandSeat[] seats, Pose[] poses, Held[] held, bool turns = false)
        {
            using var hands = new NativeArray<HandSeat>(seats, Allocator.TempJob);
            using var places = new NativeArray<Held>(poses.Length, Allocator.TempJob);
            var job = new StandAllJob { Seats = hands, Held = places, Turns = turns };
            for (var i = 0; i < poses.Length; i++)
            {
                job.Held[i] = new Held { Pose = poses[i], OnClay = true, Image = float3x3.identity };
            }
            job.Run();
            places.CopyTo(held);
        }

        // Where the copies go that are missing in the ring of a part on the ship, which comes first in it. Those that it has here stay,
        // and its others are off the ship. What hangs on it is not copied. False in the middle, where they would all be one, and where
        // a new one has no room or is too deep in other clay.
        internal static bool TryCopies(ShipBlueprint ship, int part, Pose?[] ring, out Pose[] copies)
        {
            copies = null;
            var before = ship.Copies(part);
            var carried = new CarryCheck(ship, part, before).Finish(ship, out var attached, out var loose);
            var others = new PartSet();
            foreach (var copy in before.Where(copy => copy != part))
            {
                others.Add(copy);
            }
            var load = new ShipLoad(ship, part, carried.Where(each => !before.Contains(each)));
            var seat = Of(ship, load.Parts, attached, loose, others);
            var taken = Enumerable.Range(1, ring.Length - 1).Where(number => ring[number] != null).ToArray();
            seat.Symmetry = new Symmetry { Count = ring.Length, Gaps = taken.Aggregate(0u, (gaps, number) => gaps | 1u << number), Joins = true, Core = CoreLine.Ship };
            var first = seat.Take(-math.up());
            var spot = first.Stance.Place;
            if (seat.Draw(ref first, ref spot))
            {
                return false;
            }
            var stands = seat.Stand(first.Pose);
            (first.Check, first.Burns) = (stands.Check, stands.Burns);
            var bare = seat;
            bare._load = default;
            bare._load.Pieces.Add(seat._load.Pieces[0]);
            // Only the part that is there may stay as deep as a turn has left it.
            bare._turned = default;
            var seats = Enumerable.Repeat(bare, ring.Length - taken.Length).ToArray();
            seats[0] = seat;
            var held = new Held[seats.Length];
            held[0] = first;
            // This one does not make way for them.
            if (!TryCopy(seats, held, Array.ConvertAll(taken, number => ring[number].Value)) || math.any(held[0].Over != 0) || held.Skip(1).Any(copy => copy.Blocked))
            {
                return false;
            }
            // In the air they may still be in each other.
            Stand(seats, held.Select(each => each.Pose).ToArray(), held);
            // Too deep itself, as in an old design, this one was left out above.
            var alone = bare;
            (alone._ground.Clay, alone.Cover) = (new ClayField { Blend = seat._ground.Clay.Blend }, default);
            seat.Load(ref alone._ground.Clay, first.Pose);
            if (held.Skip(1).Any(copy => !copy.Check.TooDeep.IsEmpty || !alone.Stand(copy.Pose).Check.TooDeep.IsEmpty))
            {
                return false;
            }
            copies = held.Skip(1).Select(copy => copy.Pose).ToArray();
            return true;
        }

        // Whether this part of the ship is not too deep in any other.
        internal static bool HasRoom(ShipBlueprint ship, int part)
        {
            var seat = Of(ship, new[] { part }, default, false);
            seat._turned = default;
            return seat.Stand(seat.Home()).Check.TooDeep.IsEmpty;
        }

        // A part that nothing hangs on, for a ship without it.
        internal static HandSeat Alone(in ClayField ship, in PartSet attached, in ClayPiece piece, in PartStand stand, in Symmetry symmetry)
        {
            var seat = new HandSeat { _ground = new Footing { Clay = ship }, _attached = attached, _stand = stand, Symmetry = symmetry };
            seat._load.Pieces.Add(piece);
            return seat;
        }

        // Whether all copies fit with the first one here, and where they are.
        internal readonly bool TrySpread(in Held first, ref FixedList512Bytes<Pose> copies)
        {
            copies.Clear();
            var (ship, attached) = (_ground.Clay, _attached);
            Keep(first, ref ship, ref attached);
            for (var i = 1; i < Symmetry.Count; i++)
            {
                var copy = Copy(first, i);
                if (!IsInside(ref copy))
                {
                    return false;
                }
                Fit(ref copy, ship, attached);
                if (!copy.Fits)
                {
                    return false;
                }
                Keep(copy, ref ship, ref attached);
                copies.Add(copy.Pose);
            }
            return true;
        }

        // Where on the clay each step around the line is from here, from the top on, and 1 for those with a copy or 0.
        // None where the part is on no step.
        internal readonly FixedList512Bytes<float4> Steps(in Held held)
        {
            if (!held.Stepped)
            {
                return default;
            }
            using var result = new NativeReference<FixedList512Bytes<float4>>(Allocator.TempJob);
            var job = new StepJob { Seat = this, Place = held.Stance.Place, Result = result };
            job.RunByRef();
            return result.Value;
        }

        // Moves a spot on the clay to the middle if it is near enough, and otherwise to the next step around the line.
        private readonly bool Draw(ref Held held, ref float3 spot)
        {
            if (Symmetry.Count == 0)
            {
                return false;
            }
            var last = held;
            held.Stepped = false;
            var near = held.Middle ? Apart : 1;
            if (Symmetry.Count <= 2)
            {
                var middle = Symmetry.Count == 1 ? Drawn : Symmetry.Joins ? Breadth(held) : 0;
                if (math.abs(spot.z) < near * middle && !IsHome(new float3(0, 0, spot.z - _from.z), math.abs(spot.z), last.Middle))
                {
                    spot.z = 0;
                    held.Stepped = OnHull(spot, last.Stepped);
                    return true;
                }
            }
            var line = Symmetry.Core.At(spot);
            var off = line.Off(spot);
            if (Symmetry.Count <= 2)
            {
                held.Stepped = TryStep(line, last, ref spot);
                return false;
            }
            var half = math.length(off) * math.sin(math.PI / Symmetry.Count);
            var ahead = math.dot(_ground.Facing(spot, _stand), line.Way);
            if (Symmetry.Joins && math.abs(ahead) > Facing && half < near * Breadth(held) && !IsHome(spot - _from, math.length(off), last.Middle))
            {
                var way = -math.sign(ahead) * line.Way;
                var start = spot - off;
                if (_ground.Look(start, way, 0, Far, out var at, out _))
                {
                    spot = start + at * way;
                    return true;
                }
            }
            held.Stepped = TryStep(line, last, ref spot);
            return false;
        }

        // Whether the place of the pick-up is nearer to the finger than the middle. Once in the middle it has to be clearly nearer.
        private readonly bool IsHome(float3 off, float middle, bool joined)
        {
            return _taken && math.length(off) + (joined ? Stays : 0) < middle;
        }

        private readonly bool TryStep(in FoldLine line, in Held last, ref float3 spot)
        {
            if (Symmetry.Step <= 0 || !OnHull(spot, last.Stepped))
            {
                return false;
            }
            // Of the steps on both sides the nearer one along the clay, not by its angle. It keeps the one it is on for longer. The
            // place of the pick-up is one more, but only beside others.
            var (angle, before) = (Angle(line, spot), Angle(line, last.Stance.Place));
            var (from, best) = (spot, float.MaxValue);
            var low = math.floor(angle / Symmetry.Step) * Symmetry.Step;
            var steps = new float3(low, low + Symmetry.Step, _angle);
            var home = _taken && Symmetry.Between(_angle, angle) < Symmetry.Step;
            var off = new float3(Symmetry.Between(low, before), Symmetry.Between(steps.y, before), home ? Symmetry.Between(_angle, before) : Far);
            for (var i = 0; i < 2 || i == 2 && home && best < float.MaxValue; i++)
            {
                var place = Turned(line, from, steps[i] - angle);
                // Only with clay straight in or out from there. The nearest would be some other.
                var found = TryReach(line, ref place);
                _ground.Surface(ref place, math.up(), _stand);
                var stays = last.Stepped && off[i] < Symmetry.Step / 2 && off[i] == math.cmin(off);
                var far = math.distance(from, place);
                if (found && far <= (last.Stepped ? Kept : Caught) && far - (stays ? Stays : 0) < best)
                {
                    (spot, best) = (place, far - (stays ? Stays : 0));
                }
            }
            return best < float.MaxValue;
        }

        // On the hull, the cabin or the fin. On another part the steps around them would be too far apart, and lead off it.
        private readonly bool OnHull(float3 place, bool stepped)
        {
            var hull = math.min(ShipSolid.Hull.Distance(place), math.min(ShipSolid.Deck.Distance(place), ShipSolid.Fin.Distance(place)));
            for (var i = 0; i < _ground.Clay.Pieces.Length; i++)
            {
                if (_ground.Clay.Pieces[i].Distance(place) < hull - (stepped ? Over : 0))
                {
                    return false;
                }
            }
            return true;
        }

        // In degrees from straight up.
        private static float Angle(in FoldLine line, float3 place)
        {
            var up = math.normalizesafe(math.up() - line.Way.y * line.Way, new float3(1, 0, 0));
            var off = line.Off(place);
            return math.degrees(math.atan2(math.dot(off, math.cross(line.Way, up)), math.dot(off, up)));
        }

        private static float3 Turned(in FoldLine line, float3 place, float angle)
        {
            return line.Point + math.rotate(quaternion.AxisAngle(line.Way, math.radians(angle)), place - line.Point);
        }

        // In to the line or out from it until there is clay. Where that is much farther out it runs along something else: then false,
        // and the clay nearest to the place itself counts for a copy.
        private readonly bool TryReach(in FoldLine line, ref float3 place)
        {
            var off = line.Off(place);
            var way = -math.normalizesafe(off, math.up());
            if (!_ground.Look(place, way, 0, Far, out var at, out _) || -at > Longer * math.length(off) + Slack)
            {
                return false;
            }
            place += at * way;
            return true;
        }

        // How far the part reaches from its middle to the side as it was turned by hand, whatever it stands on. By how it lies
        // there it would change with the place, and the middle would flicker.
        private readonly float Breadth(in Held held)
        {
            var side = math.rotate(math.mul(_stand.Frame, math.conjugate(held.Stance.Hand)), new float3(0, 1, 0));
            return math.max(Joined, math.dot(math.abs(side), _load.Pieces[0].Size()));
        }

        // The copy with this number, just like the first one but for what is under it.
        private readonly Held Copy(in Held first, int number)
        {
            var copy = first;
            copy.Off = copy.Over = default;
            copy.Check = default;
            copy.Burns = false;
            if (Symmetry.Count == 2)
            {
                var side = new float3(1, 1, -1);
                quaternion turn = first.Pose.rotation;
                turn.value *= new float4(-1, -1, 1, 1);
                // Folded, its panels are not alike on both sides.
                turn = _stand.Rig ? math.mul(turn, quaternion.AxisAngle(_stand.Out, math.PI)) : turn;
                copy.Pose = new Pose(side * first.Pose.position, turn);
                (copy.Stance.Place, copy.Stance.Normal) = (side * first.Stance.Place, side * first.Stance.Normal);
                copy.Image = float3x3.Scale(side);
                return copy;
            }
            var line = Symmetry.Core.At(first.Stance.Place);
            var round = Symmetry.Round(line, number);
            copy.Image = new float3x3(round);
            copy.Pose = new Pose(line.Point + math.rotate(round, (float3)first.Pose.position - line.Point), math.mul(round, first.Pose.rotation));
            copy.Stance.Place = line.Point + math.rotate(round, first.Stance.Place - line.Point);
            copy.Stance.Normal = math.rotate(round, first.Stance.Normal);
            copy.Stance.Front = math.rotate(round, first.Stance.Front);
            if (first.OnClay)
            {
                SetDown(ref copy, line);
            }
            copy.Pose = _apart && (_grounded || !first.OnClay) ? new Pose(copy.Pose.position + copy.Pose.rotation * _own.position, copy.Pose.rotation * _own.rotation) : copy.Pose;
            return copy;
        }

        // Onto its own clay, and turned as that faces. A long part only rolls, so that engines push the same way.
        private readonly void SetDown(ref Held copy, in FoldLine line)
        {
            var (place, normal) = (copy.Stance.Place, copy.Stance.Normal);
            var spot = place;
            TryReach(line, ref spot);
            var faces = _ground.Surface(ref spot, normal, _stand);
            var swing = Between(normal, faces, copy.Stance.Rolls ? copy.Stance.Front : default);
            copy.Pose = new Pose(spot + math.rotate(swing, (float3)copy.Pose.position - place), math.normalize(math.mul(swing, copy.Pose.rotation)));
            (copy.Stance.Place, copy.Stance.Normal) = (spot, faces);
        }

        // The shortest turn from one way to the other, only about an axis if there is one.
        private static quaternion Between(float3 from, float3 to, float3 axis)
        {
            from = math.normalizesafe(from - math.dot(from, axis) * axis);
            to = math.normalizesafe(to - math.dot(to, axis) * axis);
            var turn = new float4(math.cross(from, to), 1 + math.dot(from, to));
            return turn.w > 0.01f && math.any(from != 0) && math.any(to != 0) ? new quaternion(math.normalize(turn)) : quaternion.identity;
        }

        // For the copies after this one. In the air they may go through each other: lifted off the middle they are all in one place.
        private readonly void Keep(in Held held, ref ClayField ship, ref PartSet attached)
        {
            if (held.OnClay && held.Check.TooDeep.IsEmpty)
            {
                var along = Load(ref ship, held.Pose);
                attached |= held.Fits ? along : default;
            }
        }

        // A mirror image stays exact, and so does what is in the air. In a ring on the clay each one finds its own depth.
        private readonly void Fit(ref Held copy, in ClayField ship, in PartSet attached)
        {
            if (Symmetry.Count == 2 || !copy.OnClay)
            {
                Judge(ref copy, ship, attached);
                if (copy.OnClay)
                {
                    // As for the first one, the clay that it was set on counts.
                    var spot = copy.Stance.Place;
                    copy.Burns = _stand.Burns(copy.Pose.rotation, _ground.Surface(ref spot, copy.Stance.Normal, _stand));
                }
            }
            else
            {
                Settle(ref copy, ship, attached);
            }
        }

        [BurstCompile]
        private struct TakeUpJob : IJob
        {
            internal NativeArray<HandSeat> Seats;
            internal Held First;

            public void Execute()
            {
                var first = Seats[0];
                (first._taken, first._from) = (First.OnClay, First.Stance.Place);
                first._angle = first.OnHull(first._from, false) ? Angle(first.Symmetry.Core.At(first._from), first._from) : float.NaN;
                Seats[0] = first;
                // A mirror image is always exact.
                for (var i = 1; i < Seats.Length && first.Symmetry.Count > 2; i++)
                {
                    var seat = Seats[i];
                    seat._apart = false;
                    var (alone, home) = (seat.Copy(First, seat.Symmetry.Number(i)).Pose, seat.Home());
                    var back = math.conjugate(alone.rotation);
                    (seat._apart, seat._grounded) = (true, First.OnClay);
                    seat._own = new Pose(math.rotate(back, home.position - alone.position), math.mul(back, home.rotation));
                    Seats[i] = seat;
                }
            }
        }

        [BurstCompile]
        private struct StepJob : IJob
        {
            internal HandSeat Seat;
            internal float3 Place;
            internal NativeReference<FixedList512Bytes<float4>> Result;

            public void Execute()
            {
                var steps = new FixedList512Bytes<float4>();
                var line = Seat.Symmetry.Core.At(Place);
                var angle = Angle(line, Place);
                for (var step = 0f; step < 360; step += Symmetry.Step)
                {
                    var place = Turned(line, Place, step - angle);
                    Seat.TryReach(line, ref place);
                    Seat._ground.Surface(ref place, math.up(), Seat._stand);
                    steps.Add(new float4(place, Seat.Symmetry.Has(step, angle) ? 1 : 0));
                }
                Result.Value = steps;
            }
        }

        [BurstCompile]
        private struct StandAllJob : IJob
        {
            [ReadOnly] internal NativeArray<HandSeat> Seats;
            internal NativeArray<Held> Held;
            internal bool Turns;

            public void Execute()
            {
                var (ship, attached) = (Seats[0]._ground.Clay, Seats[0]._attached);
                var before = ship;
                for (var i = 0; i < Seats.Length; i++)
                {
                    var (seat, held) = (Seats[i].For(Turns), Held[i]);
                    seat.Judge(ref held, ship, attached);
                    held.Deeper = seat.IsDeeper(held, before, ship, attached, Turns);
                    var count = ship.Pieces.Length;
                    seat.Keep(held, ref ship, ref attached);
                    if (ship.Pieces.Length > count)
                    {
                        seat.Load(ref before, seat.Home());
                    }
                    Held[i] = held;
                }
            }
        }

        [BurstCompile]
        private struct CopyJob : IJob
        {
            [ReadOnly] internal NativeArray<HandSeat> Seats;
            internal NativeArray<Held> Held;
            [ReadOnly] internal NativeArray<Pose> Standing;
            internal NativeReference<bool> Kept;

            // One after the other: of two copies that are too deep in each other only the later one does not fit.
            public void Execute()
            {
                var first = Held[0];
                if (!first.OnClay && !TryStop(ref first))
                {
                    Kept.Value = false;
                    return;
                }
                Held[0] = first;
                var (ship, attached) = (Seats[0]._ground.Clay, Seats[0]._attached);
                Seats[0].Keep(first, ref ship, ref attached);
                foreach (var pose in Standing)
                {
                    var other = new Held { Pose = pose, OnClay = true, Image = float3x3.identity };
                    Seats[^1].Judge(ref other, ship, attached);
                    Seats[^1].Keep(other, ref ship, ref attached);
                }
                for (var i = 1; i < Seats.Length; i++)
                {
                    var seat = Seats[i];
                    var copy = first.Middle ? first : seat.Copy(first, seat.Symmetry.Number(i));
                    if (!first.Middle && !seat.IsInside(ref copy))
                    {
                        Kept.Value = false;
                        return;
                    }
                    if (!first.Middle)
                    {
                        seat.Fit(ref copy, ship, attached);
                        seat.Keep(copy, ref ship, ref attached);
                    }
                    Held[i] = copy;
                }
            }

            // In the air all of them stop where the first one meets the edge of the build area, and go on along it, so that they
            // keep their places around the ship. On the clay they stay where they were instead.
            private readonly bool TryStop(ref Held first)
            {
                var (inside, over) = (false, first.Over);
                for (var round = 0; round < Rounds && !inside; round++)
                {
                    inside = true;
                    for (var i = 0; i < Seats.Length; i++)
                    {
                        var seat = Seats[i];
                        var copy = i == 0 ? first : seat.Copy(first, seat.Symmetry.Number(i));
                        if (seat.IsInside(ref copy))
                        {
                            continue;
                        }
                        inside = false;
                        var back = math.mul(math.transpose(copy.Image), copy.Over);
                        (first.Pose.position, first.Over) = (first.Pose.position - (Vector3)back, first.Over + back);
                    }
                }
                if (inside && math.any(first.Over != over))
                {
                    Seats[0].Judge(ref first, Seats[0]._ground.Clay, Seats[0]._attached);
                }
                return inside;
            }
        }
    }
}