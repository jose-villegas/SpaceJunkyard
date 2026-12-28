using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // One part in hand and all that hangs on it: where it goes and how it is seen. A part with copies takes one hand for each.
    internal sealed class YardHand : IDisposable
    {
        private CarryCheck _carry;
        // Pieces that hold without any part in hand, and whether this one held.
        private PartSet _attached;
        private bool _loose;
        // The edit of the clay of the ship that has the part again. Its own clay shows until that one is drawn.
        private int _joins = -1;
        // It has been somewhere, so it can be seen on its way from there.
        private bool _stood;

        // Where the finger would have it, which goes on while it waits elsewhere.
        internal Held Held;
        // A copy that is one with the first in the middle, and not seen.
        internal bool Merged;

        // Where it is.
        internal Held Shown { get; private set; }
        internal HandLook Look { get; } = new();
        internal HandClay Clay { get; }
        // Its place in the list, also for as long as it is still seen on its way.
        internal int Part { get; private set; }
        // Not known before the part first moves, nor is the seat.
        internal ShipLoad Load { get; private set; }
        internal HandSeat Seat { get; private set; }
        // It is off the clay of the ship and drawn by its own.
        internal bool Off { get; private set; }

        internal YardHand(HandClay clay)
        {
            Clay = clay;
        }

        public void Dispose()
        {
            _carry.Dispose();
            Clay.Dispose();
        }

        // What it carries is looked up while the finger has not moved yet. All of these are picked up together.
        internal void PickUp(ShipBlueprint ship, int part, IReadOnlyList<int> together)
        {
            PutDown();
            Held = default;
            _stood = Merged = false;
            Part = part;
            _carry = new CarryCheck(ship, part, together);
        }

        internal void PutDown()
        {
            _carry.Dispose();
            Load = null;
        }

        // Nothing hangs on a new part, not even what was loose where it comes by, nor what is in another hand.
        internal void Lift(ShipBlueprint ship, bool fresh, PartSet taken)
        {
            var carried = _carry.Finish(ship, out _attached, out _loose);
            Load = new ShipLoad(ship, Part, fresh ? null : carried.Where(part => !taken.Contains(part)));
            _stood = !fresh;
        }

        // Expects all parts in hand.
        internal void Sit(ShipBlueprint ship, in PartSet misplaced, in PartSet inHand, in Symmetry symmetry)
        {
            var seat = HandSeat.Of(ship, Load.Parts, _attached, _loose, misplaced, inHand);
            seat.Symmetry = symmetry;
            Seat = seat;
        }

        internal void TakeLook(ShipBlueprint ship, in PartSet misplaced)
        {
            Look.Take(ship, Load.Parts, misplaced.Contains(Part));
            Clay.Take(ship, Load.Parts);
        }

        internal void Put(in Held held)
        {
            Held = Shown = held;
        }

        // The finger went this far along the screen, which is seen this way.
        internal void Go(in Held held, in Held shown, float3 finger, float3 sight, float perPoint)
        {
            if (_stood)
            {
                Look.Follow(Shown.Pose, shown.Pose, math.mul(shown.Image, finger), math.mul(shown.Image, sight), perPoint);
            }
            _stood = true;
            (Held, Shown) = (held, shown);
        }

        // As part of a stray it is seen already.
        internal void Show(bool stray)
        {
            Off = Look.Loose && (Off || Clay.Ready && !stray);
            if (Off || Clay.Shown)
            {
                Clay.Show(Look.Seen, Look.Cover);
            }
        }

        // Without a moment with both clays, the part would be gone for a frame or two. Edit is the one that the clay of the ship
        // has now, or less than zero while another is due.
        internal void Join(int edit, int drawn)
        {
            if (Off || !Clay.Shown)
            {
                _joins = -1;
                return;
            }
            _joins = _joins < 0 ? edit : _joins;
            if (_joins >= 0 && drawn >= _joins)
            {
                Clay.Hide();
            }
        }

        // At once, as the design is about to change or leave, or as other clay shows the part.
        internal void EndLook()
        {
            Look.End();
            Clay.Hide();
            Off = Merged = false;
        }
    }
}
