using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // How far a change has come, in real time. It slows as it arrives, and turns round from where it is seen.
    internal struct GlideValue
    {
        // A slower frame does not skip the way.
        internal const float LongestFrame = 0.05f;

        private float _from;
        private float _to;
        private float _gone;
        private float _length;

        internal float At { get; private set; }
        internal bool Running { get; private set; }

        internal void Go(float to, float seconds)
        {
            if (seconds <= 0)
            {
                Stay(to);
                return;
            }
            if (to == _to && Running || to == At && !Running)
            {
                return;
            }
            RestartTo(to, seconds);
        }

        internal void RestartTo(float to, float seconds)
        {
            (_from, _to, _gone, _length) = (At, to, 0, seconds);
            Running = true;
        }

        internal void Stay(float at)
        {
            At = at;
            Stop();
        }

        internal void Stop()
        {
            Running = false;
        }

        internal void Pass(double seconds)
        {
            if (!Running)
            {
                return;
            }
            _gone += Mathf.Clamp((float)seconds, 0, LongestFrame);
            var left = 1 - Mathf.Clamp01(_gone / _length);
            At = Mathf.Lerp(_from, _to, 1 - left * left);
            if (left <= 0)
            {
                Stay(_to);
            }
        }
    }

    // A glide on a panel asks for frames only on its way.
    internal sealed class Glide
    {
        private readonly Action<float> _draw;
        private readonly IVisualElementScheduledItem _frames;
        private GlideValue _value;
        private double _last;

        internal float At => _value.At;
        internal bool Running => _value.Running;
#if UNITY_EDITOR
        internal bool AtOnce { get; set; }
#endif

        internal Glide(VisualElement clock, Action<float> draw)
        {
            _draw = draw;
            _frames = clock.schedule.Execute(Frame).Every(0);
            _frames.Pause();
        }

        internal void Go(float to, float seconds)
        {
#if UNITY_EDITOR
            if (AtOnce)
            {
                Stay(to);
                return;
            }
#endif
            _value.RestartTo(to, seconds);
            _last = Time.realtimeSinceStartupAsDouble;
            _frames.Resume();
            _draw(At);
        }

        // There at once, wherever it was on its way to.
        internal void Stay(float at)
        {
            _value.Stay(at);
            _frames.Pause();
            _draw(At);
        }

        // Where it is, and without drawing.
        internal void Stop()
        {
            _value.Stop();
            _frames.Pause();
        }

        // From the start again.
        internal void Restart(float seconds)
        {
            _value.Stay(0);
            Go(1, seconds);
        }

        internal void Pass(double seconds)
        {
            if (!Running)
            {
                return;
            }
            _value.Pass(seconds);
            if (!Running)
            {
                _frames.Pause();
            }
            _draw(At);
        }

        private void Frame()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var passed = now - _last;
            _last = now;
            Pass(passed);
        }
    }
}
