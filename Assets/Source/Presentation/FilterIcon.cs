using SpaceJunkyard.World.Ships;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The sign of a kind of part, or a funnel for no kind in particular.
    internal sealed class FilterIcon : VisualElement
    {
        private PartKind _kind;

        internal FilterIcon()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("filter-icon");
            AddToClassList(ClassFor(_kind));
        }

        internal void Show(PartKind kind)
        {
            if (kind == _kind)
            {
                return;
            }
            RemoveFromClassList(ClassFor(_kind));
            _kind = kind;
            AddToClassList(ClassFor(kind));
        }

        private static string ClassFor(PartKind kind)
        {
            return kind switch
            {
                PartKind.Drive => "filter-rocket",
                PartKind.Tanks => "tank",
                PartKind.Solar => "sun",
                PartKind.Scoop => "magnet",
                PartKind.Holds => "package",
                PartKind.Beam => "beam",
                _ => "filter-funnel"
            };
        }
    }
}
