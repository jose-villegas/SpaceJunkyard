using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Shows that something runs low: its sign and its bar beat. Nothing else in the game may do that. Only scale and opacity
    // change, so nothing is laid out again. The style sheet has the colours, on a layer with the class "beat". With less
    // motion the host gets the class "low-still" instead.
    internal sealed class Pulse
    {
        // How much of the layer shows at the top.
        private const float Tint = 0.6f;
        private const float FirstTint = 0.8f;

        private readonly VisualElement _host;
        private readonly LowBeat _beat = new();
        private readonly List<Part> _parts = new();
        private readonly IVisualElementScheduledItem _step;
        private bool _seen;

        internal bool Moving => _step.isActive;

        internal Pulse(VisualElement host)
        {
            _host = host;
            // Every frame, as in WaitingDots.
            _step = host.schedule.Execute(Step).Every(0);
            _step.Pause();
            // Without a size it is hidden. What was low all along is no news once it is seen again.
            host.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                var seen = evt.newRect.height > 0;
                if (seen && !_seen)
                {
                    Meet();
                }
                _seen = seen;
                Refresh();
            });
        }

        // What grows, by how much at the top of a beat and of the first one, and where the layer lies, if it has one. A bar
        // only gets thicker, as its length is the value.
        internal Pulse Add(VisualElement grows, float by, float first, VisualElement tinted = null, bool bar = false)
        {
            VisualElement layer = null;
            if (tinted != null)
            {
                layer = new VisualElement { pickingMode = PickingMode.Ignore };
                layer.AddToClassList("beat");
                layer.style.opacity = 0;
                tinted.Add(layer);
            }
            _parts.Add(new Part { Grows = grows, Layer = layer, By = by, First = first, Bar = bar });
            return this;
        }

        internal void Show(bool low)
        {
            _host.EnableInClassList("low-still", low && UiMotion.Reduced);
            _beat.Show(low && !UiMotion.Reduced, Time.unscaledTimeAsDouble);
            Refresh();
        }

        internal void Meet()
        {
            _beat.Meet(Time.unscaledTimeAsDouble);
            Rest();
        }

        private void Refresh()
        {
            if (_host.layout.height > 0 && (_beat.Low || _beat.Beating))
            {
                _step.Resume();
                return;
            }
            _step.Pause();
            Rest();
        }

        private void Step()
        {
            var height = _beat.Height(Time.unscaledTimeAsDouble);
            if (!_beat.Low && !_beat.Beating)
            {
                _step.Pause();
            }
            if (height <= 0)
            {
                Rest();
                return;
            }
            foreach (var part in _parts)
            {
                var scale = 1 + (_beat.First ? part.First : part.By) * height;
                part.Grows.style.scale = new Scale(new Vector2(part.Bar ? 1 : scale, scale));
                if (part.Layer != null)
                {
                    part.Layer.style.opacity = (_beat.First ? FirstTint : Tint) * height;
                }
            }
        }

        private void Rest()
        {
            foreach (var part in _parts)
            {
                part.Grows.style.scale = StyleKeyword.Null;
                if (part.Layer != null)
                {
                    part.Layer.style.opacity = 0;
                }
            }
        }

        private struct Part
        {
            public VisualElement Grows;
            public VisualElement Layer;
            public float By;
            public float First;
            public bool Bar;
        }
    }
}
