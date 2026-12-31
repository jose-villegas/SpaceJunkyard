using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Yard
{
    // What the balance marks show, on its way to the preview's answer. While a new answer is worked out it keeps the last one,
    // so it is close but not exact: only drawing may read it.
    internal sealed class YardBalanceTrail
    {
        internal enum Picture { Push, Gap, Opposed }

        internal const float OneEngine = 23;
        private const float MaxReach = 100;
        // A ship dragged along the limit does not change its picture back and forth.
        private const float Hold = 0.3f;

        private readonly List<EngineTrail> _engines = new(ShipBlueprint.MaxParts);
        private Trail _centre;
        private Trail _empty;
        private Trail _push;
        private Trail _way;
        private Trail _miss;
        private (int Sample, int Answer) _read = (-1, -1);
        private int _design;
        private bool _flies;
        private Picture _due;
        private float _held;

        // In yard units from the hull, and the push in points.
        internal Vector3 Centre => _centre.At;
        internal Vector3 Empty => _empty.At;
        internal Vector3 Push => _push.At;
        internal Vector3 Way => _way.At;
        internal Vector3 Miss => _miss.At;
        internal List<EngineTrail> Engines => _engines;
        internal Picture Shown { get; private set; }
        internal int Version { get; private set; }

        // Fresh marks, and those of another ship, start at their goals and know no earlier answer.
        internal void Follow(YardBalancePreview preview, float seconds, bool fresh)
        {
            fresh |= _design != preview.DesignNumber;
            _design = preview.DesignNumber;
            if (fresh)
            {
                _engines.Clear();
                _way = _miss = default;
                (_flies, _push.Goal, _read) = (true, default, (-1, -1));
            }
            var read = (preview.SampleNumber, preview.ThrottleVersion);
            if (_read != read)
            {
                _read = read;
                Read(preview);
            }
            Judge(preview, seconds, fresh);
            Move(fresh ? 1 : UiMotion.Follow(seconds));
        }

        private void Read(YardBalancePreview preview)
        {
            var fault = preview.Fault;
            _centre.Goal = fault.Centre;
            _empty.Goal = (float3)preview.Mass.Filled(0, 0);
            if (!fault.Individual)
            {
                (_way.Goal, _miss.Goal) = (fault.Way, fault.Miss);
                if (_way.At.Equals(Vector3.zero))
                {
                    (_way.At, _miss.At) = (_way.Goal, _miss.Goal);
                }
            }
            if (preview.Engines.IsEmpty)
            {
                (_flies, _push.Goal) = (true, default);
            }
            else if (preview.HasAnswer)
            {
                var balance = preview.Balance;
                _flies = balance.Flies;
                if (_flies)
                {
                    _push.Goal = Vector3.ClampMagnitude((float3)(balance.Forward * balance.Push) * OneEngine, MaxReach);
                }
            }
            _due = _flies ? Picture.Push : fault.Individual ? Picture.Opposed : Picture.Gap;
            ReadEngines(preview);
        }

        private void ReadEngines(YardBalancePreview preview)
        {
            foreach (var engine in _engines)
            {
                engine.Here = false;
            }
            // Undo and Load bring new parts. First come those that stand where they stood, then those in the same order.
            for (var i = 0; i < preview.Engines.Length; i++)
            {
                var part = preview.EnginePart(i);
                foreach (var engine in _engines)
                {
                    if (!engine.Here && engine.Part.StandsLike(part))
                    {
                        engine.Take(part, i);
                        break;
                    }
                }
            }
            var working = 0;
            for (var i = 0; i < preview.Engines.Length; i++)
            {
                var engine = Find(preview.EnginePart(i), i);
                if (preview.HasAnswer && _flies)
                {
                    engine.Throttle = preview.Throttles[i];
                    engine.Lean = Quaternion.FromToRotation((float3)preview.Engines[i].Push, preview.Ways[i]);
                }
                else if (preview.HasAnswer)
                {
                    engine.Lean = Quaternion.identity;
                }
                engine.Aim(preview.Engines[i], preview.EngineNoses[i]);
                working += engine.Throttle > 0 ? 1 : 0;
            }
            foreach (var engine in _engines)
            {
                engine.Size(separate: working > 1, several: preview.Engines.Length > 1);
            }
        }

        private EngineTrail Find(ShipPart part, int order)
        {
            EngineTrail found = null;
            foreach (var engine in _engines)
            {
                if (engine.Part == part)
                {
                    found = engine;
                    break;
                }
                found ??= !engine.Here && engine.Order == order && engine.Part.Id == part.Id ? engine : null;
            }
            if (found == null)
            {
                found = new EngineTrail();
                _engines.Add(found);
            }
            found.Take(part, order);
            return found;
        }

        private void Judge(YardBalancePreview preview, float seconds, bool fresh)
        {
            _held = _due == Shown ? 0 : _held + Mathf.Min(seconds, GlideValue.LongestFrame);
            if (fresh || preview.Settled || preview.Engines.IsEmpty || _held >= Hold)
            {
                Shown = _due;
            }
        }

        private void Move(float share)
        {
            var moves = _centre.Pass(share) | _empty.Pass(share) | _push.Pass(share, turns: true) |
                _way.Pass(share, turns: true) | _miss.Pass(share);
            for (var i = _engines.Count - 1; i >= 0; i--)
            {
                moves |= _engines[i].Pass(share);
                if (_engines[i].Gone)
                {
                    _engines.RemoveAt(i);
                }
            }
            Version += moves ? 1 : 0;
        }
    }

    internal sealed class EngineTrail
    {
        private Trail _place;
        private Trail _nose;
        private Trail _way;
        // Its presence, its share of the push and its ring at rest, each from 0 to 1.
        private Trail _sizes;

        internal ShipPart Part { get; private set; }
        internal int Order { get; private set; }
        internal bool Here { get; set; }
        // Null until the first answer with this engine.
        internal float? Throttle { get; set; }
        // From the part's own line to its push in the last answer. A refusal has none.
        internal Quaternion Lean { get; set; } = Quaternion.identity;
        internal Vector3 Place => _place.At;
        internal Vector3 Nose => _nose.At;
        internal Vector3 Way => _way.At;
        internal float Presence => _sizes.At.x;
        internal float Share => _sizes.At.y;
        internal float Idle => _sizes.At.z;
        internal bool Gone => !Here && _sizes.At.Equals(Vector3.zero);

        internal void Take(ShipPart part, int order)
        {
            (Part, Order, Here) = (part, order, true);
        }

        internal void Aim(in Engine engine, float3 nose)
        {
            (_place.Goal, _nose.Goal, _way.Goal) = ((float3)engine.Place, nose, Lean * (float3)math.normalizesafe(engine.Push));
            if (_way.At.Equals(Vector3.zero))
            {
                // A new one grows where it stands.
                (_place.At, _nose.At, _way.At) = (_place.Goal, _nose.Goal, _way.Goal);
            }
        }

        // The arrow through the mass is enough for one working engine.
        internal void Size(bool separate, bool several)
        {
            _sizes.Goal = Here
                ? new Vector3(1, separate ? Throttle ?? 0 : 0, several && Throttle <= 0 ? 1 : 0) : Vector3.zero;
        }

        internal bool Pass(float share)
        {
            return _place.Pass(share) | _nose.Pass(share) | _way.Pass(share, turns: true) | _sizes.Pass(share);
        }
    }

    // Something that follows a goal, which may move at any time.
    internal struct Trail
    {
        private const float Rest = 0.001f;

        internal Vector3 At;
        internal Vector3 Goal;

        // What turns keeps its length on the way, even to the opposite direction. False once it rests.
        internal bool Pass(float share, bool turns = false)
        {
            if (At.Equals(Goal))
            {
                return false;
            }
            At = turns ? Vector3.Slerp(At, Goal, share) : Vector3.Lerp(At, Goal, share);
            if ((At - Goal).sqrMagnitude < Rest * Rest)
            {
                At = Goal;
            }
            return true;
        }
    }
}
