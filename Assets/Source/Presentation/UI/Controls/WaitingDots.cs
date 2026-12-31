using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Three dots with a wave running through them: the game is working on it. Its size and place come from the style sheet.
    [UxmlElement]
    internal partial class WaitingDots : VisualElement
    {
        // One wave with its rest, how long a dot is up and down again, and how much later the next one starts, in seconds.
        private const double Round = 1.2;
        private const double Swing = 0.6;
        private const double Delay = 0.15;
        // How high a dot goes, as a part of the size of the sign.
        private const float Height = 1 / 6f;

        private readonly VisualElement[] _dots = new VisualElement[3];
        private readonly IVisualElementScheduledItem _wave;
        private bool _waiting;
        private float _size;

        internal bool Moving => _wave.isActive;

        internal bool Waiting
        {
            get => _waiting;
            set
            {
                _waiting = value;
                EnableInClassList("shown", value);
                Refresh();
            }
        }

        public WaitingDots()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("waiting-dots");
            for (var i = 0; i < _dots.Length; i++)
            {
                _dots[i] = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                _dots[i].AddToClassList("dot");
                _dots[i].style.left = Length.Percent(9.2f + 32.5f * i);
                Add(_dots[i]);
            }
            // Every frame, as dots that skip different ones would be out of step.
            _wave = schedule.Execute(Step).Every(0);
            _wave.Pause();
            // Without a size it is hidden, or something that holds it is.
            RegisterCallback<GeometryChangedEvent>(evt =>
            {
                _size = evt.newRect.height;
                Refresh();
            });
        }

        private void Refresh()
        {
            if (!_waiting || _size <= 0)
            {
                _wave.Pause();
                return;
            }
            Step();
            if (!UiMotion.Reduced)
            {
                _wave.Resume();
            }
        }

        // The place comes from one clock, in real time, so all dots on the screen are in step at every speed of the game.
        private void Step()
        {
            var now = Time.unscaledTimeAsDouble % Round;
            for (var i = 0; i < _dots.Length; i++)
            {
                _dots[i].style.translate = new Translate(0, UiMotion.Reduced ? 0 : -Height * _size * Lift(now - i * Delay));
            }
            if (UiMotion.Reduced)
            {
                _wave.Pause();
            }
        }

        private static float Lift(double time)
        {
            return time <= 0 || time >= Swing ? 0 : (1 - Mathf.Cos((float)(2 * Mathf.PI * time / Swing))) / 2;
        }
    }
}
