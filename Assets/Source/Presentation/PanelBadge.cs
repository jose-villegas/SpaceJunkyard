using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The one badge, on the top right corner of an icon: a sign in the colour of its level on a dark plate. Numbers go below
    // the picture inside the icon, never in here.
    [UxmlElement]
    internal partial class PanelBadge : VisualElement
    {
        private (MessageLevel? Level, string Doing) _shown;

        public PanelBadge()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("badge");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("badge-sign");
            Add(sign);
            style.display = DisplayStyle.None;
        }

        // Nothing to say hides it. While all is well, the sign can tell what a ship is doing, by its class in Signs.uss.
        internal void Show(MessageLevel? level, string doing = null)
        {
            if (_shown == (level, doing))
            {
                return;
            }
            if (_shown.Doing != null)
            {
                RemoveFromClassList(_shown.Doing);
            }
            if (doing != null)
            {
                AddToClassList(doing);
            }
            _shown = (level, doing);
            style.display = level.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (item, look) in MessageLevels.Looks)
            {
                EnableInClassList(look, item == level);
            }
        }
    }
}
