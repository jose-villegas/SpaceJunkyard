using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Lets every surface of a screen draw the kind of clay that its sheet names. One for each screen.
    internal sealed class ClayFaces : IDisposable
    {
        private static readonly ConditionalWeakTable<VisualElement, ClayFace> Faces = new();

        private readonly VisualElement _root;
        private readonly IVisualElementScheduledItem _watch;
        private bool _dressed;

        internal ClayFaces(VisualElement root)
        {
            _root = root;
            _root.RegisterCallback<CustomStyleResolvedEvent>(Begin);
            FacePictures.Dropped += Renew;
            // Before each layout, or pictures would go while they are drawn.
            _watch = _root.schedule.Execute(() => FacePictures.Watch(_root.scaledPixelsPerPoint, GameLanguage.Code)).Every(0);
            Begin();
        }

        public void Dispose()
        {
            _root.UnregisterCallback<CustomStyleResolvedEvent>(Begin);
            FacePictures.Dropped -= Renew;
            _watch.Pause();
        }

        // For what comes to a screen later on, once it is in its place.
        internal static void Dress(VisualElement top)
        {
            // Without the light of a palette the screen itself is still to come, with all that is in it.
            if (ClayFace.Skin != null)
            {
                top.Query<VisualElement>().ForEach(element => Faces.GetValue(element, each => new ClayFace(each)));
            }
        }

        // How far in a control is. Its hollow lies on the clay, not below it.
        internal static void Press(VisualElement face, float level)
        {
            if (Faces.TryGetValue(face, out var clay))
            {
                clay.Press(level > 0);
            }
        }

        // How far the element is scaled just now. Only the middle of its clay follows: corners, light and shade keep their size.
        internal static void Stretch(VisualElement element, Vector2 scale)
        {
            if (Faces.TryGetValue(element, out var clay))
            {
                clay.Stretch(scale);
            }
        }

        // The colour of its clay, if it has any.
        internal static Color? Colour(VisualElement element)
        {
            return Faces.TryGetValue(element, out var clay) ? clay.Colour : null;
        }

        // The clay that an element lies on, and where on it, once all has come to rest.
        internal static ClayFace Behind(VisualElement element, out Vector2 place)
        {
            place = Vector2.zero;
            for (var each = element; each.hierarchy.parent != null; each = each.hierarchy.parent)
            {
                place += each.layout.position;
                if (Faces.TryGetValue(each.hierarchy.parent, out var clay) && clay.Colour?.a > 0)
                {
                    return clay;
                }
            }
            return null;
        }

        // Whether it can be drawn without a wait. True for what has no clay.
        internal static bool IsReady(VisualElement element)
        {
            return !Faces.TryGetValue(element, out var clay) || clay.Ready;
        }

        private void Renew()
        {
            _root.Query<VisualElement>().ForEach(element =>
            {
                if (Faces.TryGetValue(element, out var clay))
                {
                    clay.Renew();
                }
            });
        }

        private void Begin(CustomStyleResolvedEvent evt)
        {
            Begin();
        }

        private void Begin()
        {
            var skin = SkinLight.Of(_root);
            if (skin != null && !_dressed)
            {
                _dressed = true;
                ClayFace.Skin = skin;
                Dress(_root);
            }
        }
    }
}
