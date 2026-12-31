using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Where the pictures are kept, and for how long.
    internal static partial class FacePictures
    {
        private const int PageSize = 2048;
        // Clear pixels between two pictures.
        private const int Gap = 2;

        private const int UsualPages = 2;
        // Full pages are cleared of what is no longer used, but not again so soon, in seconds.
        private const double Soon = 10;

        // In the order they were opened, so each lies over those before it.
        private static readonly List<Album> Albums = new();

        // Of one scene. The largest screen in all its states fits on them.
        internal static int MostPages { get; set; } = UsualPages;

        // For one more screen of a scene.
        internal static Album Open(Scene scene)
        {
            var album = Albums.Find(each => each.Scene == scene);
            if (album == null)
            {
                album = new Album(scene);
                Albums.Add(album);
            }
            album.Screens++;
            return album;
        }

        // A screen is gone, and with the last one of a scene all that was painted for it.
        internal static void Close(Album album)
        {
            album.Screens--;
            if (album.Screens > 0 || !Albums.Contains(album))
            {
                return;
            }
            using var _ = Work.Begin();
            var last = Albums[^1] == album;
            Albums.Remove(album);
            album.Forget();
            if (!last)
            {
                Dropped?.Invoke();
            }
        }

        private static void CloseAll()
        {
            Albums.ForEach(album => album.Forget());
            Albums.Clear();
        }

        // Its own, and those of the scenes that it lies over.
        private static IEnumerable<Picture> InReach(Album album)
        {
            foreach (var each in Albums)
            {
                foreach (var picture in each.Known.Values)
                {
                    yield return picture;
                }
                if (each == album)
                {
                    break;
                }
            }
        }

        // The pictures of one scene, for all of its screens. The yard of a refit has its own over that of the flight.
        internal sealed class Album
        {
            internal readonly Scene Scene;
            internal readonly PicturesByLook Known = new();
            internal readonly List<Picture> Waiting = new();
            private readonly List<RenderTexture> _pages = new();
            private int _x, _y, _high;
            private double _dropped = double.NegativeInfinity;
            private (float Scale, string Language) _for;
            private int? _opened;
            // A face had no room on the last page there may be. Another like it stands in, or its plain colour.
            private bool _full;
            private bool _told;

            internal int Screens { get; set; }
            internal bool Closed => Screens <= 0;

            // Whether this is the first frame that draws its faces.
            internal bool Opens => (_opened ??= Time.frameCount) == Time.frameCount;

            internal Album(Scene scene)
            {
                Scene = scene;
            }

            // Called by every screen before it lays itself out, as pictures cannot go while it draws. Those of another size or language
            // are of no use any more.
            internal void Watch(float scale, string language)
            {
                var now = (scale, language);
                var time = Time.realtimeSinceStartupAsDouble;
                // The graphics chip may lose what only it has.
                if (Known.Count > 0 && (now != _for && _for != default || _full && time - _dropped >= Soon || _pages.Exists(page => !page.IsCreated())))
                {
                    using var _ = Work.Begin();
                    Forget();
                    _dropped = time;
                    Dropped?.Invoke();
                }
                _for = now;
                FinishSome(true);
                FinishSome(false);
            }

            // What is done goes to its page before a panel that opens needs all of it in one frame. First what a face waits for.
            private void FinishSome(bool wanted)
            {
                for (var i = Waiting.Count - 1; i >= 0 && Spent() < Budget; i--)
                {
                    if (Waiting[i].Wanted == wanted && Waiting[i].Work.IsCompleted)
                    {
                        using var _ = Work.Begin();
                        Finish(Waiting[i]);
                    }
                }
            }

            // Once, however many faces go without.
            internal void TellFull()
            {
                if (!_told)
                {
                    _told = true;
                    Debug.LogWarning($"Clay: all {_pages.Count} pages of {Scene.name} are full, and a face has only its plain colour.");
                }
            }

            // Whoever still needs them gets them in one slow frame, as when a scene opens: rare, and the player's own change or nobody's choice.
            internal void Forget()
            {
                foreach (var picture in Waiting)
                {
                    picture.Work.Complete();
                    Object.DestroyImmediate(picture.Loose);
                }
                Waiting.Clear();
                foreach (var picture in Known.Values)
                {
                    if (picture.Single != null)
                    {
                        Object.DestroyImmediate(picture.Single);
                    }
                }
                foreach (var page in _pages)
                {
                    if (page != null)
                    {
                        page.Release();
                        Object.DestroyImmediate(page);
                    }
                }
                _pages.Clear();
                Known.Clear();
                (_for, _opened, _full) = (default, null, false);
            }

            // Row by row, from the upper left of a page.
            internal bool TryPlace(int wide, int high, out RenderTexture page, out RectInt at)
            {
                page = _pages.Count > 0 ? _pages[^1] : null;
                at = default;
                if (page != null && _x + wide > page.width)
                {
                    (_x, _y, _high) = (0, _y + _high + Gap, 0);
                }
                if (page == null || wide > page.width || _y + high > page.height)
                {
                    if (_pages.Count >= MostPages)
                    {
                        _full = true;
                        return false;
                    }
                    page = NewPage(Mathf.Max(PageSize, Mathf.NextPowerOfTwo(Mathf.Max(wide, high))));
                    _pages.Add(page);
                    (_x, _y, _high) = (0, 0, 0);
                }
                at = new RectInt(_x, _y, wide, high);
                _x += wide + Gap;
                _high = Mathf.Max(_high, high);
                return true;
            }

            // Only the graphics chip keeps it, and says when it has lost it.
            private static RenderTexture NewPage(int size)
            {
                var page = new RenderTexture(size, size, GraphicsFormat.R8G8B8A8_SRGB, GraphicsFormat.None)
                {
                    name = "Clay faces", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
                };
                page.Create();
                var before = RenderTexture.active;
                RenderTexture.active = page;
                GL.Clear(false, true, Color.clear);
                RenderTexture.active = before;
                return page;
            }
        }
    }
}
