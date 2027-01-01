using System;
using System.Runtime.CompilerServices;
using SpaceJunkyard.Presentation.App;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Lets every surface of a screen draw the kind of clay that its sheet names. One for each screen.
    internal sealed class ClayFaces : IDisposable
    {
        private static readonly ConditionalWeakTable<VisualElement, ClayFace> Faces = new();
        // Of clay with a tab, also before its element has a face.
        private static readonly ConditionalWeakTable<VisualElement, StrongBox<FaceShape?>> Shapes = new();
        // Where the pictures of a screen are kept.
        private static readonly ConditionalWeakTable<VisualElement, FacePictures.Album> Albums = new();

        private readonly VisualElement _root;
        private readonly FacePictures.Album _album;
        private readonly IVisualElementScheduledItem _watch;
        private bool _dressed;

        internal ClayFaces(VisualElement root, Scene scene)
        {
            _root = root;
            _album = FacePictures.Open(scene);
            Albums.AddOrUpdate(root, _album);
            _root.RegisterCallback<CustomStyleResolvedEvent>(Begin);
            FacePictures.Dropped += Renew;
            // Before each layout, or pictures would go while they are drawn.
            _watch = _root.schedule.Execute(() => _album.Watch(_root.scaledPixelsPerPoint, GameLanguage.Code)).Every(0);
            Begin();
        }

        public void Dispose()
        {
            _root.UnregisterCallback<CustomStyleResolvedEvent>(Begin);
            FacePictures.Dropped -= Renew;
            _watch.Pause();
            Albums.Remove(_root);
            FacePictures.Close(_album);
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

        // Null for clay without a tab.
        internal static void Shape(VisualElement element, FaceShape? shape)
        {
            Shapes.GetOrCreateValue(element).Value = shape;
            if (Faces.TryGetValue(element, out var clay))
            {
                clay.Shape(shape);
            }
        }

        internal static FaceShape? ShapeOf(VisualElement element)
        {
            return Shapes.TryGetValue(element, out var shape) ? shape.Value : null;
        }

        // Null for what lies on no screen, or on one that is gone.
        internal static FacePictures.Album AlbumOf(VisualElement element)
        {
            for (var each = element; each != null; each = each.hierarchy.parent)
            {
                if (Albums.TryGetValue(each, out var album))
                {
                    return album;
                }
            }
            return null;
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

        // Its plain colour is seen, as its picture is still on the way.
        internal static bool IsFlat(VisualElement element)
        {
            return Faces.TryGetValue(element, out var clay) && clay.Flat;
        }

        // It is drawn in every frame, for a colour on its way.
        internal static bool Follows(VisualElement element)
        {
            return Faces.TryGetValue(element, out var clay) && clay.Follows;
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
