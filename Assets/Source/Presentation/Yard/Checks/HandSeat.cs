using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard.Checks
{
    // Where a part in hand is, and how it is held.
    internal struct Held
    {
        internal Pose Pose;
        internal Stance Stance;
        // Clay is under the finger, or close beside it.
        internal bool OnClay;
        // It stands on the side of the ship that faces away, and stays there.
        internal bool Behind;
        // Other clay hid the place where it was picked up. The part stays behind that until the finger has left it.
        internal bool Covered;
        // An engine whose flame would go into the clay.
        internal bool Burns;
        // From where it was held to where it could stay, or zero.
        internal float3 Off;
        // From where it stopped at the edge of the build area to where the finger would have it, or zero.
        internal float3 Over;
        // In the middle of the ship. Copies are all one there.
        internal bool Middle;
        // On one of the even steps around the ship.
        internal bool Stepped;
        // Turns what the finger does into what this one does, for copies.
        internal float3x3 Image;
        internal SeatCheck Check;
        // The check is about just this place, beside the clay.
        internal bool Judged;
        // By a handle, deeper in other clay than when it was taken, and too deep.
        internal bool Deeper;

        // On to the ship. Only what does not is see-through, as launch asks for no more.
        internal readonly bool Holds => Check.Apart.IsEmpty;
        internal readonly bool Fits => !Burns && Check.Valid;
        // Too deep in other clay, or an engine that stands on it and would burn it.
        internal readonly bool Blocked => !Check.TooDeep.IsEmpty || Burns && Holds;

        // Whether a handle has to stop short of here. One that was blocked already may stay so, but not get worse.
        internal readonly bool Stops(in Held before)
        {
            return Deeper || Blocked && !before.Blocked || !Check.TooDeep.IsEmpty && before.Check.TooDeep.IsEmpty;
        }
    }

    // Seats a part in hand and all that hangs on it on the rest of the ship, wherever the finger points. The same finger on
    // the same way always leads to the same place, so nothing flickers.
    internal partial struct HandSeat
    {
        // From here on everything on the ship is in front of the eye.
        private const float Far = 60;
        // Short of the very edge of the build area, so that no rounding leads past it.
        private const float Rim = 1e-4f;
        // The edge may press a copy this much deeper into its clay. A booster on top of the cabin needs most of it.
        private const float Pressed = 0.3f;
        // In the air a place this near is the same one, and needs no other look.
        private const float Same = 1e-4f;
        // Clay this far in front of the place hides it.
        private const float Room = 0.02f;
        // How often the way to where a part is blocked is halved, and what is too short to go on for.
        private const int Halves = 6;
        private const float Short = 0.002f;
        // By how much more of it may be hidden before a part that is too deep already counts as deeper: on a straight way, and
        // turned, which the points of a part count less evenly.
        private const float MoveSlack = 0.001f;
        private const float TurnSlack = 0.02f;

        // How much of each piece of the ground is hidden without the load. It stands still for as long as that is in hand.
        internal FixedList512Bytes<float> Cover;
        private Footing _ground;
        // The pieces of the ground that reach the hull.
        private PartSet _attached;
        // As they were picked up, the part in hand first.
        private ClayField _load;
        private PartStand _stand;
        private bool _loose;
        // How much is hidden where it was picked up, if a turn has left that more than a move may hide. It is not pulled out of the
        // clay then, and no move hides more. The load comes first, then the ground, then the copies before this one. Zero for a
        // piece like any other.
        private FixedList512Bytes<float> _turned;
        // What a turn may hide more.
        private float _room;

        // Attached are the pieces of the whole ship that reach the hull without the load. Loose is a load that did not. The others
        // are in hand too, and not on the ship. The rest of it is the same for each of them, so it is counted only for the first.
        internal static HandSeat Of(ShipBlueprint ship, IReadOnlyList<int> load, in PartSet attached, bool loose, in PartSet others = default,
            in FixedList512Bytes<float> cover = default)
        {
            var field = ShipClay.Build(ship);
            var hand = new HandSeat { _ground = new Footing { Clay = new ClayField { Blend = field.Blend } }, _loose = loose };
            PartLibrary.TryFindStand(ship.Parts[load[0]].Id, out hand._stand);
            var pieces = new int[ship.Parts.Count];
            for (int i = 0, piece = 0; i < pieces.Length; i++)
            {
                pieces[i] = ShipClay.IsPiece(ship.Parts[i]) ? piece++ : -1;
            }
            var held = new PartSet();
            foreach (var part in load)
            {
                held.Add(pieces[part]);
                hand._load.Pieces.Add(field.Pieces[pieces[part]]);
            }
            for (var i = others.Next(-1); i < pieces.Length; i = others.Next(i))
            {
                held.Add(pieces[i]);
            }
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                if (held.Contains(i))
                {
                    continue;
                }
                if (attached.Contains(i))
                {
                    hand._attached.Add(hand._ground.Clay.Pieces.Length);
                }
                hand._ground.Clay.Pieces.Add(field.Pieces[i]);
            }
            hand.Cover = cover.Length > 0 ? cover : Count(hand._ground.Clay);
            hand.Rest(hand.Home());
            return hand;
        }

        private static FixedList512Bytes<float> Count(in ClayField ground)
        {
            using var result = new NativeReference<FixedList512Bytes<float>>(Allocator.TempJob);
            new CoverJob { Search = new SeatSearch(ground, default), Result = result }.Run();
            return result.Value;
        }

        // A part on the ship, just as it stands there, seen this way. One that holds on to nothing is not on the clay, however
        // near that is.
        internal readonly Held Take(float3 sight)
        {
            var part = new Pose(_load.Pieces[0].Center, _load.Pieces[0].Rotation);
            var held = new Held { Pose = part, Stance = _ground.Hold(part, _stand), OnClay = true, Image = float3x3.identity };
            held.Behind = math.dot(held.Stance.Normal, sight) > 0;
            if (_loose)
            {
                (held.Stance, held.OnClay) = (Footing.Free(part, _stand), false);
            }
            var way = held.Behind ? -sight : sight;
            held.Covered = _ground.Look(held.Stance.Place - Far * way, way, 0, Far - Room, out _, out _);
            return held;
        }

        // A part from the list, which has stood nowhere yet.
        internal readonly Held New(float3 place)
        {
            var stance = Stance.New(_stand);
            stance.Place = place;
            var held = new Held { Pose = new Pose(place, Quaternion.identity), Stance = stance, Image = float3x3.identity };
            held.Check.Apart.Add(_ground.Clay.Pieces.Length);
            return held;
        }

        // Under a finger that looks this way from here. Beside the clay it is pulled to it from this near.
        internal readonly Held Follow(in Held held, float3 from, float3 sight, float near)
        {
            using var result = new NativeReference<Held>(Allocator.TempJob);
            var job = new FollowJob { Seat = this, From = from, Sight = sight, Near = near, Held = held, Result = result };
            // Too large to be passed on as a copy.
            job.RunByRef();
            return result.Value;
        }

        // Just where it was put, by an arrow, a ring or the wheel.
        internal readonly Held Stand(Pose pose, bool turns = false)
        {
            using var result = new NativeReference<Held>(Allocator.TempJob);
            new StandJob { Seat = this, Pose = pose, Turns = turns, Result = result }.Run();
            return result.Value;
        }

        // From now on it counts as picked up here.
        internal void Rest(Pose pose)
        {
            var seats = new[] { this };
            Rest(seats, new[] { pose });
            this = seats[0];
        }

        // The same for a part and its copies. They can hide each other, so each is looked at with those before it.
        internal static void Rest(HandSeat[] seats, Pose[] poses)
        {
            for (var i = 0; i < seats.Length; i++)
            {
                var clay = new ClayField();
                seats[i].Load(ref clay, poses[i]);
                seats[i]._load.Pieces = clay.Pieces;
            }
            using var hands = new NativeArray<HandSeat>(seats, Allocator.TempJob);
            var job = new RestJob { Seats = hands };
            job.Run();
            hands.CopyTo(seats);
        }

        // As far as a part that may be here can be pushed towards where it has to stop.
        internal readonly Held Push(in Held free, Pose blocked)
        {
            var seat = this;
            var (from, best) = (new[] { free }, new Held[1]);
            return TryPush(from, best, new Held[1], blocked, (pose, held) =>
            {
                held[0] = seat.Stand(pose);
                return true;
            }) ? best[0] : free;
        }

        // The same with all its copies, which this puts where they go with it, if it can. Best is where they get to, and next has
        // room to try places in. False if that is not worth a move.
        internal static bool TryPush(Held[] free, Held[] best, Held[] next, Pose blocked, Func<Pose, Held[], bool> stand)
        {
            var end = blocked.position;
            Array.Copy(free, best, free.Length);
            for (var i = 0; i < Halves; i++)
            {
                var half = (best[0].Pose.position + end) / 2;
                if (stand(new Pose(half, blocked.rotation), next) && !HandStay.Stops(next, best))
                {
                    Array.Copy(next, best, next.Length);
                }
                else
                {
                    end = half;
                }
            }
            return Vector3.Distance(best[0].Pose.position, free[0].Pose.position) > Short;
        }

        private readonly Held Moved(Held held, float3 from, float3 sight, float near)
        {
            var last = held;
            (held.Pose.position, held.Over) = (held.Pose.position + (Vector3)held.Over, default);
            (from, sight) = held.Behind ? (from + Far * sight, -sight) : (from, sight);
            var found = _ground.Look(from, sight, 0, Far, out var at, out var gap);
            var before = math.dot(held.Stance.Place - from, sight);
            held.Covered &= found && at < before - Room;
            if (held.Covered)
            {
                found = _ground.Look(from, sight, before - Room, Far, out at, out gap);
            }
            held.OnClay = found || gap <= near;
            if (!held.OnClay)
            {
                // It stays as it was turned, and as far away.
                var place = from + before * sight;
                held.Pose.position += (Vector3)(place - held.Stance.Place);
                held.Stance.Place = place;
                held.Covered = held.Middle = held.Stepped = false;
                held.Off = default;
                if (!TryKeep(ref held))
                {
                    return last;
                }
                if (last.Judged && Vector3.Distance(held.Pose.position, last.Pose.position) < Same)
                {
                    return last;
                }
                // Clay beside the finger can still be in the way of the part.
                Judge(ref held, _ground.Clay, _attached);
                held.Judged = true;
                return held;
            }
            var spot = from + at * sight;
            held.Middle = Draw(ref held, ref spot);
            held.Pose = _ground.At(spot, ref held.Stance, _stand);
            if (!TryKeep(ref held))
            {
                return last;
            }
            Settle(ref held, _ground.Clay, _attached);
            held.Judged = false;
            return held;
        }

        // At the edge of the build area the part stands still, and is under the finger again once that is back. False for a
        // turn that has no room there for all that hangs on it.
        private readonly bool TryKeep(ref Held held)
        {
            var (low, high) = (float3.zero, float3.zero);
            var ship = Loaded(held.Pose, out var along);
            for (var i = along.Next(-1); i < ship.Pieces.Length; i = along.Next(i))
            {
                var arm = ship.Pieces[i].Center - (float3)held.Pose.position;
                (low, high) = (math.min(low, arm), math.max(high, arm));
            }
            (low, high) = (Rim - ShipBlueprint.Reach - low, ShipBlueprint.Reach - Rim - high);
            var place = math.clamp(held.Pose.position, low, high);
            (held.Over, held.Pose.position) = ((float3)held.Pose.position - place, place);
            return math.all(low <= high);
        }

        // For a copy, which may not stand still at the edge alone. On top of the cabin one of a ring may be pressed straight into
        // its clay, as each has a depth of its own, but never aside. A pair stays an exact mirror image.
        private readonly bool IsInside(ref Held held)
        {
            var (place, normal) = ((float3)held.Pose.position, held.Stance.Normal);
            if (!TryKeep(ref held))
            {
                return false;
            }
            var over = held.Over;
            if (math.cmax(math.abs(over)) < 2 * Rim)
            {
                return true;
            }
            var deeper = math.cmax(math.select(0, over / normal, math.abs(over) > Rim));
            if (!held.OnClay || Symmetry.Count == 2 || math.any(math.abs(over) > Rim & over * normal <= 0) || deeper > Pressed)
            {
                return false;
            }
            held.Pose.position = place - deeper * normal;
            return TryKeep(ref held) && math.cmax(math.abs(held.Over)) < 2 * Rim;
        }

        // On this ship, which may have copies of it already, with the pieces of it that reach the hull.
        private readonly void Settle(ref Held held, in ClayField ship, in PartSet attached)
        {
            var loaded = ship;
            var along = Load(ref loaded, held.Pose);
            var place = Search(loaded, attached, ship.Pieces.Length).Settle(along, ship.Pieces.Length, held.Stance.Normal, held.Off);
            held.Off = place.Center - (float3)held.Pose.position;
            held.Pose.position = place.Center;
            held.Check = place.Check;
            // The clay that the finger set it on, however it had to make way there.
            held.Burns = _stand.Burns(held.Pose.rotation, held.Stance.Normal);
            Bridge(ref held, ship, attached);
        }

        // Just where it is.
        private readonly void Judge(ref Held held, in ClayField ship, in PartSet attached)
        {
            var loaded = ship;
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(Load(ref loaded, held.Pose));
            held.Check = Search(loaded, attached, ship.Pieces.Length).Check(bodies);
            held.Burns = _ground.Burns(held.Pose, _stand);
            Bridge(ref held, ship, attached);
        }

        // Before is the ship as it was when this was taken, with the copies that are on it now where they were then.
        private readonly bool IsDeeper(in Held held, ClayField before, ClayField ship, in PartSet attached, bool turns)
        {
            if (held.Check.TooDeep.IsEmpty)
            {
                return false;
            }
            Load(ref before, Home());
            var first = ship.Pieces.Length;
            var along = Load(ref ship, held.Pose);
            return Search(ship, attached, first).IsDeeper(new SeatSearch(before, attached), along, held.Check.TooDeep,
                turns ? TurnSlack : MoveSlack);
        }

        // On a ship that has the load from this piece on, and copies between that and the ground.
        private readonly SeatSearch Search(in ClayField ship, in PartSet attached, int first)
        {
            var turned = new FixedList512Bytes<float>();
            var load = _load.Pieces.Length;
            // With other copies than at first nobody knows which is which.
            var known = _turned.Length - load == first ? first : math.min(_ground.Clay.Pieces.Length, _turned.Length - load);
            for (var i = 0; i < ship.Pieces.Length && _turned.Length > 0; i++)
            {
                turned.Add(i >= first ? _turned[i - first] : i < known ? _turned[load + i] : 0);
            }
            return new SeatSearch(ship, attached, _room, Cover, turned);
        }

        // Empty if no piece is hidden more than a move may hide, with these copies on the ship. One that is deeper than any turn
        // leads, as in an old design, gets no such leave.
        private readonly FixedList512Bytes<float> Turned(ClayField ship)
        {
            var turned = new FixedList512Bytes<float>();
            var first = ship.Pieces.Length;
            var along = Load(ref ship, Home());
            var search = new SeatSearch(ship, _attached, 0, Cover);
            var deep = search.TooDeep(along);
            var most = Seat.Most + Seat.Tolerance + Seat.Room + SeatSearch.Hair;
            for (var i = 0; i < ship.Pieces.Length && !deep.IsEmpty; i++)
            {
                var piece = i < _load.Pieces.Length ? first + i : i - _load.Pieces.Length;
                var hidden = deep.Contains(piece) ? search.Hidden(piece, along, default).x : 0;
                // A hair more each time, so there has to be an end to it.
                turned.Add(hidden > 0 && hidden <= Seat.Deepest ? math.min(hidden + SeatSearch.Hair, most) : 0);
            }
            return turned;
        }

        private readonly HandSeat For(bool turns)
        {
            var seat = this;
            seat._room = turns ? Seat.Room : 0;
            return seat;
        }

        // Soft clay also holds across a small gap. What launch lets fly may not look loose in the hand.
        private readonly void Bridge(ref Held held, in ClayField ship, in PartSet attached)
        {
            if (held.Check.Apart.IsEmpty)
            {
                return;
            }
            var loaded = ship;
            var along = Load(ref loaded, held.Pose);
            if ((along & ~new ShipAttachment(loaded).Attach(known: attached)).IsEmpty)
            {
                held.Check.Apart = default;
            }
        }

        // Where the part was picked up.
        private readonly Pose Home()
        {
            return new Pose(_load.Pieces[0].Center, _load.Pieces[0].Rotation);
        }

        // The clay of the ship with the load on it, the part in hand here.
        private readonly ClayField Loaded(Pose pose, out PartSet along)
        {
            var ship = _ground.Clay;
            along = Load(ref ship, pose);
            return ship;
        }

        private readonly PartSet Load(ref ClayField ship, Pose pose)
        {
            var along = new PartSet();
            var home = _load.Pieces[0];
            var swing = math.normalize(math.mul(pose.rotation, math.conjugate(home.Rotation)));
            for (var i = 0; i < _load.Pieces.Length; i++)
            {
                var piece = _load.Pieces[i];
                piece.Center = (float3)pose.position + math.rotate(swing, piece.Center - home.Center);
                piece.Rotation = math.normalize(math.mul(swing, piece.Rotation));
                along.Add(ship.Pieces.Length);
                ship.Pieces.Add(piece);
            }
            return along;
        }

        [BurstCompile]
        private struct StandJob : IJob
        {
            internal HandSeat Seat;
            internal Pose Pose;
            internal bool Turns;
            internal NativeReference<Held> Result;

            public void Execute()
            {
                var held = new Held { Pose = Pose, OnClay = true, Image = float3x3.identity };
                var seat = Seat.For(Turns);
                seat.Judge(ref held, seat._ground.Clay, seat._attached);
                held.Deeper = seat.IsDeeper(held, seat._ground.Clay, seat._ground.Clay, seat._attached, Turns);
                Result.Value = held;
            }
        }

        [BurstCompile]
        private struct CoverJob : IJob
        {
            internal SeatSearch Search;
            internal NativeReference<FixedList512Bytes<float>> Result;

            public void Execute()
            {
                Result.Value = Search.Cover();
            }
        }

        [BurstCompile]
        private struct RestJob : IJob
        {
            internal NativeArray<HandSeat> Seats;

            // In the order of StandAllJob, which also leaves out a copy that is too deep.
            public void Execute()
            {
                var ship = Seats[0]._ground.Clay;
                for (var i = 0; i < Seats.Length; i++)
                {
                    var seat = Seats[i];
                    seat._turned = seat.Turned(ship);
                    var (with, first) = (ship, ship.Pieces.Length);
                    var along = seat.Load(ref with, seat.Home());
                    ship = seat.Search(with, seat._attached, first).TooDeep(along).IsEmpty ? with : ship;
                    Seats[i] = seat;
                }
            }
        }

        [BurstCompile]
        private struct FollowJob : IJob
        {
            internal HandSeat Seat;
            internal float3 From;
            internal float3 Sight;
            internal float Near;
            internal Held Held;
            internal NativeReference<Held> Result;

            public void Execute()
            {
                Result.Value = Seat.Moved(Held, From, Sight, Near);
            }
        }
    }
}
