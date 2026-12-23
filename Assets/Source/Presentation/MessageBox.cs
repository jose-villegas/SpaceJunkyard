using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A few short messages, each behind the icon and in the colour of its level.
    internal sealed class MessageBox
    {
        // The rest show up as these are dealt with. Until then their number shows.
        private const int Most = 2;

        // The style of each level.
        private static readonly Dictionary<MessageLevel, string> Levels = new()
        {
            [MessageLevel.Info] = "info", [MessageLevel.Warning] = "warning", [MessageLevel.Error] = "error"
        };

        private readonly List<(VisualElement Row, Label Words)> _rows = new();
        private readonly Label _more = new() { name = "more" };

        internal MessageBox(VisualElement box)
        {
            for (var i = 0; i < Most; i++)
            {
                var row = new VisualElement();
                row.AddToClassList("message");
                var mark = new VisualElement();
                mark.AddToClassList("mark");
                row.Add(mark);
                var words = new Label();
                words.AddToClassList("words");
                row.Add(words);
                box.Add(row);
                _rows.Add((row, words));
            }
            _rows[^1].Row.Add(_more);
        }

        // The most important first.
        internal void Show(IReadOnlyList<YardMessage> messages)
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                var (row, words) = _rows[i];
                var used = i < messages.Count;
                row.style.display = used ? DisplayStyle.Flex : DisplayStyle.None;
                words.text = used ? messages[i].Text : "";
                foreach (var (level, style) in Levels)
                {
                    row.EnableInClassList(style, used && messages[i].Level == level);
                }
            }
            var hidden = messages.Count - _rows.Count;
            _more.text = hidden > 0 ? $"+{hidden}" : "";
            _more.style.display = hidden > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
