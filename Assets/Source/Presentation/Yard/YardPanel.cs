using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // A panel of the yard in its place at the side: all of that place, or only its icon in the corner. The clay slides from one to the
    // other, and what lies on it comes and goes with the clay.
    internal sealed class YardPanel : IDisposable
    {
        private readonly VisualElement _place;
        private readonly VisualElement _body;
        private readonly VisualElement _button;
        private readonly PanelSlide _slide;
        private float _width;

        internal IconToggle Icon { get; }
        internal bool IsOpen => Icon.Size == PanelSize.Open;
        // What it takes of the screen, or will once its clay has come to rest.
        internal Rect Rest => _place.resolvedStyle.display == DisplayStyle.None ? Rect.zero
            : IsOpen ? _place.worldBound : _button.parent.LocalToWorld(_button.layout);

        // The player changed its size, or its place has another one.
        internal event Action Changed;

        internal YardPanel(VisualElement panel, IconToggle icon)
        {
            Icon = icon;
            _place = panel.parent;
            _body = panel.Q(className: "frame-body");
            _button = panel.Q(className: "fold-icon");
            _slide = new PanelSlide(panel, _body, _place);
            _slide.Moved += Follow;
            Icon.Resized += Show;
            _place.RegisterCallback<GeometryChangedEvent>(Measure);
            Show();
        }

        public void Dispose()
        {
            _place.UnregisterCallback<GeometryChangedEvent>(Measure);
            Icon.Resized -= Show;
            _slide.Moved -= Follow;
            _slide.Dispose();
            Icon.Dispose();
        }

        private void Measure(GeometryChangedEvent evt)
        {
            Show();
        }

        // On another screen it is there at once.
        private void Show()
        {
            var width = _place.layout.width;
            _slide.Go(IsOpen, width, false, width != _width);
            _width = width;
            Follow();
            Changed?.Invoke();
        }

        // On its way out nothing can be used any more.
        private void Follow()
        {
            _body.style.display = IsOpen || _slide.Moves ? DisplayStyle.Flex : DisplayStyle.None;
            _body.SetEnabled(IsOpen);
            _body.style.opacity = _slide.Moves ? Mathf.InverseLerp(PanelFrame.Icon, _width, _slide.Width) : StyleKeyword.Null;
        }
    }
}
