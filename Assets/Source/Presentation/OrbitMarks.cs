using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Marks are centred on the physical points even where the labels have had to move aside.
    internal static class OrbitMarks
    {
        internal sealed class TargetMark : IDisposable
        {
            private readonly VisualElement _owner;
            private readonly bool _map;
            private FacePictures.Picture _picture;
            private IVisualElementScheduledItem _again;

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
                float clearance, bool joined, bool berth)
            {
                using var _ = FacePictures.Work.Begin();
                var scale = (_map ? 5 : Math.Min(radius, 17.5f)) / FaceRows.CornerRadius;
                var reach = clearance + FaceRows.CornerArm * scale;
                var ready = Ready(colors.BeadTip);
                var room = Vector2.Distance(center, ship);
                if (ready && !joined && room > 1.415f * radius + reach)
                {
                    Place(context, Vector2.zero, center, scale);
                }
                else
                {
                    Separate(context, colors, center, radius, ship, joined ? 0 : reach, scale, ready);
                }
                if (berth && !joined && room > clearance + 3)
                {
                    Dot(context.painter2D, center, _map ? 1.4f : 2.2f, colors.Target);
                }
            }

            private void Separate(MeshGenerationContext context, OrbitColors colors, Vector2 center, float radius,
                Vector2 ship, float reach, float scale, bool ready)
            {
                for (var i = 0; i < 4; i++)
                {
                    var side = new Vector2((i & 1) == 0 ? 1 : -1, i < 2 ? 1 : -1);
                    var corner = center + side * radius;
                    if ((corner - ship).sqrMagnitude < reach * reach)
                    {
                        continue;
                    }
                    if (ready)
                    {
                        Place(context, side, corner, scale);
                    }
                    else
                    {
                        Plain(context.painter2D, colors, side, corner, scale);
                    }
                }
            }

            private bool Ready(Color face)
            {
                if (_picture == null || _picture.Face != face || _picture.Single == null && _picture.Loose == null)
                {
                    if (ClayFace.Skin?.Find("corner") is not { } kind || ClayFaces.AlbumOf(_owner) is not { } album)
                    {
                        return false;
                    }
                    _picture = FacePictures.Corners(album, kind, face, _map);
                }
                if (_picture?.Single != null)
                {
                    return true;
                }
                _again ??= _owner.schedule.Execute(_owner.MarkDirtyRepaint);
                _again.ExecuteLater(0);
                return false;
            }

            // Take the quadrant as painted. Even when the mark opens around a ship the light stays at the upper left.
            private void Place(MeshGenerationContext context, Vector2 side, Vector2 corner, float scale)
            {
                var size = (Vector2)_picture.At.size;
                var middle = new Vector2(_picture.Room.Left, _picture.Room.Top) + (Vector2)_picture.Layout.Held / 2;
                var start = new Vector2(side.x > 0 ? middle.x : 0, side.y > 0 ? middle.y : 0);
                var end = new Vector2(side.x < 0 ? middle.x : size.x, side.y < 0 ? middle.y : size.y);
                var step = scale / _picture.Scale;
                var at = corner - side * (FaceRows.CornerRadius * scale) + (start - middle) * step;
                FacePictures.Stamp(context, _picture.Single, new Rect(at, (end - start) * step),
                    new Rect(start / size, (end - start) / size), Color.white);
            }

            private static void Plain(Painter2D pen, OrbitColors colors, Vector2 side, Vector2 corner, float scale)
            {
                var arm = side * (FaceRows.CornerArm * scale);
                var end = corner - new Vector2(0, arm.y);
                pen.lineCap = LineCap.Round;
                for (var pass = 0; pass < 2; pass++)
                {
                    pen.strokeColor = pass == 0 ? colors.BeadShadow : colors.BeadTip;
                    pen.lineWidth = 2 * FaceRows.CornerWidth * scale + (pass == 0 ? 2 : 0);
                    pen.BeginPath();
                    pen.MoveTo(corner - new Vector2(arm.x, 0));
                    pen.ArcTo(corner, end, FaceRows.CornerBend * scale);
                    pen.LineTo(end);
                    pen.Stroke();
                }
            }
        }

        internal static void Pointer(Painter2D pen, OrbitColors colors, LabelPointer pointer)
        {
            var at = new Vector2(pointer.Point.X, pointer.Point.Y);
            var forward = new Vector2(pointer.Direction.X, pointer.Direction.Y);
            var across = new Vector2(-forward.y, forward.x);
            Line(pen, colors, 2.5f, at - forward * 3 - across * 7, at - forward * 3 + across * 7,
                at + forward * 5, pointer.Slashed ? at : null);
        }

        internal static void Direction(Painter2D pen, OrbitColors colors, Vector2 at, Vector2 forward, bool bar, float size)
        {
            var across = new Vector2(-forward.y, forward.x) * size;
            var back = bar ? at : at - forward * size;
            Line(pen, colors, size * 0.42f, back + across, back - across, bar ? null : at);
        }

        internal static void Dot(Painter2D pen, Vector2 center, float radius, Color color)
        {
            pen.fillColor = color;
            pen.BeginPath();
            pen.Arc(center, radius, 0, 360);
            pen.Fill();
        }

        internal static void Ring(Painter2D pen, OrbitColors colors, Vector2 center)
        {
            Dot(pen, center, 4, colors.Rim);
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = pass == 0 ? colors.Rim : colors.Target;
                pen.lineWidth = pass == 0 ? 3.5f : 1.5f;
                pen.BeginPath();
                pen.Arc(center, 4, 0, 360);
                pen.Stroke();
            }
        }

        // Painter2D can retain the first width at the caps and join when a path is stroked twice.
        private static void Line(Painter2D pen, OrbitColors colors, float width, Vector2 start, Vector2 end,
            Vector2? bend, Vector2? slash = null)
        {
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            for (var pass = 0; pass < 2; pass++)
            {
                pen.strokeColor = pass == 0 ? colors.Rim : colors.Target;
                pen.lineWidth = pass == 0 ? width + 2 : width;
                pen.BeginPath();
                pen.MoveTo(start);
                if (bend.HasValue)
                {
                    pen.LineTo(bend.Value);
                }
                pen.LineTo(end);
                if (slash.HasValue)
                {
                    pen.MoveTo(slash.Value + new Vector2(-7, 9));
                    pen.LineTo(slash.Value + new Vector2(7, -9));
                }
                pen.Stroke();
            }
        }
    }
}
