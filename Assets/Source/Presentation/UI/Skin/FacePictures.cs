using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SpaceJunkyard.Presentation.UI.Controls;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using FaceKey = System.ValueTuple<SpaceJunkyard.Presentation.UI.Skin.FaceKind, string, UnityEngine.Color, UnityEngine.Color, UnityEngine.Vector2Int, UnityEngine.Vector4, float>;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Face, light and shadow of a surface as one picture, worked out once for each look and size and kept side by side on large
    // pages. Where a face is plain, only its corners are kept and the rest is stretched.
    internal static partial class FacePictures
    {
        private const double UsualBudget = 0.4;
        // After so many frames with its plain colour a face goes first, past the budget. Its job is not waited for even then.
        internal const int MostFlat = 2;

        // The size in points of a picture for a folded panel whose faces are not stretched. It stands in until the real size is known.
        private const float StandIn = 48;

        internal sealed class Picture
        {
            internal Album Album;
            internal RenderTexture Page;
            // A small fixed picture kept on its own, so it cannot make the album take another page.
            internal Texture2D Single;
            internal RectInt At;
            // Room for the shadow around the face.
            internal RectOffsets Room;
            internal Layout Layout;
            internal FaceKind Kind;
            internal string Tone;
            internal Color Face;
            internal Vector4 Corners;
            internal float Scale;
            // Until its pixels are on the page.
            internal Texture2D Loose;
            internal JobHandle Work;
            // A face shows its plain colour until it is there.
            internal bool Wanted;
        }

        internal sealed class PicturesByLook : Dictionary<FaceKey, Picture>
        {
        }

        // How the picture of a face is cut, in pixels: what is kept at the edges, or zero, where it is not stretched that way.
        internal readonly struct Layout
        {
            internal readonly int Wide, High, Keep, Across, Down;
            internal readonly Vector2Int Held;

            internal Layout(FaceKind kind, Vector2 size, Vector4 corners, float scale)
            {
                Wide = Mathf.Max(1, Mathf.RoundToInt(size.x * scale));
                High = Mathf.Max(1, Mathf.RoundToInt(size.y * scale));
                Keep = Mathf.CeilToInt(Mathf.Max(FacePaint.DeepestOf(kind, 1 / scale), Mathf.Max(Mathf.Max(corners.x, corners.y), Mathf.Max(corners.z, corners.w))) * scale) + 1;
                // The light of a roll is the same all along it, and a bar changes its length all the time.
                var plain = IsPlain(kind);
                Across = (plain || kind.Roll) && Wide > 2 * Keep + 2 ? Keep : 0;
                Down = plain && High > 2 * Keep + 2 ? Keep : 0;
                Held = new Vector2Int(Across > 0 ? 2 * Keep + 2 : Wide, Down > 0 ? 2 * Keep + 2 : High);
            }

            // Of any size that is stretched both ways.
            internal Layout(FaceKind kind, Vector4 corners, float scale)
                : this(kind, 4096 * Vector2.one, corners, scale)
            {
            }
        }

        internal readonly struct RectOffsets
        {
            internal readonly int Left, Top, Right, Bottom;

            internal RectOffsets(in FacePaint paint, float scale)
            {
                Left = Pixels(paint.Shadow(Vector2.left), scale);
                Top = Pixels(paint.Shadow(Vector2.down), scale);
                Right = Pixels(paint.Shadow(Vector2.right), scale);
                Bottom = Pixels(paint.Shadow(Vector2.up), scale);
            }

            private static int Pixels(float points, float scale) => Mathf.CeilToInt(points * scale) + 1;
        }

        // What the main thread does for faces, the wait for the jobs and the way to the graphics chip included.
        private static readonly ProfilerMarker Cost = new("Clay faces");
        // Its parts: handing a picture to the jobs that paint it, moving it to its page, and the triangles.
        private static readonly ProfilerMarker Painting = new("Clay faces: painting"), Moving = new("Clay faces: moving"), Meshing = new("Clay faces: mesh");
        private static readonly float[] ToX = new float[4], ToY = new float[4], FromX = new float[4], FromY = new float[4];
        private static int _frame;
        private static long _spent;
        // When the work began that is being done just now.
        private static long? _began;

        internal static int Count => Albums.Sum(album => album.Known.Count);
        internal static int CountOf(Color face) => Albums.Sum(album => album.Known.Keys.Count(key => key.Item3 == face));

        // What the faces of one frame may take of the main thread, in milliseconds. Whatever is over waits for the next one.
        internal static double Budget { get; set; } = UsualBudget;

        // Pictures are gone, and whoever drew with them has to do so anew.
        internal static event Action Dropped;

        // An Editor may keep them from one play to the next.
        internal static void Begin()
        {
            CloseAll();
            (MostPages, Budget) = (UsualPages, UsualBudget);
        }

        // Work for faces, counted once however deep it goes.
        internal readonly struct Work : IDisposable
        {
            private readonly bool _whole;

            private Work(bool whole)
            {
                _whole = whole;
            }

            internal static Work Begin()
            {
                Spent();
                var whole = _began == null;
                if (whole)
                {
                    Cost.Begin();
                    _began = Stopwatch.GetTimestamp();
                }
                return new Work(whole);
            }

            public void Dispose()
            {
                if (_whole)
                {
                    _spent += Stopwatch.GetTimestamp() - _began.Value;
                    _began = null;
                    Cost.End();
                }
            }
        }

        // As soon as its look and size are known, so that it is worked out beside everything else before it has to be drawn. A folded
        // panel has no size yet, but one that is stretched has the same picture in every size, and for others one of their kind is
        // enough. False if this frame has no time left for it.
        internal static bool Prepare(Album album, FaceKind kind, FaceTone? tone, Color face, Color rim, Vector2 size, Vector4 corners, float scale)
        {
            if (Spent() >= Budget)
            {
                return false;
            }
            using var _ = Work.Begin();
            if (size.x > 0 && size.y > 0)
            {
                Find(album, kind, tone, face, rim, new Layout(kind, size, corners, scale), corners, scale);
            }
            else if (IsPlain(kind))
            {
                Find(album, kind, tone, face, rim, new Layout(kind, corners, scale), corners, scale);
            }
            else if (!InReach(album).Any(each => IsAlike(each, kind, tone, scale)))
            {
                var side = Mathf.Max(StandIn, 2 * Mathf.Max(Mathf.Max(corners.x, corners.y), Mathf.Max(corners.z, corners.w)));
                Find(album, kind, tone, face, rim, new Layout(kind, side * Vector2.one, corners, scale), corners, scale);
            }
            return true;
        }

        internal static bool Has(Album album, FaceKind kind, FaceTone? tone, float scale)
        {
            return InReach(album).Any(each => each.Loose == null && IsAlike(each, kind, tone, scale));
        }

        // One that can stand in is still being painted, and goes first from now on.
        private static bool IsComing(Album album, FaceKind kind, FaceTone? tone, float scale)
        {
            var coming = InReach(album).FirstOrDefault(each => each.Loose != null && IsAlike(each, kind, tone, scale));
            if (coming != null)
            {
                coming.Wanted = true;
            }
            return coming != null;
        }

        // The entire mark is lit once. Its two resolutions are independent of zoom and distance.
        internal static Picture Mark(Album album, FaceKind kind, Color face, bool map)
        {
            if (Spent() >= Budget)
            {
                return null;
            }
            using var _ = Work.Begin();
            var scale = map ? 1 : 3;
            var size = 2 * (kind.Round > 0 ? kind.Round : FaceRows.CornerRadius + 3);
            var corners = Vector4.one * (size / 2);
            var layout = new Layout(kind, size * Vector2.one, corners, scale);
            var picture = Find(album, kind, null, face, default, layout, corners, scale);
            picture.Wanted = true;
            return picture;
        }

        private static bool IsAlike(Picture picture, FaceKind kind, FaceTone? tone, float scale)
        {
            return picture.Kind == kind && picture.Tone == tone?.Name && picture.Scale == scale;
        }

        // Size and corners in points, and how many pixels a point has. While the element itself is stretched, the same picture is laid
        // out for the size that is seen, so nothing new is worked out on the way. False while it is still on its way, and the nearest
        // one there is stands in for it. Null if there is none, and the face has to show its plain colour: flat says for how many
        // frames it already has. Refused if its scene has no room for it, so that asking again is of no use until pictures are dropped.
        // Only a plain kind can have a shape of its own, which is laid out of its one picture for all sizes.
        internal static bool? Draw(MeshGenerationContext context, Album album, FaceKind kind, FaceTone? tone, Color face, Color rim, Vector2 size, Vector4 corners,
            float scale, Vector2 stretch, FaceShape? shape, int flat, out bool refused)
        {
            using var _ = Work.Begin();
            var opens = album.Opens;
            var layout = shape == null ? new Layout(kind, size, corners, scale) : new Layout(kind, corners, scale);
            var own = Seek(album, Key(kind, tone, face, rim, layout, corners, scale));
            var there = own is { Loose: null };
            var near = there ? null : Nearest(album, kind, tone, face, layout, corners, scale);
            refused = false;
            if (!there)
            {
                // Nothing moves yet while a scene opens, so only then a job is waited for.
                var now = near == null && opens;
                if (own == null && (now || flat > 0 || Spent() < Budget))
                {
                    own = Find(album, kind, tone, face, rim, layout, corners, scale);
                    refused = own == null && (near != null || !IsComing(album, kind, tone, scale));
                }
                if (own != null && near == null)
                {
                    own.Wanted = true;
                    // With another in its place it goes to its page when the next frame begins, and not beside all that is drawn in this one.
                    if (now || own.Work.IsCompleted && (flat >= MostFlat || Spent() < Budget))
                    {
                        Finish(own);
                        there = true;
                    }
                }
            }
            var seen = there ? own : near;
            if (seen == null)
            {
                if (refused)
                {
                    album.TellFull();
                }
                return null;
            }
            if (shape is { } other)
            {
                Lay(context, seen, other, size, corners.x, scale);
            }
            else
            {
                Lay(context, seen, layout, scale, stretch);
            }
            return there;
        }

        private static double Spent()
        {
            if (_frame != Time.frameCount)
            {
                (_frame, _spent) = (Time.frameCount, 0);
            }
            return (_spent + (_began is { } began ? Stopwatch.GetTimestamp() - began : 0)) * 1000.0 / Stopwatch.Frequency;
        }

        // Its own colour first, or that of the same light, as of a button that the mouse has just reached.
        private static Picture Nearest(Album album, FaceKind kind, FaceTone? tone, Color face, in Layout wanted, Vector4 corners, float scale)
        {
            Picture best = null;
            var least = float.PositiveInfinity;
            foreach (var each in InReach(album))
            {
                if (each.Loose != null || !IsAlike(each, kind, tone, scale))
                {
                    continue;
                }
                var apart = (each.Face == face ? 0 : 1e6f) + 100 * (each.Corners - corners).magnitude + (each.Layout.Held - wanted.Held).magnitude;
                if (apart < least)
                {
                    (best, least) = (each, apart);
                }
            }
            return best;
        }

        // One piece of a face, from the given place on it, over what the face carries. Null without a picture, false for one that stands in.
        internal static bool? Cover(MeshGenerationContext context, Album album, FaceKind kind, FaceTone? tone, Color face, Color rim, Vector2 size, Vector4 corners,
            float scale, Vector2 place, in FadeStrip strip)
        {
            using var _ = Work.Begin();
            var layout = new Layout(kind, size, corners, scale);
            var picture = Seek(album, Key(kind, tone, face, rim, layout, corners, scale));
            var there = picture is { Loose: null };
            picture = there ? picture : Nearest(album, kind, tone, face, layout, corners, scale);
            if (picture == null)
            {
                return null;
            }
            using var mesh = Meshing.Auto();
            Cut(picture, layout, Vector2.one);
            strip.Lay(context, picture.Page, new Rect(-place, new Vector2(layout.Wide, layout.High) / scale), Along(ToX, FromX, place.x, picture.At.x),
                Along(ToY, FromY, place.y, picture.At.y), Color.white);
            return there;

            Cuts Along(float[] to, float[] from, float start, float at)
            {
                return new Cuts(new Vector4(to[0], to[1], to[2], to[3]) / scale - start * Vector4.one,
                    (new Vector4(from[0], from[1], from[2], from[3]) + at * Vector4.one) / picture.Page.width);
            }
        }

        // What is kept at the edges, and between which places the picture is cut, on the face and in the picture.
        private static (int Across, int Down) Cut(Picture picture, in Layout wanted, Vector2 stretch)
        {
            var (room, held, across, down) = (picture.Room, picture.Layout.Held, picture.Layout.Across, picture.Layout.Down);
            if (stretch != Vector2.one || held != wanted.Held)
            {
                // The rim keeps its width, as far as there is a middle to give way.
                across = Mathf.Clamp(picture.Layout.Keep, 0, held.x / 2 - 1);
                down = Mathf.Clamp(picture.Layout.Keep, 0, held.y / 2 - 1);
            }
            Cut(ToX, room.Left, across, wanted.Wide, room.Right, stretch.x);
            Cut(ToY, room.Top, down, wanted.High, room.Bottom, stretch.y);
            Cut(FromX, 0, room.Left + across, room.Left + held.x - across, picture.At.width);
            Cut(FromY, 0, room.Top + down, room.Top + held.y - down, picture.At.height);
            return (across, down);
        }

        private static void Lay(MeshGenerationContext context, Picture picture, in Layout wanted, float scale, Vector2 stretch)
        {
            using var _ = Meshing.Auto();
            var (across, down) = Cut(picture, wanted, stretch);
            var (columnStep, rowStep) = (across > 0 ? 1 : 3, down > 0 ? 1 : 3);
            float page = picture.Page.width;
            for (var row = 0; row < 3; row += rowStep)
            {
                for (var column = 0; column < 3; column += columnStep)
                {
                    var to = Rect.MinMaxRect(ToX[column], ToY[row], ToX[column + columnStep], ToY[row + rowStep]);
                    var from = Rect.MinMaxRect(picture.At.x + FromX[column], picture.At.y + FromY[row], picture.At.x + FromX[column + columnStep],
                        picture.At.y + FromY[row + rowStep]);
                    Stamp(context, picture.Page, new Rect(to.position / scale, to.size / scale), new Rect(from.position / page, from.size / page), Color.white);
                }
            }
        }

        // The part to take is in shares of the picture from its upper left.
        internal static void Stamp(MeshGenerationContext context, Texture picture, Rect to, Rect from, Color tint)
        {
            var mesh = context.Allocate(4, 6, picture);
            Add(mesh, to.xMin, to.yMin, from.xMin, from.yMin, tint);
            Add(mesh, to.xMax, to.yMin, from.xMax, from.yMin, tint);
            Add(mesh, to.xMax, to.yMax, from.xMax, from.yMax, tint);
            Add(mesh, to.xMin, to.yMax, from.xMin, from.yMax, tint);
            mesh.SetNextIndex(0);
            mesh.SetNextIndex(1);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(2);
            mesh.SetNextIndex(3);
            mesh.SetNextIndex(0);
        }

        // One cell between two rows of points, from its left ones on. Clockwise as the panel draws it.
        internal static void Cell(MeshWriteData mesh, int upper, int lower)
        {
            mesh.SetNextIndex((ushort)upper);
            mesh.SetNextIndex((ushort)(upper + 1));
            mesh.SetNextIndex((ushort)(lower + 1));
            mesh.SetNextIndex((ushort)(lower + 1));
            mesh.SetNextIndex((ushort)lower);
            mesh.SetNextIndex((ushort)upper);
        }

        private static void Add(MeshWriteData mesh, float x, float y, float u, float v, Color tint)
        {
            mesh.SetNextVertex(new Vertex { position = new Vector3(x, y, Vertex.nearZ), tint = tint, uv = new Vector2(u, 1 - v) });
        }

        // In the element's own pixels, which are as much larger or smaller on the screen as it is stretched.
        private static void Cut(float[] cuts, int before, int kept, int size, int after, float stretch)
        {
            var seen = size * stretch;
            var rim = Mathf.Min(kept, seen / 2 - 1);
            Cut(cuts, -before / stretch, rim / stretch, (seen - rim) / stretch, (seen + after) / stretch);
        }

        private static void Cut(float[] cuts, float first, float second, float third, float last)
        {
            (cuts[0], cuts[1], cuts[2], cuts[3]) = (first, second, third, last);
        }

        private static bool IsPlain(FaceKind kind) => kind.Broad <= 0 && kind.Shade == FaceShade.None;

        private static FaceKey Key(FaceKind kind, FaceTone? tone, Color face, Color rim, in Layout layout, Vector4 corners, float scale)
        {
            return (kind, tone?.Name, face, Ring(kind, rim), layout.Held, corners, scale);
        }

        // Only a ring has the colour of the element's edge. Another edge is the frame of the keys.
        private static Color Ring(FaceKind kind, Color rim)
        {
            foreach (var layer in kind.Layers)
            {
                if (layer.Colour == LightColour.Rim)
                {
                    return rim;
                }
            }
            return default;
        }

        // Its own, and those of the scenes that it lies over: they stay for as long as it does, and need not be painted twice.
        private static Picture Seek(Album album, in FaceKey key)
        {
            foreach (var each in Albums)
            {
                if (each.Known.TryGetValue(key, out var picture))
                {
                    return picture;
                }
                if (each == album)
                {
                    break;
                }
            }
            return null;
        }

        // Null while its scene has no room for one more.
        private static Picture Find(Album album, FaceKind kind, FaceTone? tone, Color face, Color rim, in Layout layout, Vector4 corners, float scale)
        {
            var key = Key(kind, tone, face, rim, layout, corners, scale);
            var picture = Seek(album, key);
            if (picture == null)
            {
                var paint = new FacePaint(kind, tone, face, Ring(kind, rim), (Vector2)layout.Held / scale, 1 / scale);
                picture = Begin(album, paint, !IsPlain(kind), layout.Held, corners * scale, scale);
                if (picture != null)
                {
                    (picture.Layout, picture.Kind, picture.Tone, picture.Face, picture.Corners, picture.Scale) = (layout, kind, tone?.Name, face, corners, scale);
                    album.Known.Add(key, picture);
                }
            }
            return picture;
        }

        private static Picture Begin(Album album, in FacePaint paint, bool grain, Vector2Int size, Vector4 corners, float scale)
        {
            using var _ = Painting.Auto();
            var room = new RectOffsets(paint, scale);
            var whole = new Vector2Int(room.Left + size.x + room.Right, room.Top + size.y + room.Bottom);
            RenderTexture page = null;
            var at = new RectInt(Vector2Int.zero, whole);
            if (!paint.Corner && !(paint.Round > 0) && !album.TryPlace(whole.x, whole.y, out page, out at))
            {
                return null;
            }
            var loose = new Texture2D(whole.x, whole.y, TextureFormat.RGBA32, false, false, true) { hideFlags = HideFlags.HideAndDontSave };
            var rows = new FaceRows(loose.GetPixelData<uint>(0), paint, grain, whole, new Vector2Int(room.Left, room.Top), size, corners, scale);
            var picture = new Picture { Album = album, Page = page, At = at, Room = room, Loose = loose, Work = rows.ScheduleParallel(whole.y, 8, default) };
            JobHandle.ScheduleBatchedJobs();
            album.Waiting.Add(picture);
            return picture;
        }

        private static void Finish(Picture picture)
        {
            using var _ = Moving.Auto();
            picture.Work.Complete();
            if (picture.Page is null)
            {
                picture.Loose.wrapMode = TextureWrapMode.Clamp;
                picture.Loose.Apply(false, true);
                picture.Single = picture.Loose;
            }
            else
            {
                picture.Loose.Apply(false, false);
                var at = picture.At;
                Graphics.CopyTexture(picture.Loose, 0, 0, 0, 0, at.width, at.height, picture.Page, 0, 0, at.x, picture.Page.height - at.y - at.height);
                Object.DestroyImmediate(picture.Loose);
            }
            picture.Loose = null;
            picture.Album.Waiting.Remove(picture);
        }
    }
}
