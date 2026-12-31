using System;
using Shared.Press;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // A picture announcing the current state and a raised dot showing its place in the cycle.
    internal sealed class StateSign : IDisposable
    {
        private const float DotSpacing = 8;
        private const float DotCentre = 5;
        private const float HollowRadius = 3;
        private const float SeatRadius = 4;
        private const float RaisedRadius = 3.5f;
        private static readonly Color32 Rim = new(135, 145, 189, 255);
        private static readonly Color32 Hollow = new(17, 22, 47, 255);
        private static readonly Color32 Seat = new(17, 22, 52, 255);
        private static readonly Color32 Raised = new(255, 242, 204, 255);

        private readonly Button _button;
        private readonly VisualElement _dots;
        private readonly SignFold _fold;
        private readonly IVisualElementScheduledItem _ticking;
        private readonly int _count;
        private int _state = -1;
        private float _from;
        private float _dot;
        private double _started;

        internal bool Running { get; private set; }

        internal StateSign(Button button, string still, params string[] pictures)
        {
            _button = button;
            _count = pictures.Length;
            var face = button.Q(className: Presses.FaceClass) ?? button;
            var signs = new VisualElement { pickingMode = PickingMode.Ignore };
            signs.AddToClassList("state-sign");
            face.Add(signs);
            if (still != null)
            {
                var fixedSign = SignFold.Picture();
                fixedSign.AddToClassList(still);
                signs.Add(fixedSign);
            }
            _fold = new SignFold(signs, pictures);
            _dots = new VisualElement { pickingMode = PickingMode.Ignore };
            _dots.AddToClassList("state-dots");
            _dots.generateVisualContent += Draw;
            face.Add(_dots);
            _ticking = button.schedule.Execute(() => Pass(Time.unscaledTimeAsDouble - _started)).Every(1);
            _ticking.Pause();
            button.RegisterCallback<DetachFromPanelEvent>(Detached);
        }

        public void Dispose()
        {
            _ticking.Pause();
            _dots.generateVisualContent -= Draw;
            _button.UnregisterCallback<DetachFromPanelEvent>(Detached);
        }

        internal void Show(int state)
        {
            if (state == _state)
            {
                return;
            }
            var moves = _state >= 0 && Moves();
            _from = _dot;
            _state = state;
            _fold.Show(state);
            _started = Time.unscaledTimeAsDouble;
            Running = moves;
            if (moves)
            {
                _ticking.Resume();
            }
            else
            {
                Pass(UiMotion.Long);
            }
        }

        internal void Pass(double seconds)
        {
            var share = Moves() ? Mathf.Clamp01((float)(seconds / UiMotion.Long)) : 1;
            var eased = share * share * (3 - 2 * share);
            _dot = Mathf.Lerp(_from, _state, eased);
            _fold.Pass(eased);
            _dots.MarkDirtyRepaint();
            Running = share < 1;
            if (!Running)
            {
                _ticking.Pause();
            }
        }

        private void Detached(DetachFromPanelEvent evt)
        {
            Pass(UiMotion.Long);
        }

        private bool Moves()
        {
            if (UiMotion.Reduced || _button.panel == null || !(_button.layout.width > 0) || !_button.visible)
            {
                return false;
            }
            for (VisualElement item = _button; item != null; item = item.parent)
            {
                if (item.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }
            return true;
        }

        private void Draw(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            var start = (_dots.contentRect.width - (_count - 1) * DotSpacing) / 2;
            for (var i = 0; i < _count; i++)
            {
                var place = new Vector2(start + i * DotSpacing, DotCentre);
                Disc(pen, place + Vector2.up, HollowRadius, Rim);
                Disc(pen, place, HollowRadius, Hollow);
            }
            var raised = new Vector2(start + _dot * DotSpacing, DotCentre - 1);
            Disc(pen, raised + Vector2.up, SeatRadius, Seat);
            Disc(pen, raised, SeatRadius, Seat);
            Disc(pen, raised, RaisedRadius, Raised);
        }

        private static void Disc(Painter2D pen, Vector2 centre, float radius, Color colour)
        {
            pen.fillColor = colour;
            pen.BeginPath();
            pen.Arc(centre, radius, 0, 360f);
            pen.Fill();
        }
    }
}
