using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The one badge, on the top right corner of an icon: a sign in the colour of its level on a dark plate. Numbers go below
    // the picture inside the icon, never in here.
    [UxmlElement]
    internal partial class PanelBadge : VisualElement
    {
        public PanelBadge()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("badge");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("badge-sign");
            Add(sign);
            Show(null);
        }

        // Nothing to say hides it.
        internal void Show(MessageLevel? level)
        {
            style.display = level.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (item, look) in MessageLevels.Looks)
            {
                EnableInClassList(look, item == level);
            }
        }
    }
}
