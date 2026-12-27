using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation
{
    // Face, light and shadow of a surface as one picture, worked out once for each look and size and kept side by side on large
    // pages. Where a face is plain, only its corners are kept and the rest is stretched.
    internal static class FacePictures
    {
        private const int PageSize = 2048;
        // Clear pixels between two pictures.
        private const int Gap = 2;
        // How far a face reaches into the one it is joined to, in points.
        private const float JoinedRoom = 6;

        private readonly struct Picture
        {
            internal readonly Texture2D Page;
            internal readonly RectInt At;
            // Room for the shadow around the face.
            internal readonly RectOffsets Room;

            internal Picture(Texture2D page, RectInt at, RectOffsets room)
            {
                (Page, At, Room) = (page, at, room);
            }
        }

        private readonly struct RectOffsets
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

        private static readonly Dictionary<(FaceKind, string, Color, Color, Vector2Int, Vector4, float), Picture> Known = new();
        private static readonly List<Texture2D> Pages = new();
        private static readonly float[] ToX = new float[4], ToY = new float[4], FromX = new float[4], FromY = new float[4];
        private static int _x, _y, _high;

        internal static int Count => Known.Count;
        internal static int CountOf(Color face) => Known.Keys.Count(key => key.Item3 == face);
        internal static int PageCount => Pages.Count;

        // An Editor may keep them from one play to the next.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void Forget()
        {
            foreach (var page in Pages)
            {
                if (page != null)
                {
                    Object.DestroyImmediate(page);
                }
            }
            Pages.Clear();
            Known.Clear();
        }

        // Size and corners in points, and how many pixels a point has. While the element itself is stretched, the same picture is laid
        // out for the size that is seen, so nothing new is worked out on the way.
        internal static void Draw(MeshGenerationContext context, FaceKind kind, FaceTone? tone, Color face, Color rim, Vector2 size, Vector4 corners, float scale,
            Vector2 stretch)
        {
            var wide = Mathf.Max(1, Mathf.RoundToInt(size.x * scale));
            var high = Mathf.Max(1, Mathf.RoundToInt(size.y * scale));
            var plain = kind.Broad <= 0 && kind.Shade == FaceShade.None;
            var deepest = new FacePaint(kind, tone, face, rim, size, 1 / scale).Deepest();
            var keep = Mathf.CeilToInt(Mathf.Max(deepest, Mathf.Max(Mathf.Max(corners.x, corners.y), Mathf.Max(corners.z, corners.w))) * scale) + 1;
            // Zero: not stretched this way. The light of a roll is the same all along it, and a bar changes its length all the time.
            var across = (plain || kind.Roll) && wide > 2 * keep + 2 ? keep : 0;
            var down = plain && high > 2 * keep + 2 ? keep : 0;
            var held = new Vector2Int(across > 0 ? 2 * keep + 2 : wide, down > 0 ? 2 * keep + 2 : high);
            var key = (kind, tone?.Name, face, rim, held, corners, scale);
            if (!Known.TryGetValue(key, out var picture) || picture.Page == null)
            {
                picture = Bake(new FacePaint(kind, tone, face, rim, (Vector2)held / scale, 1 / scale), !plain, held, corners * scale, scale);
                Known[key] = picture;
            }
            var room = picture.Room;
            if (stretch != Vector2.one)
            {
                // The rim keeps its width, as far as there is a middle to give way.
                (across, down) = (Mathf.Min(keep, held.x / 2 - 1), Mathf.Min(keep, held.y / 2 - 1));
            }
            Cut(ToX, room.Left, across, wide, room.Right, stretch.x);
            Cut(ToY, room.Top, down, high, room.Bottom, stretch.y);
            Cut(FromX, 0, room.Left + across, room.Left + held.x - across, picture.At.width);
            Cut(FromY, 0, room.Top + down, room.Top + held.y - down, picture.At.height);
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

        private static Picture Bake(in FacePaint paint, bool broad, Vector2Int size, Vector4 corners, float scale)
        {
            var room = new RectOffsets(paint, scale);
            var (wide, high) = (room.Left + size.x + room.Right, room.Top + size.y + room.Bottom);
            var pixels = new NativeArray<Color32>(wide * high, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (var y = 0; y < high; y++)
            {
                for (var x = 0; x < wide; x++)
                {
                    // A texture begins at its lower edge.
                    pixels[(high - 1 - y) * wide + x] = Pixel(paint, broad, new Vector2(x - room.Left + 0.5f, y - room.Top + 0.5f), size, corners, scale);
                }
            }
            var loose = new Texture2D(wide, high, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            loose.SetPixelData(pixels, 0);
            loose.Apply(false, false);
            var (page, at) = Place(wide, high);
            Graphics.CopyTexture(loose, 0, 0, 0, 0, wide, high, page, 0, 0, at.x, page.height - at.y - high);
            Object.DestroyImmediate(loose);
            pixels.Dispose();
            return new Picture(page, at, room);
        }

        private static Color32 Pixel(in FacePaint paint, bool broad, Vector2 at, Vector2Int size, Vector4 corners, float scale)
        {
            var (distance, way) = Edge(at, size, corners);
            var rim = 1f;
            if (Joined(corners, at.x < size.x / 2f))
            {
                // Its light and shadow end softly where it goes on in the other piece.
                rim = Mathf.Clamp01((at.x < size.x / 2f ? at.x : size.x - at.x) / (JoinedRoom * scale));
            }
            // Colour times alpha, first the shadow and then the face over it.
            var sum = distance > -1 ? paint.Outside(Mathf.Max(0, distance / scale), way) : Color.clear;
            sum *= rim;
            var cover = Mathf.Clamp01(0.5f - distance);
            if (cover > 0)
            {
                var inside = paint.Inside(at / scale, Mathf.Max(0, -distance / scale), way);
                if (rim < 1)
                {
                    inside = Color.Lerp(paint.Inside(at / scale, size.magnitude, way), inside, rim);
                    cover = at.x < 0 || at.x > size.x ? 0 : cover;
                }
                if (cover >= 1)
                {
                    return broad ? Grain(inside, at) : inside;
                }
                var lit = inside.linear * cover;
                lit.a = cover;
                sum = lit + sum * (1 - cover);
            }
            if (sum.a <= 0.0001f)
            {
                return default;
            }
            var color = new Color(sum.r / sum.a, sum.g / sum.a, sum.b / sum.a).gamma;
            color.a = sum.a;
            return color;
        }

        // Less than one step of 255, so that long fades have no bands.
        private static Color Grain(Color color, Vector2 at)
        {
            var grain = (Mathf.Repeat(52.9829189f * Mathf.Repeat(0.06711056f * at.x + 0.00583715f * at.y, 1), 1) - 0.5f) / 255;
            return new Color(color.r + grain, color.g + grain, color.b + grain);
        }

        // A side with two square corners, opposite round ones, lies against something else, such as a tab on its panel. The clay
        // goes on there: no edge, no light and no shadow.
        private static bool Joined(Vector4 corners, bool left)
        {
            var (here, there) = left ? (corners.x + corners.w, corners.y + corners.z) : (corners.y + corners.z, corners.x + corners.w);
            return here <= 0 && there > 0;
        }

        // How far outside the edge a pixel lies, negative inside, and the direction straight out.
        private static (float Distance, Vector2 Way) Edge(Vector2 at, Vector2Int size, Vector4 corners)
        {
            var (isLeft, isTop) = (at.x < size.x / 2f, at.y < size.y / 2f);
            var radius = isTop ? isLeft ? corners.x : corners.y : isLeft ? corners.w : corners.z;
            var way = new Vector2(isLeft ? -1 : 1, isTop ? -1 : 1);
            // From the middle of the corner's circle, positive towards the corner.
            var from = new Vector2(isLeft ? radius - at.x : at.x - size.x + radius, isTop ? radius - at.y : at.y - size.y + radius);
            if (Joined(corners, isLeft))
            {
                from.x = float.NegativeInfinity;
            }
            if (from.x > 0 && from.y > 0)
            {
                var length = Mathf.Max(0.0001f, from.magnitude);
                return (length - radius, new Vector2(way.x * from.x, way.y * from.y) / length);
            }
            return from.x > from.y ? (from.x - radius, new Vector2(way.x, 0)) : (from.y - radius, new Vector2(0, way.y));
        }

        // Row by row, from the upper left of a page.
        private static (Texture2D Page, RectInt At) Place(int wide, int high)
        {
            var page = Pages.Count > 0 ? Pages[^1] : null;
            if (page != null && _x + wide > page.width)
            {
                (_x, _y, _high) = (0, _y + _high + Gap, 0);
            }
            if (page == null || wide > page.width || _y + high > page.height)
            {
                page = NewPage(Mathf.Max(PageSize, Mathf.NextPowerOfTwo(Mathf.Max(wide, high))));
                (_x, _y, _high) = (0, 0, 0);
            }
            var at = new RectInt(_x, _y, wide, high);
            _x += wide + Gap;
            _high = Mathf.Max(_high, high);
            return (page, at);
        }

        private static Texture2D NewPage(int size)
        {
            var page = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Clay faces", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
            };
            using (var clear = new NativeArray<Color32>(size * size, Allocator.Temp))
            {
                page.SetPixelData(clear, 0);
            }
            // Only the graphics chip keeps it.
            page.Apply(false, true);
            Pages.Add(page);
            return page;
        }
    }
}
