using System;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation
{
    // The four corners of clay around the target, and the dot in the middle of an empty berth. What is solid and in front covers
    // them pixel by pixel, but never the target itself: they frame it.
    internal sealed class TargetCorners : IDisposable
    {
        // The corners stand apart from here on, in points from the middle.
        private const float Largest = 17.5f;
        // After the paths and the ring.
        private const int Order = 7;
        private const string Picture = "corner";
        private const string CornersName = "Target corners";
        private const string DotName = "Target berth";
        private const int Pieces = 4;
        // Two triangles over the four points of a piece.
        private static readonly int[] Piece = { 0, 1, 2, 2, 1, 3 };

        private readonly Mesh _shape = Shape();
        private readonly SpaceMark _corners, _dot;
        // To the corners around a ship, as if the rolls had their usual size. Zero while the mark is whole.
        private float _open;

        internal TargetCorners(VisualElement owner, Transform camera, Material material)
        {
            _corners = new SpaceMark(CornersName, owner, camera, material, Order, _shape, Picture);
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

        // As near as the front of the target, whose debris or station reaches this far. A ship that is closer to it than that leaves
        // them only the room up to its hull. So it still covers them when it flies in before them.
        internal static float Depth(float middle, float reach, float room) => middle - Mathf.Clamp(room, 0, reach);

        // The place and the radius are those of the target. Drawn at another depth, they look the same.
        internal void Show(Vector3 place, float depth, float focal, float radius, bool joined, bool berth, float growth,
            OrbitColors colors, float opacity)
        {
            var at = place * (depth / place.z);
            var scale = Mathf.Min(radius, Largest) / FaceRows.CornerRadius;
            _open = joined ? radius / scale : 0;
            _corners.Show(at, Quaternion.identity, depth / focal * scale, growth, colors.BeadTip, opacity);
            Spread(growth);
            if (berth && !joined)
            {
                _dot.Show(at, Quaternion.identity, depth / focal, 1, colors.Target, opacity);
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
        private void Spread(float growth) => _corners.Spread(_open > 0 ? _open / growth - FaceRows.CornerRadius : 0);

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
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
