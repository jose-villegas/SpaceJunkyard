using System;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Flight
{
    // The four corners of clay around the target, and the dot in the middle of an empty berth. What is solid and in front covers
    // them pixel by pixel, but not the target itself: they frame it. The one exception is in Depth.
    internal sealed class TargetCorners : IDisposable
    {
        // The corners stand apart from here on, in points from the middle.
        private const float Largest = 17.5f;
        // After the paths and the ring.
        private const int Order = 7;
        private const string CornersName = "Target corners";
        private const string DotName = "Target berth";
        private const int Pieces = 4;
        // Of the square. It holds the corners around the largest ship, which only the shader moves out there.
        private const float Room = 40;
        // Two triangles over the four points of a piece.
        private static readonly int[] Piece = { 0, 1, 2, 2, 1, 3 };

        private readonly Mesh _shape = Shape();
        private readonly SpaceMark _corners, _dot;
        // How far the corners stand out beyond their place in the whole mark, as if the rolls had their usual size.
        private float _out;
        // How much of the way they have made room for a ship in front.
        private float _back;

        // How much of the way they have opened around the ship.
        internal float Open { get; private set; }

        internal TargetCorners(VisualElement owner, Transform camera, Material material)
        {
            _corners = new SpaceMark(CornersName, owner, camera, material, Order, _shape, picture: OrbitMarks.TargetMark.Picture);
            _dot = new SpaceMark(DotName, owner, camera, material, Order);
        }

        public void Dispose()
        {
            _corners.Dispose();
            _dot.Dispose();
            Object.Destroy(_shape);
        }

        internal void Hide()
        {
            _corners.Hide();
            _dot.Hide();
        }

        // Both return whether they are still on the way there.
        internal bool OpenUp(bool arrived, float seconds, bool snap)
        {
            Open = Ease(Open, arrived, seconds, snap);
            return Open != (arrived ? 1 : 0);
        }

        internal bool MakeRoom(bool ship, float seconds, bool snap)
        {
            _back = Ease(_back, ship, seconds, snap);
            return _back != (ship ? 1 : 0);
        }

        private static float Ease(float share, bool there, float seconds, bool snap)
        {
            return Mathf.MoveTowards(share, there ? 1 : 0, snap || UiMotion.Reduced ? 1 : LabelPresence.Frame(seconds) / UiMotion.Middle);
        }

        internal float Depth(float middle, float reach, float hull) => Depth(middle, reach, hull, _back);

        // As near as the front of the target, whose debris or station reaches this far. Only for a ship that is seen flying in before
        // them do they go back, as far as behind its hull, so that it covers them. Until they meet, the front of the target can too.
        internal static float Depth(float middle, float reach, float hull, float back)
        {
            return middle - Mathf.Lerp(reach, Mathf.Clamp(middle - hull, 0, reach), back);
        }

        // The place and the radius are those of the target. Drawn at another depth, they look the same.
        internal void Show(Vector3 place, float depth, float focal, float radius, bool berth, float growth,
            OrbitColors colors, float opacity)
        {
            var at = place * (depth / place.z);
            var scale = Mathf.Min(radius, Largest) / FaceRows.CornerRadius;
            _out = radius / scale - FaceRows.CornerRadius;
            _corners.Show(at, Quaternion.identity, depth / focal * scale, growth, colors.BeadTip, opacity);
            Spread(growth);
            if (berth && Open < 1)
            {
                _dot.Show(at, Quaternion.identity, depth / focal, 1, colors.Target, opacity * (1 - Open));
            }
            else
            {
                _dot.Hide();
            }
        }

        internal void Grow(float growth)
        {
            _corners.Grow(growth);
            Spread(growth);
        }

        // At the berth leave the gap around the ship alone. Only the rolls give way.
        private void Spread(float growth)
        {
            var still = Open * FaceRows.CornerRadius;
            _corners.Spread((_out + still) / growth - still);
        }

        // A square in four pieces. Their normals are the ways out from its middle.
        internal static Mesh Shape()
        {
            var points = new Vector3[Pieces * Pieces];
            var normals = new Vector3[points.Length];
            var places = new Vector2[points.Length];
            var triangles = new int[Pieces * Piece.Length];
            for (var i = 0; i < Pieces; i++)
            {
                var side = OrbitMarks.TargetMark.Side(i);
                for (var j = 0; j < Pieces; j++)
                {
                    var corner = Pieces * i + j;
                    points[corner] = side * new Vector2(j & 1, j >> 1) / 2;
                    normals[corner] = side;
                    places[corner] = (Vector2)points[corner] + Vector2.one / 2;
                }
                for (var j = 0; j < Piece.Length; j++)
                {
                    triangles[Piece.Length * i + j] = Pieces * i + Piece[j];
                }
            }
            var mesh = new Mesh { name = "Corners of the target", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.uv = places;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(Room, Room));
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
