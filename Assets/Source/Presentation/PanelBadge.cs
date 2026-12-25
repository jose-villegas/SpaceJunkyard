using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // What a badge shows. The level gives it its colour.
    internal enum BadgeSign
    {
        // The sign of the level itself.
        Level,
        Idle,
        Flying,
        Collecting,
        Selling,
        Refueling,
        Well,
        More,
        Money
    }

    // The one badge, on the top right corner of an icon: a sign in the colour of its level on a dark plate. Numbers go below
    // the picture inside the icon, never in here.
    [UxmlElement]
    internal partial class PanelBadge : VisualElement
    {
        // The class of each sign in Signs.uss.
        private static readonly Dictionary<BadgeSign, string> Signs = new()
        {
            [BadgeSign.Idle] = "idle", [BadgeSign.Flying] = "flying", [BadgeSign.Collecting] = "collecting",
            [BadgeSign.Selling] = "selling", [BadgeSign.Refueling] = "refueling", [BadgeSign.Well] = "well",
            [BadgeSign.More] = "more", [BadgeSign.Money] = "money"
        };

        private (MessageLevel? Level, BadgeSign Sign) _shown;

        public PanelBadge()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("badge");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("badge-sign");
            Add(sign);
            style.display = DisplayStyle.None;
        }

        // Nothing to say hides it.
        internal void Show(MessageLevel? level, BadgeSign sign = BadgeSign.Level)
        {
            if (_shown == (level, sign))
            {
                return;
            }
            _shown = (level, sign);
            style.display = level.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (item, look) in MessageLevels.Looks)
            {
                EnableInClassList(look, item == level);
            }
            foreach (var (item, look) in Signs)
            {
                EnableInClassList(look, item == sign);
            }
        }
    }
}
