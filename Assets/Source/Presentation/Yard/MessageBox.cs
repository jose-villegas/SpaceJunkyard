using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // Everything that the design still needs. The most important stands at the end, next to the icon, and the others above it.
    internal sealed class MessageBox
    {
        // Layouts are rounded to pixels.
        private const float Slack = 0.5f;
        // As high as the fades of the list in Shipyard.uss.
        private const float SoftEdge = 9;

        private readonly List<MessageRow> _rows = new();
        private readonly ScrollView _list;
        private readonly List<YardMessage> _said = new();
        private int _last;
        // The most important of the worst level: what is wrong comes before a hint.
        private int _worst;

        internal MessageBox(ScrollView list)
        {
            _list = list;
            EdgeFades.Watch(list);
            list.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => ShowFirst());
            list.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => ShowFirst());
        }

        // The most important first.
        internal void Show(IReadOnlyList<YardMessage> messages)
        {
            while (_rows.Count < messages.Count)
            {
                var row = new MessageRow();
                row.EnableInClassList("below", _rows.Count > 0);
                _rows.Add(row);
                _list.Add(row);
            }
            _last = _worst = messages.Count - 1;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (i < messages.Count)
                {
                    var message = messages[messages.Count - 1 - i];
                    if (message.Level >= messages[messages.Count - 1 - _worst].Level)
                    {
                        _worst = i;
                    }
                    _rows[i].Show(message.Level, message.Text);
                    _rows[i].FocusOnTap(message.Focus);
                }
                else
                {
                    _rows[i].Show(null);
                    _rows[i].FocusOnTap(null);
                }
            }
            // The same news again leaves the list where the player has it.
            if (!IsSaid(messages))
            {
                _said.Clear();
                _said.AddRange(messages);
                ShowFirst();
            }
        }

        private bool IsSaid(IReadOnlyList<YardMessage> messages)
        {
            var same = _said.Count == messages.Count;
            for (var i = 0; same && i < messages.Count; i++)
            {
                same = _said[i].Level == messages[i].Level && _said[i].Text == messages[i].Text;
            }
            return same;
        }

        // As many as there is room for, but from the worst on in any case. The list always begins with the first line of a message, so
        // there is some free room at its end where the one before does not fit.
        internal void ShowFirst()
        {
            var room = _list.contentViewport.layout.height;
            var end = _last < 0 ? 0 : _rows[_last].layout.yMax;
            // Without a layout these are no numbers.
            if (!(room > 0 && end > 0))
            {
                return;
            }
            var first = 0;
            while (first < _worst && end - StartOf(first) > room + Slack)
            {
                first++;
            }
            var start = StartOf(first);
            _list.contentContainer.style.paddingBottom = first > 0 ? Mathf.Max(0, start + room - end) : 0;
            _list.scrollOffset = new Vector2(0, start);
        }

        // Where the list has to begin for the first line of this message to stand clear of the soft edge.
        private float StartOf(int row)
        {
            return row == 0 ? 0 : _rows[row].layout.y - Mathf.Max(0, SoftEdge - _rows[row].Lead);
        }
    }
}
