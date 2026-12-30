using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // How far something on a panel has come, from 0 to 1, for whoever draws it. It slows down as it arrives, and turns round
    // from where it is seen. In real time, as panels also move while the game stands still.
    internal sealed class Glide
    {
        // A slower frame does not skip the way.
        private const float LongestFrame = 0.05f;

        private readonly Action<float> _draw;
        private readonly IVisualElementScheduledItem _frames;
        private double _last;
        private float _from;
        private float _to;
        private float _gone;
        private float _length;

        internal float At { get; private set; }
        // It asks for frames only on its way.
        internal bool Running { get; private set; }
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
            (_from, _to, _gone, _length) = (At, to, 0, seconds);
            _last = Time.realtimeSinceStartupAsDouble;
            Running = true;
            _frames.Resume();
            _draw(At);
        }

        // There at once, wherever it was on its way to.
        internal void Stay(float at)
        {
            At = at;
            Stop();
            _draw(At);
        }

        // Where it is, and without drawing.
        internal void Stop()
        {
            Running = false;
            _frames.Pause();
        }

        // From the start again.
        internal void Restart(float seconds)
        {
            At = 0;
            Go(1, seconds);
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
                At = _to;
                Stop();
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
