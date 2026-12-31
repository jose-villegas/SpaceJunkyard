using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Shows that something runs low: its sign and its bar beat. Nothing else in the game may do that. Only scale and opacity
    // change, so nothing is laid out again. The style sheet has the colours, on a layer with the class "beat". With less
    // motion the host gets the class "low-still" instead.
    internal sealed class Pulse : IDisposable
    {
        // How much of the layer shows at the top.
        private const float Tint = 0.6f;
        private const float FirstTint = 0.8f;
        private const float BarGap = 3;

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
            host.RegisterCallback<GeometryChangedEvent>(Measure);
        }

        public void Dispose()
        {
            _step.Pause();
            _host.UnregisterCallback<GeometryChangedEvent>(Measure);
            Rest();
            foreach (var part in _parts)
            {
                if (!part.Plate)
                {
                    part.Layer?.RemoveFromHierarchy();
                }
            }
        }

        // What grows, by how much at the top of a beat and of the first one, and where the layer lies, if it has one. A bar
        // only gets thicker, as its length is the value.
        internal Pulse Add(VisualElement grows, float by, float first, VisualElement tinted = null, bool bar = false,
            float forced = 0)
        {
            VisualElement layer = null;
            if (tinted != null)
            {
                layer = new VisualElement { pickingMode = PickingMode.Ignore };
                layer.AddToClassList("beat");
                layer.style.opacity = 0;
                tinted.Add(layer);
            }
            _parts.Add(new Part
            {
                Grows = grows, Layer = layer, By = by, First = first, Forced = Mathf.Max(first, forced),
                Bar = bar
            });
            return this;
        }

        internal Pulse AddCaption(VisualElement caption, Label label, VisualElement bar, VisualElement tinted = null)
        {
            Add(caption, 0.12f, 0.20f, tinted, forced: 0.28f);
            var part = _parts[^1];
            part.Label = label;
            part.Before = bar;
            return this;
        }

        internal Pulse AddPlate(VisualElement plate)
        {
            _parts.Add(new Part { Layer = plate, Plate = true });
            return this;
        }

        internal void Answer()
        {
            var forcing = _beat.Low && (_beat.Beating || _beat.Answering);
            var from = 0f;
            foreach (var part in _parts)
            {
                part.From = (part.Size, part.Colour);
                var peak = part.Plate ? 1 : Mathf.Min(Growth(part, !forcing, forcing), Limit(part));
                var shown = part.Plate ? part.Colour : part.Size;
                if (peak > 0)
                {
                    from = Mathf.Max(from, shown / peak);
                }
            }
            _beat.Answer(Time.unscaledTimeAsDouble, from);
            Refresh();
            Step();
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
            if (!_beat.Low)
            {
                _step.Pause();
            }
            Rest();
        }

        private void Measure(GeometryChangedEvent evt)
        {
            var seen = evt.newRect.height > 0;
            if (seen && !_seen)
            {
                Meet();
            }
            _seen = seen;
            Refresh();
        }

        private void Refresh()
        {
            if (_host.layout.height > 0 && (_beat.Low || _beat.Beating || _beat.Answering))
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
            if (!_beat.Low && !_beat.Beating && !_beat.Answering)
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
                Paint(part, height);
            }
        }

        private void Paint(Part part, float height)
        {
            var strong = _beat.First || _beat.Forced;
            var size = part.Plate ? 0 : Mathf.Min(Growth(part, _beat.First, _beat.Forced), Limit(part));
            var colour = part.Plate ? strong ? 1 : 0.75f : strong ? FirstTint : Tint;
            var rising = _beat.RisingAnswer;
            var share = rising ? Mathf.InverseLerp(_beat.RiseFrom, 1, height) : height;
            part.Size = rising ? Mathf.Lerp(part.From.Size, size, share) : size * share;
            part.Colour = rising ? Mathf.Lerp(part.From.Colour, colour, share) : colour * share;
            if (part.Grows != null)
            {
                var scale = 1 + part.Size;
                part.Grows.style.scale = new Scale(new Vector2(part.Bar ? 1 : scale, scale));
            }
            if (part.Layer != null)
            {
                part.Layer.style.opacity = part.Colour;
            }
        }

        private static float Growth(Part part, bool first, bool forced)
        {
            if (part.Label?.resolvedStyle.display == DisplayStyle.None)
            {
                return forced ? 0.36f : first ? 0.28f : 0.18f;
            }
            return forced ? part.Forced : first ? part.First : part.By;
        }

        private static float Limit(Part part)
        {
            var width = part.Grows.layout.width;
            if (width > 0 && part.Before is { } bar && bar.resolvedStyle.display != DisplayStyle.None)
            {
                return Mathf.Max(0, bar.layout.xMin - part.Grows.layout.xMax - BarGap) / width;
            }
            return float.PositiveInfinity;
        }

        private void Rest()
        {
            foreach (var part in _parts)
            {
                part.Size = part.Colour = 0;
                if (part.Grows != null)
                {
                    part.Grows.style.scale = StyleKeyword.Null;
                }
                if (part.Layer != null)
                {
                    part.Layer.style.opacity = 0;
                }
            }
        }

        private sealed class Part
        {
            public VisualElement Grows;
            public VisualElement Layer;
            public Label Label;
            public VisualElement Before;
            public float By;
            public float First;
            public float Forced;
            public bool Bar;
            public bool Plate;
            public float Size;
            public float Colour;
            public (float Size, float Colour) From;
        }
    }
}
