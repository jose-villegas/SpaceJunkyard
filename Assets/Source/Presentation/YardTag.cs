using System;
using System.Collections.Generic;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Finds room for the name of the selected part: next to the part, not on it. It stays on the side it has until another
    // one is clearly better, and then glides there. All in points of the panel, with y down.
    internal sealed class YardTag
    {
        // What the name has to keep clear of. The arrows and rings have a size only while they show.
        internal struct Surroundings
        {
            internal Rect Part;
            // Other parts near it, or null. On one of them the name would seem to be its own.
            internal IReadOnlyList<Rect> Others;
            internal Rect Bench;
            // What can be done with the part, over the bench, or nothing.
            internal Rect Actions;
            internal Vector2 Handles;
            internal float Arrow;
            internal float Ring;
        }

        internal const float GlideSeconds = 0.18f;
        // Between the name and whatever it stands next to.
        private const float Gap = 6;
        // Another spot has to cover less by this share of the name.
        private const float Better = 0.1f;
        // Covering what one can press counts more than covering the part.
        private const float Pressable = 4;
        // Covering another part counts less. At most as much as being away in a corner of the bench, or on its own part to keep
        // off another.
        private const float Other = 0.2f;

        // What the spot was chosen for. Anything else here asks for a new choice.
        private (int Part, bool Arrows, bool Rings, int Layout) _chosenFor;
        private Vector2 _size;
        private int _spot = -1;
        // It showed for the first time in this frame.
        private bool _new;
        private Vector2 _shown;
        // How far from its spot a glide began, and how much of it is left.
        private Vector2 _from;
        private float _left;

        // The name is gone. Next time it shows, it does so in its place.
        internal void Leave()
        {
            _spot = -1;
        }

        // Rounding to pixels makes a name a little bigger or smaller from place to place.
        internal static bool SameSize(Vector2 a, Vector2 b, float pixel = 0)
        {
            var most = Mathf.Max(0.5f, 1.5f * pixel);
            return Mathf.Abs(a.x - b.x) < most && Mathf.Abs(a.y - b.y) < most;
        }

        // The middle of the name, this many seconds after the last time. None at all is a correction in the same frame.
        internal Vector2 Follow(int part, int layout, Vector2 size, in Surroundings around, float seconds)
        {
            var key = (part, around.Arrow > 0, around.Ring > 0, layout);
            _new = _spot < 0 || part != _chosenFor.Part || (_new && seconds <= 0);
            var anew = _new || key != _chosenFor || !SameSize(size, _size);
            _chosenFor = key;
            _size = anew ? size : _size;
            var spot = Choose(size, around, anew ? -1 : _spot, out var place);
            _left = Mathf.Max(_left - seconds / GlideSeconds, 0);
            if (_new || UiMotion.Reduced)
            {
                _left = 0;
            }
            else if (anew || spot != _spot)
            {
                // From where it is seen, also in the middle of a glide.
                _from = _shown - place;
                _left = _from.sqrMagnitude > 1 ? 1 : 0;
            }
            _spot = spot;
            _shown = place + _from * (_left * _left * (3 - 2 * _left));
            return _shown;
        }

        // It stands above the part, or else to its side, or else below, or in a corner of the bench. The arrows leave it only
        // the sides of the one that points up. Rings have the part inside, so there it stands outside of them. Where all of
        // that is taken, the name covers as little as it can. Each spot moves smoothly with the part.
        internal static int Choose(Vector2 size, in Surroundings around, int last, out Vector2 place)
        {
            var (part, bench, handles, arrow, ring) = (around.Part, around.Bench, around.Handles, around.Arrow, around.Ring);
            var half = size / 2 + Vector2.one * Gap;
            var low = bench.min + half;
            var high = Vector2.Max(bench.max - half, low);
            Span<Vector2> spots = stackalloc Vector2[8];
            var count = 0;
            if (arrow > 0)
            {
                var right = handles.x + arrow + half.x;
                var left = handles.x - arrow - half.x;
                // Seen level, another arrow points straight to the side.
                var clear = handles.y - arrow - half.y;
                var above = Mathf.Min(part.yMin - half.y, clear);
                var beside = Mathf.Min(part.yMin, clear);
                spots[count++] = new Vector2(right, above);
                spots[count++] = new Vector2(left, above);
                spots[count++] = new Vector2(Mathf.Max(right, part.xMax + half.x), beside);
                spots[count++] = new Vector2(Mathf.Min(left, part.xMin - half.x), beside);
                // Between a part at the top of the bench and the arrows.
                spots[count++] = new Vector2(right, clear);
                spots[count++] = new Vector2(left, clear);
            }
            else
            {
                var taken = ring > 0 ? new Rect(handles - Vector2.one * ring, Vector2.one * (2 * ring)) : part;
                spots[count++] = new Vector2(taken.center.x, taken.yMin - half.y);
                spots[count++] = new Vector2(taken.xMax + half.x, taken.yMin + size.y / 2);
                spots[count++] = new Vector2(taken.xMin - half.x, taken.yMin + size.y / 2);
                spots[count++] = new Vector2(taken.center.x, taken.yMax + half.y);
                spots[count++] = new Vector2(high.x, high.y);
                spots[count++] = new Vector2(low.x, high.y);
            }
            var near = arrow > 0 ? count : 4;
            // Arrows point down to the lower corners.
            spots[count++] = new Vector2(high.x, low.y);
            spots[count++] = new Vector2(low.x, low.y);
            var (best, least, kept) = (0, float.MaxValue, float.MaxValue);
            for (var i = 0; i < count; i++)
            {
                spots[i] = Vector2.Max(low, Vector2.Min(high, spots[i]));
                var name = new Rect(spots[i] - size / 2, size);
                var astray = i >= near || SafeArea.Overlap(name, part) > 0;
                var others = around.Others == null ? 0 : astray ? size.x * size.y : Foreign(name, around.Others);
                var covered = Covered(name, around) + Other * others;
                kept = i == last ? covered : kept;
                if (covered < least)
                {
                    (best, least) = (i, covered);
                }
            }
            if (last >= 0 && last < count && kept <= least + Better * size.x * size.y)
            {
                best = last;
            }
            place = spots[best];
            return best;
        }

        // The most that it covers of any other part.
        private static float Foreign(Rect name, IReadOnlyList<Rect> others)
        {
            var most = 0f;
            for (var i = 0; i < (others?.Count ?? 0); i++)
            {
                most = Mathf.Max(most, SafeArea.Overlap(name, others[i]));
            }
            return most;
        }

        // How much is under the name, as an area.
        internal static float Covered(Rect name, in Surroundings around)
        {
            var handles = around.Handles;
            var arrow = around.Arrow > 0
                ? SafeArea.Overlap(name, Rect.MinMaxRect(handles.x - around.Arrow, around.Bench.yMin, handles.x + around.Arrow, handles.y)) : 0;
            var closest = Vector2.Max(name.min, Vector2.Min(name.max, handles));
            var ring = Mathf.Max(around.Ring - Vector2.Distance(closest, handles), 0) * name.width;
            return SafeArea.Overlap(name, around.Part) + Pressable * (SafeArea.Overlap(name, around.Actions) + arrow) + ring;
        }
    }
}
