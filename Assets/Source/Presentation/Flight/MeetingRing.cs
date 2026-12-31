using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Flight
{
    // Where the line of the clock ends: a roll of clay lying around the meeting point in the plane of the orbit. The orbits run through
    // it. Its far part is drawn before them and its near part after them, so the order decides who covers whom, whatever the depth
    // says once the ring has been raised.
    internal sealed class MeetingRing : IDisposable
    {
        // In points of the screen, at any distance: to the middle of the roll, half its width, and to the outer edge.
        internal const float Radius = 15;
        internal const float Roll = 1.7f;
        internal const float Edge = Radius + Roll;
        // Never flatter than 1 to 4.
        internal const float Least = 0.25f;
        // The lines of OrbitGuide lie between them.
        internal const int FarOrder = 0;
        internal const int NearOrder = 6;
        // The near part goes a little past the widest places, so that a line from the side ends under the roll. This is the sine of
        // the angle.
        private const float Cut = 0.3f;
        private const string FarName = "Rendezvous behind";
        private const string NearName = "Rendezvous";
        private const int Around = 56;
        private const int Across = 16;

        private readonly Mesh _farMesh = Part(false);
        private readonly Mesh _nearMesh = Part(true);
        private readonly SpaceMark _far, _near;

        internal MeetingRing(VisualElement owner, Transform camera, Material material)
        {
            _far = new SpaceMark(FarName, owner, camera, material, FarOrder, _farMesh, true);
            _near = new SpaceMark(NearName, owner, camera, material, NearOrder, _nearMesh, true);
        }

        public void Dispose()
        {
            _far.Dispose();
            _near.Dispose();
            Object.Destroy(_farMesh);
            Object.Destroy(_nearMesh);
        }

        internal void Hide()
        {
            _far.Hide();
            _near.Hide();
        }

        // Up is the way out of the plane of the orbit, seen from the camera like the place.
        internal void Show(Vector3 place, Vector3 up, float point, float growth, Color face, float opacity)
        {
            var turn = Turn(place, up);
            _far.Show(place, turn, point, growth, face, opacity);
            _near.Show(place, turn, point, growth, face, opacity);
        }

        internal void Grow(float growth)
        {
            _far.Grow(growth);
            _near.Grow(growth);
        }

        // Its upper side towards the camera, forward to its far side. In a low view the far side rises until the ring is open enough.
        internal static Quaternion Turn(Vector3 place, Vector3 up)
        {
            var seen = -place.normalized;
            var open = Vector3.Dot(up, seen);
            if (open < 0)
            {
                (up, open) = (-up, -open);
            }
            if (open < Least)
            {
                up = Least * seen + Mathf.Sqrt(1 - Least * Least) * (up - open * seen).normalized;
                open = Least;
            }
            var far = open * up - seen;
            // From straight above any side is as far away.
            return Quaternion.LookRotation(far.sqrMagnitude > 1e-6f ? far : Vector3.Cross(Vector3.right, up), up);
        }

        // One of the two parts, in points. Nothing writes depth, so its triangles come from far to near as a low view sees them.
        internal static Mesh Part(bool near)
        {
            var end = Mathf.Asin(Cut);
            var (from, to) = near ? (Mathf.PI - end, 2 * Mathf.PI + end) : (end, Mathf.PI - end);
            var steps = Mathf.CeilToInt(Around * (to - from) / (2 * Mathf.PI));
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            for (var i = 0; i <= steps; i++)
            {
                var along = Mathf.Lerp(from, to, (float)i / steps);
                var way = new Vector3(Mathf.Cos(along), 0, Mathf.Sin(along));
                for (var j = 0; j <= Across; j++)
                {
                    var around = 2 * Mathf.PI * j / Across;
                    var normal = Mathf.Cos(around) * way + Mathf.Sin(around) * Vector3.up;
                    normals.Add(normal);
                    points.Add(Radius * way + Roll * normal);
                }
            }
            var eye = new Vector3(0, Least, -Mathf.Sqrt(1 - Least * Least));
            var squares = new List<(float Near, int Corner)>();
            for (var i = 0; i < steps; i++)
            {
                for (var j = 0; j < Across; j++)
                {
                    var corner = i * (Across + 1) + j;
                    squares.Add((Vector3.Dot(points[corner] + points[corner + Across + 2], eye), corner));
                }
            }
            squares.Sort();
            var triangles = new List<int>();
            foreach (var (_, corner) in squares)
            {
                var next = corner + Across + 1;
                triangles.AddRange(new[] { corner, corner + 1, next, next, corner + 1, next + 1 });
            }
            var mesh = new Mesh { name = near ? "Near part of the ring" : "Far part of the ring", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
