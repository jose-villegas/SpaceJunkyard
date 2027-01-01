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
        private readonly List<MessageRow> _rows = new();
        private readonly ScrollView _list;
        private int _last;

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
            _last = messages.Count - 1;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (i < messages.Count)
                {
                    var message = messages[messages.Count - 1 - i];
                    _rows[i].Show(message.Level, message.Text);
                    _rows[i].FocusOnTap(message.Focus);
                }
                else
                {
                    _rows[i].Show(null);
                    _rows[i].FocusOnTap(null);
                }
            }
        }

        // The most important one, from its first word on where it is higher than the list.
        internal void ShowFirst()
        {
            var beyond = _list.contentContainer.layout.height - _list.contentViewport.layout.height;
            if (beyond > 0 && _last >= 0)
            {
                _list.scrollOffset = new Vector2(0, Mathf.Min(beyond, _rows[_last].layout.y));
            }
        }
    }
}
