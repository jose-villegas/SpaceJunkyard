using System;
using Shared.Press;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // The part supplies its own glyph and name; the same ink as flight makes its pointer.
    internal sealed class PartNameLabel : IDisposable
    {
        private const float FarEnd = 100;
        private const float Middle = 50;
        // In points. Less than this is no change of its shape.
        private const float Rigid = 0.05f;
        private readonly VisualElement _root;
        private readonly VisualElement _layer;
        private readonly Label _bead = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _glyph = new() { pickingMode = PickingMode.Ignore };
        private OrbitColors _colors;
        private string _icon;
        private Vector2 _start;
        private Vector2 _mark;
        // Where the bead is on its way out of the mark.
        private Vector2 _centre;
        // How far it has gone along since it was drawn.
        private Vector2 _shift;
        private float _opacity;
        private float _fold;
        private float _grown;
        private bool _left;
        private int _shownFrame;

        internal VisualElement Body { get; }
        internal Label Text { get; }
        internal float Head => _bead.layout.width;
        internal Vector2 Size => new(Head + Text.layout.width, Body.layout.height);
        // Showing makes it transparent until it is placed, even if its place stays the same.
        internal bool Placed { get; private set; }
        internal bool Measured => Time.frameCount != _shownFrame && Size.x > 0 && Size.y > 0;
        // With less motion it only fades.
        private float Seen => UiMotion.Reduced ? _opacity * _grown : _opacity;

        internal PartNameLabel(VisualElement root, Label text)
        {
            _root = root;
            var index = text.parent == root ? root.IndexOf(text) : root.childCount;
            text.RemoveFromHierarchy();
            _layer = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            _layer.StretchToParentSize();
            root.Insert(index, _layer);
            _layer.Add(Body = new VisualElement { pickingMode = PickingMode.Ignore });
            Body.AddToClassList("floating-label");
            Body.AddToClassList("part-pointing-label");
            Body.Add(_bead);
            _bead.AddToClassList(Presses.PressClass);
            _bead.AddToClassList("bead");
            _bead.AddToClassList("symbol");
            _bead.Add(_glyph);
            _glyph.AddToClassList("part-pointing-glyph");
            Body.Add(Text = text);
            text.AddToClassList("part-pointing-name");
            ClayFaces.Dress(Body);
            _bead.RegisterCallback<GeometryChangedEvent>(BeadMeasured);
            root.RegisterCallback<CustomStyleResolvedEvent>(Paint);
            _layer.generateVisualContent += Draw;
            Hide();
        }

        public void Dispose()
        {
            _root.UnregisterCallback<CustomStyleResolvedEvent>(Paint);
            _bead.UnregisterCallback<GeometryChangedEvent>(BeadMeasured);
            _layer.generateVisualContent -= Draw;
            _layer.RemoveFromHierarchy();
        }

        internal void Show(string icon)
        {
            if (_icon != icon)
            {
                if (_icon != null)
                {
                    _glyph.RemoveFromClassList(_icon);
                }
                _glyph.AddToClassList(icon);
                _icon = icon;
            }
            _layer.style.display = DisplayStyle.Flex;
            Text.style.display = DisplayStyle.Flex;
            Text.AddToClassList("shown");
            _shownFrame = Time.frameCount;
            Body.style.opacity = _opacity = 0;
            Placed = false;
            _layer.MarkDirtyRepaint();
        }

        internal void Hide()
        {
            _layer.style.display = DisplayStyle.None;
            Text.style.display = DisplayStyle.None;
            Text.RemoveFromClassList("shown");
            _opacity = 0;
            Body.style.opacity = 0;
        }

        // How much of it has come out of its mark. At rest this costs nothing.
        internal void Grow(float amount)
        {
            if (_grown != amount)
            {
                _grown = amount;
                Arrange();
            }
        }

        internal void Place(Vector2 bead, Vector2 mark, bool left, float opacity, float fold)
        {
            var (start, point) = (InRoot(bead), InRoot(mark));
            if (Placed && (_left, _opacity, _fold) == (left, opacity, fold) && Vector2.Distance(start - point, _start - _mark) < Rigid)
            {
                // It only goes along with its part, so it is moved as it is and not drawn anew.
                Shift(point - _mark);
                return;
            }
            Shift(Vector2.zero);
            if (_left != left)
            {
                _left = left;
                if (left)
                {
                    _bead.BringToFront();
                }
                else
                {
                    _bead.SendToBack();
                }
            }
            Placed = true;
            (_start, _mark, _opacity, _fold) = (start, point, opacity, fold);
            Arrange();
        }

        private Vector2 InRoot(Vector2 point) => _layer.parent.WorldToLocal(point) - _layer.layout.position;

        private void Shift(Vector2 by)
        {
            if (_shift != by)
            {
                _shift = by;
                _layer.style.translate = new Translate(by.x, by.y);
            }
        }

        private void BeadMeasured(GeometryChangedEvent evt)
        {
            Arrange();
        }

        private void Arrange()
        {
            var grown = UiMotion.Reduced ? 1 : _grown;
            var (line, bead, words) = (LabelGrowth.Line(grown), LabelGrowth.Bead(grown), LabelGrowth.Words(grown));
            var way = _start - _mark;
            // The line starts at the rim of its dot, or the dot would have a notch.
            _centre = line < 1 ? _mark + way.normalized * Mathf.Max(way.magnitude * line, 2 * LabelPointerInk.DotRadius) : _start;
            // Keep layout at the origin: moving its edges would round the bead's width differently from frame to frame.
            var middle = _bead.layout.center;
            var offset = _centre - middle;
            Body.style.translate = new Translate(offset.x, offset.y);
            Body.style.transformOrigin = new TransformOrigin(middle.x, middle.y);
            Body.style.scale = new Scale(Vector2.one * bead);
            Body.style.opacity = bead > 0 ? Seen : 0;
            Text.style.transformOrigin = new TransformOrigin(Length.Percent(_left ? FarEnd : 0), Length.Percent(Middle));
            Text.style.scale = new Scale(new Vector2(words, 1));
            Text.style.opacity = _fold * words;
            _layer.MarkDirtyRepaint();
        }

        private void Paint(CustomStyleResolvedEvent evt)
        {
            _colors = OrbitColors.Read(evt.customStyle);
            _layer.MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            _colors ??= OrbitColors.Read(_root.customStyle);
            if (_colors == null || Seen <= 0)
            {
                return;
            }
            var pen = context.painter2D;
            var grown = UiMotion.Reduced ? 1 : _grown;
            LabelPointerInk.Draw(pen, _centre, _mark, _colors, _colors.Target, LabelGrowth.Bead(grown), Seen, inkSize: LabelGrowth.Dot(grown));
        }
    }
}
