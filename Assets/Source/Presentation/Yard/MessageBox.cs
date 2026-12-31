using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // A few short messages, and how many more there are.
    internal sealed class MessageBox
    {
        // The rest show up as these are dealt with. Until then their number shows.
        private const int Most = 2;

        private readonly List<MessageRow> _rows = new();
        private readonly Label _more = new() { name = "more" };

        internal MessageBox(VisualElement box)
        {
            for (var i = 0; i < Most; i++)
            {
                var row = new MessageRow();
                box.Add(row);
                _rows.Add(row);
            }
        }

        // The most important first. Those left out already are counted with the ones that do not fit.
        internal void Show(IReadOnlyList<YardMessage> messages, int left)
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                if (i < messages.Count)
                {
                    var message = messages[i];
                    _rows[i].Show(message.Level, message.Text);
                    _rows[i].FocusOnTap(message.Focus);
                }
                else
                {
                    _rows[i].Show(null);
                    _rows[i].FocusOnTap(null);
                }
            }
            var shown = Math.Min(messages.Count, _rows.Count);
            var hidden = messages.Count - shown + left;
            // Behind the last message in sight.
            _rows[Math.Max(shown, 1) - 1].Add(_more);
            _more.text = hidden > 0 ? $"+{hidden}" : "";
            _more.style.display = hidden > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
