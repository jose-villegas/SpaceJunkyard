using System;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Read each row once, without the repeated signs on the drawing or the outgoing digits.
    internal sealed class MapReader : IDisposable
    {
        private readonly VisualElement _arrival;
        private readonly VisualElement _radii;
        private readonly OrbitMap _map;
        private AccessibilityHierarchy _hierarchy;
        private AccessibilityNode _time;
        private AccessibilityNode _ends;

        internal MapReader(VisualElement arrival, VisualElement radii, OrbitMap map)
        {
            _arrival = arrival;
            _radii = radii;
            _map = map;
            _radii.RegisterCallback<GeometryChangedEvent>(Layout);
            _radii.RegisterCallback<DetachFromPanelEvent>(Detach);
            AssistiveSupport.screenReaderStatusChanged += Listen;
        }

        public void Dispose()
        {
            AssistiveSupport.screenReaderStatusChanged -= Listen;
            _radii.UnregisterCallback<GeometryChangedEvent>(Layout);
            _radii.UnregisterCallback<DetachFromPanelEvent>(Detach);
            Stop();
        }

        internal void ArrivalChanged()
        {
            if (_time != null)
            {
                _time.label = _map.ArrivalName;
            }
        }

        internal void RadiiChanged()
        {
            if (_ends != null)
            {
                _ends.label = _map.RadiiName;
            }
        }

        private void Layout(GeometryChangedEvent evt)
        {
            Listen(AssistiveSupport.isScreenReaderEnabled);
        }

        private void Detach(DetachFromPanelEvent evt)
        {
            Stop();
        }

        private void Listen(bool enabled)
        {
            if (!enabled || _radii.panel == null || !(_radii.layout.height > 0))
            {
                Stop();
                return;
            }
            // Never replace another screen's hierarchy.
            if (_hierarchy == null && AssistiveSupport.activeHierarchy == null)
            {
                _hierarchy = new AccessibilityHierarchy();
                _time = Row(_arrival, _map.ArrivalName);
                _ends = Row(_radii, _map.RadiiName);
                AssistiveSupport.activeHierarchy = _hierarchy;
            }
            _hierarchy?.RefreshNodeFrames();
        }

        private AccessibilityNode Row(VisualElement row, string words)
        {
            var node = _hierarchy.AddNode(words);
            node.role = AccessibilityRole.StaticText;
            node.frameGetter = () =>
            {
                var bounds = row.LocalToWorld(row.contentRect);
                var scale = row.panel.scaledPixelsPerPoint;
                return new Rect(bounds.position * scale, bounds.size * scale);
            };
            return node;
        }

        private void Stop()
        {
            if (_hierarchy != null && AssistiveSupport.activeHierarchy == _hierarchy)
            {
                AssistiveSupport.activeHierarchy = null;
            }
            _hierarchy = null;
            _time = _ends = null;
        }
    }
}
