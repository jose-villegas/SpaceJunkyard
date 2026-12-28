using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Why a part in hand may not stay where it is.
    internal enum PlaceFault
    {
        None,
        // Out of the build area.
        Outside,
        // Too deep in other clay, or an engine that would burn it.
        Overlap,
        // Over empty space, or holding on to nothing.
        Apart
    }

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
        internal SeatCheck Check;

        internal readonly bool Corrected => math.any(Off != 0);
        internal readonly bool Fits => OnClay && !Burns && Check.Valid;

        internal readonly PlaceFault Fault
        {
            get
            {
                if (Fits)
                {
                    return PlaceFault.None;
                }
                if (!Check.Outside.IsEmpty || math.any(math.abs(Pose.position) > ShipBlueprint.Reach))
                {
                    return PlaceFault.Outside;
                }
                return Burns || !Check.TooDeep.IsEmpty ? PlaceFault.Overlap : PlaceFault.Apart;
            }
        }
    }

    // Seats a part in hand and all that hangs on it on the rest of the ship, wherever the finger points. The same finger on
    // the same way always leads to the same place, so nothing flickers.
    internal struct HandSeat
    {
        // From here on everything on the ship is in front of the eye.
        private const float Far = 60;
        // Clay this far in front of the place hides it.
        private const float Room = 0.02f;

        private Footing _ground;
        // The pieces of the ground that reach the hull.
        private PartSet _attached;
        // As they were picked up, the part in hand first.
        private ClayField _load;
        private PartStand _stand;

        // Attached are the pieces of the whole ship that reach the hull without the load.
        internal static HandSeat Of(ShipBlueprint ship, IReadOnlyList<int> load, in PartSet attached)
        {
            var field = ShipClay.Build(ship);
            var hand = new HandSeat { _ground = new Footing { Clay = new ClayField { Blend = field.Blend } } };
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
            if (IsLoose())
            {
                (held.Stance, held.OnClay) = (Footing.Free(part, _stand), false);
            }
            var way = held.Behind ? -sight : sight;
            held.Covered = _ground.Look(held.Stance.Place - Far * way, way, 0, Far - Room, out _, out _);
            return held;
        }

        private readonly bool IsLoose()
        {
            var ship = _ground.Clay;
            var bodies = new FixedList512Bytes<PartSet>();
            var body = new PartSet();
            foreach (var piece in _load.Pieces)
            {
                body.Add(ship.Pieces.Length);
                ship.Pieces.Add(piece);
            }
            bodies.Add(body);
            return !Seat.Check(ship, _attached, bodies).Apart.IsEmpty;
        }

        // A part from the list, which has stood nowhere yet.
        internal readonly Held New(float3 place)
        {
            var stance = Stance.New(_stand);
            stance.Place = place;
            return new Held { Pose = new Pose(place, Quaternion.identity), Stance = stance };
        }

        // Under a finger that looks this way from here. Beside the clay it is pulled to it from this near.
        internal readonly Held Follow(in Held held, float3 from, float3 sight, float near)
        {
            using var result = new NativeReference<Held>(Allocator.TempJob);
            new FollowJob { Seat = this, From = from, Sight = sight, Near = near, Held = held, Result = result }.Run();
            return result.Value;
        }

        private readonly Held Moved(Held held, float3 from, float3 sight, float near)
        {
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
                held.Covered = held.Burns = false;
                held.Off = default;
                held.Check = default;
                return held;
            }
            held.Pose = _ground.At(from + at * sight, ref held.Stance, _stand);
            held.Burns = _stand.Burns(held.Pose.rotation, held.Stance.Normal);
            Settle(ref held);
            return held;
        }

        private readonly void Settle(ref Held held)
        {
            var ship = _ground.Clay;
            var along = new PartSet();
            var home = _load.Pieces[0];
            var swing = math.normalize(math.mul(held.Pose.rotation, math.conjugate(home.Rotation)));
            for (var i = 0; i < _load.Pieces.Length; i++)
            {
                var piece = _load.Pieces[i];
                piece.Center = (float3)held.Pose.position + math.rotate(swing, piece.Center - home.Center);
                piece.Rotation = math.normalize(math.mul(swing, piece.Rotation));
                along.Add(ship.Pieces.Length);
                ship.Pieces.Add(piece);
            }
            var place = new SeatSearch(ship, _attached).Settle(along, _ground.Clay.Pieces.Length, held.Stance.Normal, held.Off);
            held.Off = place.Center - (float3)held.Pose.position;
            held.Pose.position = place.Center;
            held.Check = place.Check;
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
