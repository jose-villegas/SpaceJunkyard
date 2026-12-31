using System;
using Shared.Press;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // The part supplies its own glyph and name; the same ink as flight makes its pointer.
    internal sealed class PartNameLabel : IDisposable
    {
        private readonly VisualElement _root;
        private readonly VisualElement _layer;
        private readonly Label _bead = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement _glyph = new() { pickingMode = PickingMode.Ignore };
        private OrbitColors _colors;
        private string _icon;
        private Vector2 _start;
        private Vector2 _mark;
        private float _opacity;
        private bool _left;
        private int _shownFrame;

        internal VisualElement Body { get; }
        internal Label Text { get; }
        internal float Head => _bead.layout.width;
        internal Vector2 Size => new(Head + Text.layout.width, Body.layout.height);
        // Showing makes it transparent until it is placed, even if its place stays the same.
        internal bool Placed { get; private set; }
        internal bool Measured => Time.frameCount != _shownFrame && Size.x > 0 && Size.y > 0;

        internal PartNameLabel(VisualElement root, Label text)
        {
            _root = root;
            var index = text.parent == root ? root.IndexOf(text) : root.childCount;
            text.RemoveFromHierarchy();
            _layer = new VisualElement { pickingMode = PickingMode.Ignore };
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

        internal void Place(Vector2 bead, Vector2 mark, bool left, float opacity, float fold)
        {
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
            var start = _layer.WorldToLocal(bead);
            Body.style.opacity = opacity;
            Text.style.opacity = fold;
            var end = _layer.WorldToLocal(mark);
            if (_start != start || _mark != end || _opacity != opacity)
            {
                (_start, _mark, _opacity) = (start, end, opacity);
                MoveBead();
                _layer.MarkDirtyRepaint();
            }
        }

        private void BeadMeasured(GeometryChangedEvent evt)
        {
            MoveBead();
        }

        private void MoveBead()
        {
            // Keep layout at the origin: moving its edges would round the bead's width differently from frame to frame.
            var offset = _start - _bead.layout.center;
            Body.style.translate = new Translate(offset.x, offset.y);
        }

        private void Paint(CustomStyleResolvedEvent evt)
        {
            _colors = OrbitColors.Read(evt.customStyle);
            _layer.MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            _colors ??= OrbitColors.Read(_root.customStyle);
            if (_colors == null || _opacity <= 0)
            {
                return;
            }
            var pen = context.painter2D;
            LabelPointerInk.Draw(pen, _start, _mark, _colors, _colors.Target, opacity: _opacity);
        }
    }
}
