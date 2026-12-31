using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using V2 = System.Numerics.Vector2;

namespace SpaceJunkyard.Presentation.Yard
{
    // The part outline and the tools are the yard's obstacles. The name turns around its point, with y down.
    internal sealed class PartLabelPlace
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
            internal IReadOnlyList<YardGizmo.LabelStroke> Handles;
        }

        private const float Farther = 0.125f;
        private const float HandleCost = 25;
        private const float ForeignWeight = 0.2f;
        private const float SearchStep = 7.5f;
        private const int Reaches = 23;
        private const float OtherSide = 0.35f;
        private const float KeepGoal = 0.2f;
        private const float PartOverlapCost = 8;
        private const float PixelSlack = 1.5f;
        private readonly List<Rect> _others = new();
        private readonly List<YardGizmo.LabelStroke> _handles = new();
        private LabelCircle _circle;
        private LabelFold _fold;
        private int _part = -1;
        private (int Reach, int Angle, bool Left)? _goal;
        private (float Angle, float Distance, bool Left) _picked;
        private (Vector2 Mark, Vector2 Size, float Head, Rect Part, Rect Bench, Rect Actions, bool Reduced) _inputs;
        private Vector2 _position;

        internal Vector2 Bead { get; private set; }
        internal Vector2 Mark { get; private set; }
        internal float Opacity => _circle.Opacity;
        internal bool Left => _fold.Left;
        internal bool Moving => _circle.Moving || _fold.Moving;
        internal float Fold { get; private set; }
        internal bool Changed { get; private set; }
        internal int Searches { get; private set; }

        internal Vector2 End(Rect box)
        {
            var ray = (Bead - Mark).normalized;
            if (ray == Vector2.zero)
            {
                return Mark;
            }
            return Mark + ray * LabelCircle.Edge(new V2(ray.x, ray.y), new V2(box.width / 2, box.height / 2));
        }

        internal void Leave()
        {
            _part = -1;
            _circle = default;
            _fold = default;
            _goal = null;
        }

        // Rounding to pixels makes a name a little bigger or smaller from place to place.
        internal static bool SameSize(Vector2 a, Vector2 b, float pixel = 0)
        {
            var most = Mathf.Max(0.5f, PixelSlack * pixel);
            return Mathf.Abs(a.x - b.x) < most && Mathf.Abs(a.y - b.y) < most;
        }

        internal bool Follow(int part, Vector2 mark, Vector2 size, float head, in Surroundings around, float seconds,
            out Vector2 position)
        {
            if (_part != part)
            {
                Leave();
                _part = part;
                Changed = true;
            }
            else
            {
                Changed = false;
            }
            var inputs = (mark, size, head, around.Part, around.Bench, around.Actions, UiMotion.Reduced);
            Changed |= !_inputs.Equals(inputs) || ListsChanged(around);
            if (Changed)
            {
                _inputs = inputs;
                Remember(_others, around.Others);
                Remember(_handles, around.Handles);
                Search(around);
            }
            if (_goal.HasValue && (Changed || Moving))
            {
                Move(seconds);
                Changed = true;
            }
            position = _position;
            return _goal.HasValue;
        }

        private bool ListsChanged(in Surroundings around) =>
            !Same(_others, around.Others, static (a, b) => a.Equals(b)) ||
            !Same(_handles, around.Handles, static (a, b) =>
                a.From.Equals(b.From) && a.To.Equals(b.To) && a.Width == b.Width);

        private static bool Same<T>(List<T> saved, IReadOnlyList<T> current, Func<T, T, bool> equal)
        {
            if (saved.Count != (current?.Count ?? 0))
            {
                return false;
            }
            for (var i = 0; i < saved.Count; i++)
            {
                if (!equal(saved[i], current[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private static void Remember<T>(List<T> saved, IReadOnlyList<T> current)
        {
            saved.Clear();
            for (var i = 0; i < (current?.Count ?? 0); i++)
            {
                saved.Add(current[i]);
            }
        }

        private V2 Half() => new(Mathf.Max(Mark.x - _inputs.Part.xMin, _inputs.Part.xMax - Mark.x),
            Mathf.Max(Mark.y - _inputs.Part.yMin, _inputs.Part.yMax - Mark.y));

        private void Search(in Surroundings around)
        {
            Searches++;
            Mark = _inputs.Mark;
            var wish = -Mathf.PI / 2;
            var half = Half();
            var best = float.PositiveInfinity;
            (int Reach, int Angle, bool Left)? goal = null;
            for (var reach = 0; reach < Reaches && best > reach * Farther - KeepGoal; reach++)
            {
                for (var i = 0; i < LabelCircle.Angles; i++)
                {
                    var angle = LabelCircle.At(wish, i);
                    var ray = LabelCircle.Ray(angle);
                    var distance = LeastDistance(ray, half) + reach * SearchStep;
                    var at = Mark + new Vector2(ray.X, ray.Y) * distance;
                    var left = ray.X < 0;
                    var turn = _circle.Cost(angle, wish, 1) + reach * Farther;
                    var cost = Cost(Box(at, _inputs.Size, _inputs.Head, left), around, turn - Bias(reach, i, left), best);
                    var mirror = Cost(Box(at, _inputs.Size, _inputs.Head, !left), around, turn + OtherSide - Bias(reach, i, !left), Mathf.Min(best, cost));
                    if (mirror < cost)
                    {
                        (cost, left) = (mirror, !left);
                    }
                    if (cost < best)
                    {
                        (best, _picked) = (cost, (angle, distance, left));
                        goal = (reach, i, left);
                    }
                }
            }
            _goal = goal;
        }

        private float Bias(int reach, int angle, bool left) => _goal == (reach, angle, left) ? KeepGoal : 0;

        private void Move(float seconds)
        {
            var offset = _circle.Follow(_picked.Angle, _picked.Distance, seconds, _inputs.Reduced);
            var direction = V2.Normalize(offset);
            var distanceShown = Mathf.Max(offset.Length(), LeastDistance(direction, Half()));
            Bead = Mark + new Vector2(direction.X, direction.Y) * distanceShown;
            Fold = _fold.Follow(_picked.Left, seconds, _inputs.Reduced);
            _position = Box(Bead, _inputs.Size, _inputs.Head, Left).min;
        }

        private static float LeastDistance(V2 direction, V2 half)
        {
            return LabelCircle.Edge(direction, half) + LabelCircle.Tip + LabelCircle.Line + 1;
        }

        private static float Cost(Rect box, in Surroundings around, float turn, float best)
        {
            if (turn >= best || !around.Bench.Contains(box.min) || !around.Bench.Contains(box.max) ||
                SafeArea.Overlap(box, around.Actions) > 0)
            {
                return float.PositiveInfinity;
            }
            var cost = turn + (PartOverlapCost * SafeArea.Overlap(box, around.Part) +
                ForeignWeight * Foreign(box, around.Others)) / (box.width * box.height);
            return cost + HandleCost * Covered(box, around.Handles, (best - cost) / HandleCost);
        }

        private static Rect Box(Vector2 bead, Vector2 size, float head, bool left)
        {
            return new Rect(bead - new Vector2(left ? size.x - head / 2 : head / 2, size.y / 2), size);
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

        private static int Covered(Rect name, IReadOnlyList<YardGizmo.LabelStroke> handles, float needed)
        {
            var count = 0;
            var box = new LabelBox(new System.Numerics.Vector2(name.center.x, name.center.y),
                new System.Numerics.Vector2(name.width, name.height));
            for (var i = 0; count < needed && i < (handles?.Count ?? 0); i++)
            {
                var line = handles[i];
                if (box.Crosses(new System.Numerics.Vector2(line.From.x, line.From.y),
                    new System.Numerics.Vector2(line.To.x, line.To.y), line.Width))
                {
                    count++;
                }
            }
            return count;
        }
    }
}
