using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The height that the open ship panel shares with the tip on top of it, below the money. When it gets short, the values
    // scroll between the name and the orders. With less than two rows of them left, whichever came last wins: a new tip
    // makes the panel a line, and a tap on the ship's icon brings it back in place of the tip.
    internal sealed class ShipRoom : IDisposable
    {
        // The row of the money at the top and the least space below it, in points.
        private const float TopRow = 48 + 2;
        // The second row is cut, so that one sees there is more.
        private const float LeastRows = 1.75f;
        private const float Slack = 0.5f;

        private readonly VisualElement _panel;
        private readonly IconToggle _toggle;
        private readonly SafeArea _area;
        private readonly ScrollView _values;
        private readonly VisualElement _rows;
        private readonly VisualElement _tip;
        private readonly Label _message;
        private readonly IVisualElementScheduledItem _later;
        // What the open panel needs, kept while it is a line: the values in full, one row, and everything around them.
        private float _all;
        private float _row;
        private float _rest;
        private bool _shipLast;

        internal ShipRoom(VisualElement panel, IconToggle toggle)
        {
            _panel = panel;
            _toggle = toggle;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _values = panel.Q<ScrollView>("ship-values");
            _rows = _values.Q("meters");
            _tip = panel.Q("tip");
            _message = _tip.Q<Label>("tip-message");
            _later = panel.schedule.Execute(Fit);
            _later.Pause();
            EdgeFades.Watch(_values, false);
            _area.RegisterCallback<GeometryChangedEvent>(StartOver);
            _panel.RegisterCallback<GeometryChangedEvent>(Follow);
            _rows.RegisterCallback<GeometryChangedEvent>(Follow);
            _tip.RegisterCallback<GeometryChangedEvent>(Follow);
            _message.RegisterValueChangedCallback(Hear);
            _toggle.Tapped += PreferShip;
        }

        public void Dispose()
        {
            _later.Pause();
            _area.UnregisterCallback<GeometryChangedEvent>(StartOver);
            _panel.UnregisterCallback<GeometryChangedEvent>(Follow);
            _rows.UnregisterCallback<GeometryChangedEvent>(Follow);
            _tip.UnregisterCallback<GeometryChangedEvent>(Follow);
            _message.UnregisterValueChangedCallback(Hear);
            _toggle.Tapped -= PreferShip;
        }

        // Another screen or size of the panels. Everything is measured again, which takes the open panel.
        private void StartOver(GeometryChangedEvent evt)
        {
            _all = 0;
            _toggle.GiveWay(false);
            _later.ExecuteLater(0);
        }

        private void Follow(GeometryChangedEvent evt)
        {
            Fit();
        }

        private void Hear(ChangeEvent<string> evt)
        {
            _shipLast = false;
            _later.ExecuteLater(0);
        }

        private void PreferShip()
        {
            _shipLast = true;
            _later.ExecuteLater(0);
        }

        private void Fit()
        {
            if (_toggle.Size == PanelSize.Open && _rows.layout.height > 0)
            {
                _all = _rows.layout.height;
                _row = _rows[0].layout.height;
                _rest = _panel.layout.height - _values.layout.height;
            }
            if (_toggle.Chosen != PanelSize.Open || _all <= 0)
            {
                _tip.RemoveFromClassList("waits");
                return;
            }
            // The panel keeps the same distance to the edge as the money. The tip hangs above the panel's top.
            var edge = _area.layout.height - _panel.layout.yMax;
            var most = _area.layout.height - 2 * edge - TopRow - _rest;
            var tip = _tip.resolvedStyle.display == DisplayStyle.None ? 0 : -_tip.layout.yMin;
            var crowded = most - tip < Mathf.Min(_all, LeastRows * _row) - Slack;
            _tip.EnableInClassList("waits", crowded && _shipLast);
            _toggle.GiveWay(crowded && !_shipLast);
            var room = crowded ? most : most - tip;
            _values.style.height = room >= _all - Slack ? _all : Cut(room);
        }

        // The edge runs through a row, never between two, or nothing would show that there is more.
        private float Cut(float room)
        {
            var height = 0f;
            foreach (var row in _rows.Children())
            {
                if (room >= row.layout.yMin + 0.8f * row.layout.height)
                {
                    height = row.layout.yMin + 0.8f * row.layout.height;
                }
                else if (room >= row.layout.yMin + 0.3f * row.layout.height)
                {
                    height = room;
                }
            }
            return height;
        }
    }
}
