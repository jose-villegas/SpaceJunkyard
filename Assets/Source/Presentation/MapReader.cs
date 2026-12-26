using System;
using UnityEngine;
using UnityEngine.Accessibility;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Read each row once, without the repeated signs on the drawing or the outgoing digits.
    internal sealed class MapReader : IDisposable
    {
        private readonly VisualElement _panel;
        private readonly Button _toggle;
        private readonly VisualElement _arrival;
        private readonly VisualElement _radii;
        private readonly OrbitMap _map;
        private AccessibilityHierarchy _hierarchy;
        private AccessibilityNode _button;
        private AccessibilityNode _time;
        private AccessibilityNode _ends;

        internal MapReader(VisualElement panel, VisualElement arrival, VisualElement radii, OrbitMap map)
        {
            _panel = panel;
            _toggle = panel.Q<Button>("orbit-toggle");
            _arrival = arrival;
            _radii = radii;
            _map = map;
            _panel.RegisterCallback<GeometryChangedEvent>(Layout);
            _radii.RegisterCallback<GeometryChangedEvent>(Layout);
            _panel.RegisterCallback<DetachFromPanelEvent>(Detach);
            AssistiveSupport.screenReaderStatusChanged += Listen;
            Listen(AssistiveSupport.isScreenReaderEnabled);
        }

        public void Dispose()
        {
            AssistiveSupport.screenReaderStatusChanged -= Listen;
            _panel.UnregisterCallback<GeometryChangedEvent>(Layout);
            _radii.UnregisterCallback<GeometryChangedEvent>(Layout);
            _panel.UnregisterCallback<DetachFromPanelEvent>(Detach);
            Stop();
        }

        internal void ArrivalChanged()
        {
            if (_button == null)
            {
                return;
            }
            _button.label = _map.ToggleName;
            _button.value = _time.isActive ? "" : _map.FoldedName;
            if (_time.isActive)
            {
                _time.label = _map.ArrivalName;
            }
        }

        internal void RadiiChanged()
        {
            if (_ends != null && _ends.isActive)
            {
                _ends.label = _map.RadiiName;
            }
        }

        // Use the ordinary submit route so a screen reader also runs the press, sound and preference.
        internal static bool Activate(Button toggle)
        {
            if (toggle.panel == null || !toggle.enabledInHierarchy)
            {
                return false;
            }
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = toggle;
            toggle.SendEvent(submit);
            return true;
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
            if (!enabled || _panel.panel == null || !(_panel.layout.height > 0) || _panel.resolvedStyle.display == DisplayStyle.None)
            {
                Stop();
                return;
            }
            // Never replace another screen's hierarchy.
            if (_hierarchy == null && AssistiveSupport.activeHierarchy != null)
            {
                return;
            }
            if (_hierarchy == null)
            {
                _hierarchy = new AccessibilityHierarchy();
                _button = Row(_toggle, AccessibilityRole.Button);
                _button.invoked += () => Activate(_toggle);
                _time = Row(_arrival, AccessibilityRole.StaticText);
                _ends = Row(_radii, AccessibilityRole.StaticText);
            }
            var open = _panel.ClassListContains("open");
            _button.state = open ? AccessibilityState.Expanded : AccessibilityState.None;
            _time.isActive = _ends.isActive = open;
            ArrivalChanged();
            RadiiChanged();
            if (AssistiveSupport.activeHierarchy == null)
            {
                AssistiveSupport.activeHierarchy = _hierarchy;
            }
            _hierarchy.RefreshNodeFrames();
        }

        private AccessibilityNode Row(VisualElement row, AccessibilityRole role)
        {
            var node = _hierarchy.AddNode(_map.ToggleName);
            node.role = role;
            node.frameGetter = () =>
            {
                if (row.panel == null)
                {
                    return default;
                }
                var bounds = row.worldBound;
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
            _button = _time = _ends = null;
        }
    }
}
