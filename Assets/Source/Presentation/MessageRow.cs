using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // One message: the icon of its level, then its words in the same colour. Signs.uss gives it its look on every screen.
    internal sealed class MessageRow : VisualElement
    {
        private readonly Label _words = new();

        internal MessageRow()
        {
            AddToClassList("message");
            var mark = new VisualElement();
            mark.AddToClassList("mark");
            Add(mark);
            _words.AddToClassList("words");
            Add(_words);
        }

        // Nothing to say hides it.
        internal void Show(YardMessage? message)
        {
            style.display = message.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            _words.text = message?.Text ?? "";
            foreach (var (level, look) in MessageBox.Levels)
            {
                EnableInClassList(look, message?.Level == level);
            }
        }
    }
}
