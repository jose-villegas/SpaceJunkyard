using System;
using System.Numerics;

namespace SpaceJunkyard.Presentation.Labels
{
    // How a label gets to its next place: the short way round, the long one, or out of sight.
    internal enum LabelWay
    {
        Short, Long, Unseen
    }

    // The point itself follows the caller. Only the offset around it is sprung.
    internal struct LabelCircle
    {
        internal const float Tip = 17;
        internal const float Line = 13;
        internal const float Gap = 6;
        internal const int Angles = 72;
        private const float Turn = 2 * MathF.PI;
        private const float Response = 12;
        private const float MaxTurnSpeed = 5;
        private const float MaxPointSpeed = 480;
        private const float FadeDistance = 24;
        private const float Rest = 0.05f;
        private const float CurrentAngleWeight = 0.55f;
        private const float FarJump = 140;

        private Vector2 _shown;
        private Vector2 _goal;
        private Vector2 _speed;
        private bool _ready;
        private bool _fadingOut;

        internal float Opacity { get; private set; }
        internal bool Moving => _shown != _goal || Opacity < 1;
        internal float Angle => _shown.X;
        internal float Distance => _shown.Y;
        internal bool Ready => _ready;

        internal static float Travel(float seconds) => MaxPointSpeed * LabelPresence.Frame(seconds);

        internal void Rebase(Vector2 shift)
        {
            if (!_ready)
            {
                return;
            }
            if (shift.LengthSquared() > FarJump * FarJump)
            {
                _ready = false;
                return;
            }
            var offset = Ray(_shown.X) * _shown.Y + shift;
            _shown = new Vector2(Direction(offset), offset.Length());
            _speed = default;
        }

        internal static float Direction(Vector2 wish) => MathF.Atan2(wish.Y, wish.X);
        internal static Vector2 Ray(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));
        internal static float At(float wish, int step) => wish + step * Turn / Angles;
        internal static float Difference(float angle, float from) => MathF.IEEERemainder(angle - from, Turn);
        internal static float LongWay(float turn) => turn > 0 ? turn - Turn : turn + Turn;

        // The other way round costs what it is longer.
        internal static float Detour(float turn) => (Turn - 2 * MathF.Abs(turn)) * CurrentAngleWeight;

        internal readonly float Cost(float angle, float wish, float weight)
        {
            return weight * MathF.Abs(Difference(angle, wish)) +
                (_ready ? MathF.Abs(Difference(angle, Angle)) * CurrentAngleWeight : 0);
        }

        internal static float Edge(Vector2 ray, Vector2 half)
        {
            var x = ray.X == 0 ? float.PositiveInfinity : half.X / MathF.Abs(ray.X);
            var y = ray.Y == 0 ? float.PositiveInfinity : half.Y / MathF.Abs(ray.Y);
            return MathF.Min(x, y);
        }

        internal Vector2 Follow(float angle, float distance, float seconds, bool reduced, bool reveal = false,
            bool stayVisible = false, LabelWay way = LabelWay.Short)
        {
            seconds = LabelPresence.Frame(seconds);
            if (!_ready)
            {
                _shown = _goal = new Vector2(angle, distance);
                _ready = true;
                Opacity = reveal && !reduced ? 0 : 1;
            }
            var turn = Difference(angle, _shown.X);
            _goal = new Vector2(_shown.X + (way == LabelWay.Long ? LongWay(turn) : turn), distance);
            if (way == LabelWay.Unseen || reduced && !stayVisible)
            {
                FadeOrSnap(seconds, way == LabelWay.Unseen);
            }
            else
            {
                _shown = reduced ? _goal : Spring(seconds);
                if (reduced)
                {
                    _speed = default;
                }
                Opacity = stayVisible ? 1 : Math.Min(1, Opacity + LabelPresence.Step(seconds));
                _fadingOut = false;
            }
            return Ray(_shown.X) * _shown.Y;
        }

        private void FadeOrSnap(float seconds, bool unseen)
        {
            var far = Vector2.DistanceSquared(Ray(_shown.X) * _shown.Y, Ray(_goal.X) * _goal.Y) > FadeDistance * FadeDistance;
            _fadingOut |= unseen || far && Opacity == 1;
            if (_fadingOut)
            {
                Opacity = Math.Max(0, Opacity - LabelPresence.Step(seconds));
                if (Opacity > 0)
                {
                    return;
                }
                _fadingOut = false;
            }
            else
            {
                Opacity = Math.Min(1, Opacity + LabelPresence.Step(seconds));
            }
            _shown = _goal;
            _speed = default;
        }

        private Vector2 Spring(float seconds)
        {
            var delta = _shown - _goal;
            var rate = _speed + Response * delta;
            var decay = MathF.Exp(-Response * seconds);
            var next = _goal + (delta + rate * seconds) * decay;
            _speed = (_speed - Response * rate * seconds) * decay;
            var radius = Math.Max(1, Math.Max(_shown.Y, next.Y));
            var change = next - _shown;
            var turn = Math.Clamp(change.X, -MaxTurnSpeed * seconds, MaxTurnSpeed * seconds);
            var step = new Vector2(turn * radius, change.Y);
            var budget = Travel(seconds);
            if (step.LengthSquared() > budget * budget)
            {
                step = Vector2.Normalize(step) * budget;
            }
            next = _shown + new Vector2(step.X / radius, step.Y);
            if (MathF.Abs(next.X - _goal.X) * radius + MathF.Abs(next.Y - _goal.Y) <= Rest)
            {
                _speed = default;
                return _goal;
            }
            return next;
        }
    }

    // The face and its ink share one reversible amount. The caller decides when the subject changes.
    internal struct LabelPresence
    {
        private const float Duration = 0.15f;
        private const float MaxFrame = 0.05f;

        internal float Amount { get; private set; }
        internal bool Moving { get; private set; }

        internal static float Frame(float seconds) => Math.Clamp(seconds, 0, MaxFrame);

        internal static float Step(float seconds) => Frame(seconds) / Duration;

        internal void Follow(bool visible, float seconds, bool snap = false)
        {
            var goal = visible ? 1f : 0f;
            var step = Step(seconds);
            Amount = snap || MathF.Abs(goal - Amount) <= step
                ? goal : Amount + (visible ? step : -step);
            Moving = Amount != goal;
        }

        internal static float Size(float amount, bool reduced) => reduced ? 1 : amount;
    }

    // Close the tail towards its bead before laying it out on the other side.
    internal struct LabelFold
    {
        private const float OneWay = 0.09f;
        private bool _ready;
        private float _size;

        internal bool Left { get; private set; }
        internal bool Moving { get; private set; }

        internal void Close() => _size = 0;

        internal float Follow(bool left, float seconds, bool snap)
        {
            var step = LabelPresence.Frame(seconds) / OneWay;
            if (!_ready || snap)
            {
                _ready = true;
                Left = left;
                _size = 1;
            }
            else if (Left != left)
            {
                _size = Math.Max(0, _size - step);
                if (_size == 0)
                {
                    Left = left;
                }
            }
            else
            {
                _size = Math.Min(1, _size + step);
            }
            Moving = _size < 1;
            return _size;
        }
    }
}
