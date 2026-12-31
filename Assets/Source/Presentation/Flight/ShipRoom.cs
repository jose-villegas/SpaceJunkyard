using System;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The height that the ship's panel shares with the messages on top of it, below the money. With too little for a single line,
    // whichever came last wins: a new message makes the open panel a line until it has left, and a tap on the rocket brings the panel
    // back and the message waits. It never takes a list of stations or a quote away, but waits until the player is done with it.
    internal sealed class ShipRoom : IDisposable
    {
        private const float Slack = 0.5f;
        // From the panel to its messages, as in the sheet.
        private const float Below = 6;

        private readonly SafeArea _area;
        private readonly IconToggle _toggle;
        private readonly ShipFrame _frame;
        private readonly MessageList _messages;
        private readonly VisualElement _seat;
        private bool _shipLast;
        private bool _fitting;

        // After the frame, which closes its list first when the rocket is tapped.
        internal ShipRoom(VisualElement panel, IconToggle toggle, ShipFrame frame, MessageList messages)
        {
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _toggle = toggle;
            _frame = frame;
            _messages = messages;
            _seat = panel.Q("message-panel");
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            _messages.Changed += Fit;
            _messages.Came += Hear;
            _frame.Listed += Fit;
            _frame.Moved += Follow;
            _toggle.Tapped += PreferShip;
        }

        public void Dispose()
        {
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            _messages.Changed -= Fit;
            _messages.Came -= Hear;
            _frame.Listed -= Fit;
            _frame.Moved -= Follow;
            _toggle.Tapped -= PreferShip;
        }

        private void Measure(GeometryChangedEvent evt)
        {
            Fit();
        }

        private void Hear()
        {
            _shipLast = false;
        }

        private void PreferShip()
        {
            _shipLast = _toggle.Chosen == PanelSize.Open;
            Fit();
        }

        private void Fit()
        {
            // What it changes tells it so.
            if (_fitting || !(_area.layout.height > 0))
            {
                return;
            }
            _fitting = true;
            var ordering = _frame.List.Shown;
            var tall = ordering || _toggle.Chosen == PanelSize.Open;
            var room = Room(_area.layout.size, ordering ? _frame.ListHeight : _frame.OpenHeight);
            var crowded = tall && room < _messages.Fewest - Slack;
            var gives = crowded && !ordering && !_shipLast && _messages.Speaks;
            var line = gives || !ordering && _toggle.Chosen == PanelSize.Line;
            if (line)
            {
                room = Room(_area.layout.size, ShipFrame.LineHeight);
            }
            _toggle.GiveWay(gives);
            _messages.Shut = crowded && !gives;
            _messages.Tight = (line || tall && !crowded) && _messages.Wanted > room + Slack;
            _fitting = false;
        }

        // The messages stand on the clay and its tab. While that is still too high for them, they would cover the money.
        private void Follow()
        {
            var clay = _frame.Slide;
            var covers = clay.Moves && Room(_area.layout.size, clay.Height + clay.Rise) < _messages.Least - Slack;
            _seat.style.marginBottom = clay.Rise > 0 ? Below + clay.Rise : StyleKeyword.Null;
            _seat.style.visibility = covers ? Visibility.Hidden : StyleKeyword.Null;
        }

        // Between a panel this high and the row of the money.
        internal static float Room(Vector2 area, float height)
        {
            return area.y - 2 * PanelFrame.Room(area).Edge - PanelFrame.Icon - height;
        }
    }
}
