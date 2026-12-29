using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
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
    internal struct HandSeat
    {
        // From here on everything on the ship is in front of the eye.
        private const float Far = 60;
        // Short of the very edge of the build area, so that no rounding leads past it.
        private const float Rim = 1e-4f;
        // In the air a place this near is the same one, and needs no other look.
        private const float Same = 1e-4f;
        // Clay this far in front of the place hides it.
        private const float Room = 0.02f;
        // How often the way to where a part is blocked is halved, and what is too short to go on for.
        private const int Halves = 6;
        private const float Short = 0.002f;

        private Footing _ground;
        // The pieces of the ground that reach the hull.
        private PartSet _attached;
        // As they were picked up, the part in hand first.
        private ClayField _load;
        private PartStand _stand;
        private bool _loose;

        // Attached are the pieces of the whole ship that reach the hull without the load. Loose is a load that did not.
        internal static HandSeat Of(ShipBlueprint ship, IReadOnlyList<int> load, in PartSet attached, bool loose)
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
            return hand;
        }

        // A part on the ship, just as it stands there, seen this way. One that holds on to nothing is not on the clay, however
        // near that is.
        internal readonly Held Take(float3 sight)
        {
            var part = new Pose(_load.Pieces[0].Center, _load.Pieces[0].Rotation);
            var held = new Held { Pose = part, Stance = _ground.Hold(part, _stand), OnClay = true };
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
            var held = new Held { Pose = new Pose(place, Quaternion.identity), Stance = stance };
            held.Check.Apart.Add(_ground.Clay.Pieces.Length);
            return held;
        }

        // Under a finger that looks this way from here. Beside the clay it is pulled to it from this near.
        internal readonly Held Follow(in Held held, float3 from, float3 sight, float near)
        {
            using var result = new NativeReference<Held>(Allocator.TempJob);
            new FollowJob { Seat = this, From = from, Sight = sight, Near = near, Held = held, Result = result }.Run();
            return result.Value;
        }

        // Just where it was put, by an arrow, a ring or the wheel.
        internal readonly Held Stand(Pose pose)
        {
            using var result = new NativeReference<Held>(Allocator.TempJob);
            new StandJob { Seat = this, Pose = pose, Result = result }.Run();
            return result.Value;
        }

        // As far as a part that may be here can be pushed towards where it has to stop.
        internal readonly Held Push(in Held free, Pose blocked)
        {
            var (best, end) = (free, blocked.position);
            for (var i = 0; i < Halves; i++)
            {
                var next = Stand(new Pose((best.Pose.position + end) / 2, blocked.rotation));
                (best, end) = next.Stops(best) ? (best, next.Pose.position) : (next, end);
            }
            return Vector3.Distance(best.Pose.position, free.Pose.position) > Short ? best : free;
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
                held.Covered = false;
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
                Judge(ref held);
                held.Judged = true;
                return held;
            }
            held.Pose = _ground.At(from + at * sight, ref held.Stance, _stand);
            if (!TryKeep(ref held))
            {
                return last;
            }
            Settle(ref held);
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

        private readonly void Settle(ref Held held)
        {
            var ship = Loaded(held.Pose, out var along);
            var place = new SeatSearch(ship, _attached).Settle(along, _ground.Clay.Pieces.Length, held.Stance.Normal, held.Off);
            held.Off = place.Center - (float3)held.Pose.position;
            held.Pose.position = place.Center;
            held.Check = place.Check;
            // The clay that the finger set it on, however it had to make way there.
            held.Burns = _stand.Burns(held.Pose.rotation, held.Stance.Normal);
            Bridge(ref held);
        }

        // Just where it is.
        private readonly void Judge(ref Held held)
        {
            var ship = Loaded(held.Pose, out var along);
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(along);
            held.Check = new SeatSearch(ship, _attached).Check(bodies);
            held.Burns = _ground.Burns(held.Pose, _stand);
            Bridge(ref held);
        }

        // Compared with each piece of the ship on its own, so that the way out of one never leads into another.
        private readonly bool IsDeeper(in Held held)
        {
            if (held.Check.TooDeep.IsEmpty)
            {
                return false;
            }
            var before = Loaded(new Pose(_load.Pieces[0].Center, _load.Pieces[0].Rotation), out _);
            var ship = Loaded(held.Pose, out var along);
            return new SeatSearch(ship, _attached).IsDeeper(before, along, held.Check.TooDeep);
        }

        // Soft clay also holds across a small gap. What launch lets fly may not look loose in the hand.
        private readonly void Bridge(ref Held held)
        {
            if (held.Check.Apart.IsEmpty)
            {
                return;
            }
            var ship = Loaded(held.Pose, out var along);
            if ((along & ~new ShipAttachment(ship).Attach(known: _attached)).IsEmpty)
            {
                held.Check.Apart = default;
            }
        }

        // The clay of the ship with the load on it, the part in hand here.
        private readonly ClayField Loaded(Pose pose, out PartSet along)
        {
            var ship = _ground.Clay;
            along = new PartSet();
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
            return ship;
        }

        [BurstCompile]
        private struct StandJob : IJob
        {
            internal HandSeat Seat;
            internal Pose Pose;
            internal NativeReference<Held> Result;

            public void Execute()
            {
                var held = new Held { Pose = Pose, OnClay = true };
                Seat.Judge(ref held);
                held.Deeper = Seat.IsDeeper(held);
                Result.Value = held;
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
