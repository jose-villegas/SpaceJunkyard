using System;
using SpaceJunkyard.Presentation.Labels;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal readonly struct LabelBeat
    {
        internal readonly LabelSign Sign;
        internal readonly float Growth;
        internal readonly bool Still;

        internal LabelBeat(LabelSign sign, double elapsed, float press = 1)
        {
            Still = UiMotion.Reduced;
            Sign = Still || elapsed < LowBeat.Swing ? sign : LabelSign.None;
            Growth = Still ? 0 : press - 1 + 0.28f * LowBeat.Once(elapsed);
        }

        internal bool Same(LabelBeat other) => Sign == other.Sign && Growth == other.Growth && Still == other.Still;

        internal float Scale(LabelSign sign) => Sign == sign ? 1 + Growth : 1;

        internal float AtShip(double toCutoff) => toCutoff > 0 ? Scale(LabelSign.Flame) : 1;
    }

    // Marks are centred on the physical points even where the labels have had to move aside.
    internal static class OrbitMarks
    {
        // Whatever something solid covers, marks and lines alike, is a dark fill of its own colour that lets a little through. In
        // linear light this looks like 0.72 in the sRGB of a drawing.
        private const float CoveredLight = 0.3f;
        private const float CoveredStrength = 0.88f;
        private const float ArrowRim = 3.6f;
        private const float ArrowStroke = 1.5f;

        internal static Color CoveredTint => OrbitColors.Tint(CoveredStrength, CoveredLight);

        internal sealed class TargetMark : IDisposable
        {
            internal const int All = 0b1111;
            private const float MapCorner = 5;
            private const float LargestCorner = 17.5f;
            private const float MapDot = 1.4f;
            private const float FlightDot = 2.2f;
            private readonly VisualElement _owner;
            private readonly bool _map;
            private FacePictures.Picture _picture;
            private FacePictures.Picture _ghost;
            private IVisualElementScheduledItem _again;

            internal int Visible { get; private set; }

            internal TargetMark(VisualElement owner, bool map)
            {
                (_owner, _map) = (owner, map);
                FacePictures.Dropped += _owner.MarkDirtyRepaint;
            }

            public void Dispose()
            {
                FacePictures.Dropped -= _owner.MarkDirtyRepaint;
                _again?.Pause();
            }

            internal void Draw(MeshGenerationContext context, OrbitColors colors, Vector2 center, float radius, Vector2 ship,
                float clearance, bool joined, bool berth, float pulse, float full = 1, float presence = 1)
            {
                using var _ = FacePictures.Work.Begin();
                var size = LabelPresence.Size(presence, UiMotion.Reduced);
                var scale = (_map ? MapCorner : Math.Min(radius, LargestCorner)) * pulse * size / FaceRows.CornerRadius;
                // At the berth leave the gap around the ship alone. Only the rolls give way.
                if (!joined)
                {
                    radius *= pulse;
                }
                radius *= size;
                var reach = clearance + FaceRows.CornerArm * scale;
                var room = Vector2.Distance(center, ship);
                if (full < 1)
                {
                    Layer(ref _ghost, "corner-ghost", CoveredLight, CoveredStrength * (1 - full * full * full));
                }
                if (full > 0)
                {
                    Layer(ref _picture, "corner", 1, full);
                }
                if (berth && !joined && room > clearance + 3)
                {
                    var dot = colors.Target;
                    dot *= Color.Lerp(CoveredTint, OrbitColors.Tint(1), full);
                    dot.a *= presence;
                    Dot(context.painter2D, center, (_map ? MapDot : FlightDot) * size, dot);
                }

                void Layer(ref FacePictures.Picture picture, string kind, float light, float opacity)
                {
                    var tint = OrbitColors.Tint(opacity * presence, light);
                    var ready = Ready(ref picture, kind, colors.BeadTip);
                    if (ready && !joined && room > 1.415f * radius + reach)
                    {
                        Visible = All;
                        Place(context, picture, Vector2.zero, center, scale, tint);
                    }
                    else
                    {
                        Separate(context, colors, center, radius, ship, joined ? 0 : reach, scale, ready ? picture : null, tint);
                    }
                }
            }

            internal static Vector2 Side(int i) => new((i & 1) == 0 ? 1 : -1, i < 2 ? 1 : -1);

            private void Separate(MeshGenerationContext context, OrbitColors colors, Vector2 center, float radius,
                Vector2 ship, float reach, float scale, FacePictures.Picture picture, Color tint)
            {
                Visible = 0;
                for (var i = 0; i < 4; i++)
                {
                    var side = Side(i);
                    var corner = center + side * radius;
                    if ((corner - ship).sqrMagnitude < reach * reach)
                    {
                        continue;
                    }
                    Visible |= 1 << i;
                    if (picture != null)
                    {
                        Place(context, picture, side, corner, scale, tint);
                    }
                    else
                    {
                        Plain(context.painter2D, colors, side, corner, scale, tint);
                    }
                }
            }

            private bool Ready(ref FacePictures.Picture picture, string name, Color face)
            {
                if (Find(_owner, ref picture, name, face, _map))
                {
                    return true;
                }
                if (ClayFace.Skin == null)
                {
                    return false;
                }
                _again ??= _owner.schedule.Execute(_owner.MarkDirtyRepaint);
                _again.ExecuteLater(0);
                return false;
            }

            // Take the quadrant as painted. Even when the mark opens around a ship the light stays at the upper left.
            private static void Place(MeshGenerationContext context, FacePictures.Picture picture, Vector2 side,
                Vector2 corner, float scale, Color tint)
            {
                var size = (Vector2)picture.At.size;
                var middle = new Vector2(picture.Room.Left, picture.Room.Top) + (Vector2)picture.Layout.Held / 2;
                var start = new Vector2(side.x > 0 ? middle.x : 0, side.y > 0 ? middle.y : 0);
                var end = new Vector2(side.x < 0 ? middle.x : size.x, side.y < 0 ? middle.y : size.y);
                var step = scale / picture.Scale;
                var at = corner - side * (FaceRows.CornerRadius * scale) + (start - middle) * step;
                FacePictures.Stamp(context, picture.Single, new Rect(at, (end - start) * step),
                    new Rect(start / size, (end - start) / size), tint);
            }

            private static void Plain(Painter2D pen, OrbitColors colors, Vector2 side, Vector2 corner, float scale, Color tint)
            {
                var arm = side * (FaceRows.CornerArm * scale);
                var end = corner - new Vector2(0, arm.y);
                pen.lineCap = LineCap.Round;
                for (var pass = 0; pass < 2; pass++)
                {
                    pen.strokeColor = (pass == 0 ? colors.BeadShadow : colors.BeadTip) * tint;
                    pen.lineWidth = 2 * FaceRows.CornerWidth * scale + (pass == 0 ? 2 : 0);
                    pen.BeginPath();
                    pen.MoveTo(corner - new Vector2(arm.x, 0));
                    pen.ArcTo(corner, end, FaceRows.CornerBend * scale);
                    pen.LineTo(end);
                    pen.Stroke();
                }
            }
        }

        // False until it is painted. Then ask again.
        internal static bool Find(VisualElement owner, ref FacePictures.Picture picture, string name, Color face, bool map = false)
        {
            if ((picture == null || picture.Face != face || picture.Single == null && picture.Loose == null) &&
                ClayFace.Skin?.Find(name) is { } kind && ClayFaces.AlbumOf(owner) is { } album)
            {
                picture = FacePictures.Mark(album, kind, face, map);
            }
            return picture?.Single != null;
        }

        internal static void Pointer(Painter2D pen, OrbitColors colors, LabelPointer pointer, float presence = 1)
        {
            var size = LabelPresence.Size(presence, UiMotion.Reduced);
            var tint = OrbitColors.Tint(presence);
            var at = new Vector2(pointer.Point.X, pointer.Point.Y);
            var forward = new Vector2(pointer.Direction.X, pointer.Direction.Y) * size;
            var across = new Vector2(-forward.y, forward.x);
            var shoulder = at - forward * 2;
            var tail = at - forward * 9;
            pen.lineJoin = LineJoin.Round;
            for (var pass = 0; pass < 2; pass++)
            {
                pen.BeginPath();
                pen.MoveTo(at + forward * 10);
                pen.LineTo(shoulder + across * 8);
                pen.LineTo(shoulder + across * 2.4f);
                pen.LineTo(tail + across * 2.4f);
                pen.LineTo(tail - across * 2.4f);
                pen.LineTo(shoulder - across * 2.4f);
                pen.LineTo(shoulder - across * 8);
                pen.ClosePath();
                pen.lineWidth = (pass == 0 ? ArrowRim : ArrowStroke) * size;
                pen.strokeColor = (pass == 0 ? colors.Rim : colors.Target) * tint;
                if (pass == 1)
                {
                    pen.fillColor = colors.Target * tint;
                    pen.Fill();
                }
                pen.Stroke();
            }
        }

        internal static void Direction(Painter2D pen, OrbitColors colors, Vector2 at, Vector2 forward, bool bar, float size,
            bool covered = false)
        {
            var across = new Vector2(-forward.y, forward.x) * size;
            var back = bar ? at : at - forward * size;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = (pass == 0 ? colors.Rim : colors.Target) * (covered ? CoveredTint : OrbitColors.Tint(1));
                pen.lineWidth = size * 0.42f + (pass == 0 ? 2 : 0);
                pen.BeginPath();
                pen.MoveTo(back + across);
                if (!bar)
                {
                    pen.LineTo(at);
                }
                pen.LineTo(back - across);
                pen.Stroke();
            }
        }

        internal static void Dot(Painter2D pen, Vector2 center, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.Fill();
        }

        internal static void Ring(Painter2D pen, OrbitColors colors, Vector2 center, float scale = 1)
        {
            Dot(pen, center, 4 * scale, colors.Rim);
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = pass == 0 ? colors.Rim : colors.Target;
                pen.lineWidth = pass == 0 ? 3.5f : 1.5f;
                pen.BeginPath();
                pen.Arc(center, 4 * scale, 0, 360);
                pen.Stroke();
            }
        }
    }
}
