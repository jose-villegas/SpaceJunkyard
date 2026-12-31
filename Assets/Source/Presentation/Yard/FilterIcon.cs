using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // The sign of a choice above the cards, by the style class that has its picture.
    internal sealed class FilterIcon : VisualElement
    {
        internal string Sign { get; private set; }

        internal FilterIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("filter-icon");
        }

        internal void Show(string sign)
        {
            if (sign == Sign)
            {
                return;
            }
            if (Sign != null)
            {
                RemoveFromClassList(Sign);
            }
            Sign = sign;
            AddToClassList(sign);
        }
    }
}
