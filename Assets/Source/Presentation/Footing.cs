using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // How a part is held against the clay while it moves: what the player turned it by, and where it looked last.
    internal struct Stance
    {
        // From how the part would stand by itself.
        internal quaternion Hand;
        // Away from the clay and to its front, along the ship's axes. They last where the clay does not tell.
        internal float3 Out;
        internal float3 Front;
        // Where on the clay it stands, and the way that faces.
        internal float3 Place;
        internal float3 Normal;
        // How far the foot that touches is from the surface. Below zero it is in the clay.
        internal float Depth;
        // From that foot to the middle of the part along the surface, seen from its frame.
        internal float3 Beside;
        // Keeps its length where it is and only rolls about it.
        internal bool Rolls;

        internal static Stance New(in PartStand stand)
        {
            return new Stance
            {
                Hand = quaternion.identity, Out = math.up(), Front = new float3(-1, 0, 0), Normal = math.up(), Rolls = stand.Long
            };
        }
    }

    // Stands parts on the clay, by the pivot and the ends that they were made with.
    internal struct Footing
    {
        // The clay faces the way it does over about the width of a foot, so a crease turns nothing over at once.
        private const float Step = 0.16f;
        // On a floor or below a ceiling neither way round has the folded pleats on top. Then the wing stays as it was.
        private const float Level = 0.1f;
        // Less than this across its length, and the clay does not tell how a part should roll.
        private const float Flat = 0.3f;
        // Past this the clay looks to the nose or the tail, and no front can.
        private const float Steep = 0.9f;
        // Half a right angle.
        private const float Half = 0.7071f;
        // A foot this close to the surface touches it.
        private const float Touching = 0.01f;
        private const float Close = 0.0005f;
        // The same for a finger that points at it, and its least step along the clay.
        private const float Seen = 0.003f;
        private const float Slow = 0.01f;

        // Without the part itself and whatever hangs on it.
        internal ClayField Clay;

        // How far on this way the clay, the deck or the fin is. If there is none, false, with the nearest point to any of them
        // and how close that comes.
        internal readonly bool Look(float3 from, float3 way, float start, float limit, out float at, out float gap)
        {
            (at, gap) = (start, float.MaxValue);
            var next = start;
            for (var i = 0; i < 128 && next < limit; i++)
            {
                var distance = Distance(from + next * way);
                (at, gap) = distance < gap ? (next, distance) : (at, gap);
                if (math.abs(distance) < Seen)
                {
                    return true;
                }
                // A start in the clay goes back out of it.
                next += distance < 0 ? distance : math.max(distance, Slow);
            }
            return false;
        }

        // A part with this turn on the surface nearest to this place, standing as it does by itself.
        internal readonly Pose At(float3 place, Quaternion turn, in PartStand stand)
        {
            var stance = Stance.New(stand);
            stance.Front = math.rotate(turn, stand.Front);
            return At(place, ref stance, stand);
        }

        // The same for a part that is held. It comes in along the way the surface faces, until the first of its feet is as
        // deep as it was. So it changes from its pivot to an end without a jump.
        internal readonly Pose At(float3 place, ref Stance stance, in PartStand stand)
        {
            stance.Normal = Surface(ref place, stance.Normal);
            stance.Place = place;
            var frame = Frame(ref stance, stand);
            var turn = math.normalize(math.mul(math.mul(frame, stance.Hand), math.conjugate(stand.Frame)));
            if (!stand.Long)
            {
                return new Pose(place + stance.Depth * stance.Normal - math.rotate(turn, stand.Pivot), turn);
            }
            place += math.rotate(frame, stance.Beside);
            var ground = Under(stance.Place);
            var most = math.max(math.length(stand.Pivot), math.cmax(math.abs(stand.Ends)));
            var way = most;
            for (var i = 0; i < 48; i++)
            {
                var gap = Lowest(ground, stance.Place, new Pose(place + way * stance.Normal, turn), stand) - stance.Depth;
                way -= gap;
                if (way < -most)
                {
                    // It comes past everything, as its middle hangs over an edge. Then only its pivot tells how deep.
                    way = stance.Depth - math.dot(math.rotate(turn, stand.Pivot), stance.Normal);
                    break;
                }
                if (math.abs(gap) < Close)
                {
                    break;
                }
            }
            return new Pose(place + way * stance.Normal, turn);
        }

        // How a part is held that stands somewhere already, so that it keeps its depth and what it was turned by.
        internal readonly Stance Hold(Pose part, in PartStand stand)
        {
            var stance = Stance.New(stand);
            var length = math.rotate(part.rotation, stand.Front);
            stance.Rolls = stand.Long && (stand.Engine || math.abs(length.x) > Half);
            (stance.Front, stance.Out) = stance.Rolls ? (length, math.rotate(part.rotation, stand.Out)) : (stance.Front, stance.Out);
            TryTouch(part, stand, out var foot);
            var place = (float3)part.position + math.rotate(part.rotation, foot);
            stance.Normal = Surface(ref place, math.rotate(part.rotation, stand.Out));
            stance.Place = place;
            var frame = Frame(ref stance, stand);
            stance.Hand = math.normalize(math.mul(math.mul(math.conjugate(frame), part.rotation), stand.Frame));
            stance.Depth = Lowest(Under(place), place, part, stand);
            var beside = (float3)part.position - place;
            stance.Beside = math.rotate(math.conjugate(frame), beside - math.dot(beside, stance.Normal) * stance.Normal);
            return stance;
        }

        // The pivot or the end that is in the clay, seen from the part. The pivot if both are, or none.
        internal readonly bool TryTouch(Pose part, in PartStand stand, out float3 foot)
        {
            foot = stand.Pivot;
            if (Distance(Ship(part, foot)) <= Touching)
            {
                return true;
            }
            var nearest = Touching;
            for (var side = 0; side < 2; side++)
            {
                var distance = stand.Ends[side] != 0 ? Distance(Ship(part, stand.End(side))) : float.MaxValue;
                (nearest, foot) = distance <= nearest ? (distance, stand.End(side)) : (nearest, foot);
            }
            return math.any(foot != stand.Pivot);
        }

        // Leaves a part where it is if it may stay there. Otherwise it goes out or in, no farther than it has to. False if
        // there is no such place either, or if an engine would burn into the clay.
        internal readonly bool TrySeat(ClayPiece piece, in Stance stance, in PartStand stand, ref Pose part)
        {
            if (stand.Burns(part.rotation, stance.Normal))
            {
                return false;
            }
            (piece.Center, piece.Rotation) = (part.position, part.rotation);
            var ship = Clay;
            var last = ship.Pieces.Length;
            ship.Pieces.Add(piece);
            var moved = new PartSet();
            moved.Add(last);
            var place = Seat.Settle(ship, ~moved, moved, last, stance.Normal);
            part.position = place.Center;
            return place.Valid;
        }

        private static float3 Ship(Pose part, float3 point)
        {
            return (float3)part.position + math.rotate(part.rotation, point);
        }

        // Where the frame of the part lies on the ship: its front along x, and the clay below z.
        private static quaternion Frame(ref Stance stance, in PartStand stand)
        {
            if (stance.Rolls)
            {
                var away = stance.Normal - math.dot(stance.Normal, stance.Front) * stance.Front;
                stance.Out = math.length(away) > Flat ? math.normalize(away) : stance.Out;
            }
            else
            {
                stance.Out = stance.Normal;
                stance.Front = stand.Rig ? PleatsUp(stance.Normal, stance.Front) : Ahead(stance.Normal, stance.Front);
            }
            return new quaternion(new float3x3(stance.Front, math.cross(stance.Out, stance.Front), stance.Out));
        }

        // As far to the nose as the clay allows.
        private static float3 Ahead(float3 normal, float3 last)
        {
            var way = math.abs(normal.x) < Steep ? new float3(-1, 0, 0) : last;
            way -= math.dot(way, normal) * normal;
            // Never seen from the side before, so up is as good as any way.
            way = math.length(way) > Flat ? way : math.up() - normal.y * normal;
            return math.normalize(way);
        }

        // Along the ship, or across it at the nose and the tail, whichever way round has the folded pleats on top.
        private static float3 PleatsUp(float3 normal, float3 last)
        {
            var along = math.abs(normal.x) < Steep ? new float3(1, 0, 0) : new float3(0, 0, 1);
            var front = math.normalize(along - math.dot(along, normal) * normal);
            var pleats = math.cross(normal, front).y;
            return (math.abs(pleats) > Level ? pleats : math.dot(front, last)) < 0 ? -front : front;
        }

        // Moves a place to the surface nearest to it. Returns the way the surface faces there.
        private readonly float3 Surface(ref float3 place, float3 normal)
        {
            for (var i = 0; i < 4; i++)
            {
                normal = Normal(place, normal);
                place -= normal * Distance(place);
            }
            return normal;
        }

        // How far the lowest foot is from the clay that has this place on its surface. Only that counts: an end that passes over
        // a neighbour would lift the part up on it.
        private static float Lowest(in ShipSolid ground, float3 place, Pose part, in PartStand stand)
        {
            var lowest = float.MaxValue;
            foreach (var foot in stand.Feet())
            {
                lowest = math.min(lowest, ground.Distance(Ship(part, foot)));
            }
            return lowest - ground.Distance(place);
        }

        // The piece of the ship that is nearest to this place.
        private readonly ShipSolid Under(float3 place)
        {
            var (under, nearest) = (ShipSolid.Hull, ShipSolid.Hull.Distance(place));
            for (var i = -2; i < Clay.Pieces.Length; i++)
            {
                var solid = i == -2 ? ShipSolid.Deck : i == -1 ? ShipSolid.Fin : new ShipSolid { Piece = Clay.Pieces[i] };
                var distance = solid.Distance(place);
                (under, nearest) = distance < nearest ? (solid, distance) : (under, nearest);
            }
            return under;
        }

        private readonly float Distance(float3 point)
        {
            return math.min(Clay.Distance(point), math.min(ShipSolid.Deck.Distance(point), ShipSolid.Fin.Distance(point)));
        }

        private readonly float3 Normal(float3 point, float3 otherwise)
        {
            var slope = new float3();
            for (var i = 0; i < 3; i++)
            {
                var step = new float3();
                step[i] = Step;
                slope[i] = Distance(point + step) - Distance(point - step);
            }
            return math.normalizesafe(slope, otherwise);
        }
    }
}
