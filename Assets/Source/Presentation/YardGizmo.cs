using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    // Three arrows or three rings around the selected part. It shows and measures, and the yard moves the part.
    internal sealed class YardGizmo : IDisposable
    {
        // All sizes are in points of the panel, so the handles look the same at every zoom.
        private const float Gap = 30;
        private const float Tip = 112;
        private const float Radius = 92;
        private const float Edge = 14;
        // How far an arrow may point into the screen, and how far a ring has to face the viewer.
        private const float Deepest = 0.866f;
        private const float Flattest = 0.4f;
        // Segments of a ring, as drawn and as measured.
        private const int RingSteps = 72;

        internal static readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };

        // Fore and aft, up, sideways. They also differ in brightness.
        private static readonly Color[] Paints =
        {
            new(1, 0.4f, 0.33f), new(0.42f, 0.96f, 0.86f), new(0.74f, 0.58f, 1)
        };
        private static readonly int Paint = Shader.PropertyToID("_Color");

        private readonly Mesh _arrow;
        private readonly Mesh _ring;
        private readonly MeshFilter[] _shapes = new MeshFilter[3];
        private readonly MeshRenderer[] _handles = new MeshRenderer[3];
        private readonly Vector3[] _shown = new Vector3[3];
        private readonly MaterialPropertyBlock _look = new();
        private Transform _camera;
        private Vector2 _center;
        private bool _turning;
        private int _held = -1;
        // What the handles were last drawn for.
        private bool _drawnTurning;
        private int _drawnHeld = -2;
        private Vector2 _start;
        private Vector2 _last;
        private float _turned;

        internal GameObject Root { get; }
        internal bool Visible => Root.activeSelf;
        // World units for each point of the panel.
        internal float PerPoint { get; private set; }

        internal YardGizmo(Material clay)
        {
            _arrow = Revolve("Yard arrow", ArrowOutline(), 24);
            _ring = Revolve("Yard ring", Arc(Radius, 0, 5.5f, 0, 360, 14), RingSteps);
            Root = new GameObject("Yard handles");
            Root.SetActive(false);
            for (var i = 0; i < _handles.Length; i++)
            {
                var handle = new GameObject("Handle " + "XYZ"[i]);
                handle.transform.SetParent(Root.transform, false);
                _shapes[i] = handle.AddComponent<MeshFilter>();
                _handles[i] = handle.AddComponent<MeshRenderer>();
                _handles[i].sharedMaterial = clay;
                _handles[i].shadowCastingMode = ShadowCastingMode.Off;
                _handles[i].receiveShadows = false;
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_arrow);
            UnityEngine.Object.Destroy(_ring);
            UnityEngine.Object.Destroy(Root);
        }

        internal void Hide()
        {
            if (Visible)
            {
                Root.SetActive(false);
            }
        }

        // The bench is the free space between the panels. A part outside it still has its handles inside.
        internal void Show(Camera camera, Vector3 part, bool turning, Vector2 panel, Rect bench)
        {
            _camera = camera.transform;
            _turning = turning;
            PerPoint = 2 * camera.orthographicSize / panel.y;
            var view = camera.WorldToViewportPoint(part);
            var spot = new Vector2(view.x, 1 - view.y) * panel;
            var margin = (turning ? Radius : Tip) + Edge;
            _center = new Vector2(Keep(spot.x, bench.xMin, bench.xMax, margin), Keep(spot.y, bench.yMin, bench.yMax, margin));
            var shift = (_center - spot) * PerPoint;
            Root.transform.position = part + _camera.right * shift.x - _camera.up * shift.y;
            Root.transform.localScale = Vector3.one * PerPoint;
            var redraw = turning != _drawnTurning || _held != _drawnHeld;
            for (var i = 0; i < _handles.Length; i++)
            {
                var shown = turning ? Lean(Axes[i], Flattest, 1) : Lean(Axes[i] * Side(i), 0, Deepest);
                redraw |= shown != _shown[i];
                _shown[i] = shown;
            }
            if (redraw)
            {
                _drawnTurning = turning;
                _drawnHeld = _held;
                for (var i = 0; i < _handles.Length; i++)
                {
                    Draw(i);
                }
            }
            if (!Visible)
            {
                Root.SetActive(true);
            }
        }

        // The handle closest to a finger, or -1 if none is within reach.
        internal int Find(Vector2 position, float reach)
        {
            var found = -1;
            if (!Visible)
            {
                return found;
            }
            for (var i = 0; i < _handles.Length; i++)
            {
                var distance = Distance(i, position);
                if (distance <= reach)
                {
                    reach = distance;
                    found = i;
                }
            }
            return found;
        }

        internal void Hold(int axis, Vector2 position)
        {
            _held = axis;
            _start = _last = position;
            _turned = 0;
        }

        internal void Drop()
        {
            _held = -1;
        }

        // How far the held handle was pulled along its axis, in world units, or turned around it, in degrees.
        internal float Pull(Vector2 position)
        {
            if (_turning)
            {
                _turned += Mathf.DeltaAngle(AngleAt(_last), AngleAt(position));
                _last = position;
                return _turned;
            }
            var across = Across(Axes[_held]);
            var length = across.magnitude;
            return Vector2.Dot(position - _start, across / length) * PerPoint /
                Mathf.Max(length, Mathf.Sqrt(1 - Deepest * Deepest));
        }

        private void Draw(int axis)
        {
            // The others would only be in the way of the one in hand.
            _handles[axis].enabled = _held < 0 || _held == axis;
            _shapes[axis].sharedMesh = _turning ? _ring : _arrow;
            _handles[axis].transform.localRotation = Quaternion.FromToRotation(Vector3.up, _shown[axis]);
            _look.SetColor(Paint, _held == axis ? Color.Lerp(Paints[axis], Color.white, 0.35f) : Paints[axis]);
            _handles[axis].SetPropertyBlock(_look);
        }

        // Level arrows point towards the viewer, so they never lie on top of the one that points up.
        private float Side(int axis)
        {
            return axis != 1 && Vector3.Dot(Axes[axis], _camera.up) > 0 ? -1 : 1;
        }

        // Turns an axis just enough for its handle to be seen and dragged from here.
        private Vector3 Lean(Vector3 axis, float least, float most)
        {
            var depth = Vector3.Dot(axis, _camera.forward);
            var across = (axis - depth * _camera.forward).normalized;
            depth = Mathf.Clamp(Mathf.Abs(depth), least, most) * (depth < 0 ? -1 : 1);
            return across * Mathf.Sqrt(1 - depth * depth) + _camera.forward * depth;
        }

        private Vector2 Across(Vector3 direction)
        {
            return new Vector2(Vector3.Dot(direction, _camera.right), -Vector3.Dot(direction, _camera.up));
        }

        private float Distance(int axis, Vector2 position)
        {
            if (!_turning)
            {
                var along = Across(_shown[axis]);
                var share = Vector2.Dot(position - _center, along) / along.sqrMagnitude;
                return Vector2.Distance(position, _center + along * Mathf.Clamp(share, Gap, Tip));
            }
            RingSides(axis, out var u, out var v);
            var nearest = float.MaxValue;
            var last = _center + Radius * u;
            for (var i = 1; i <= RingSteps; i++)
            {
                var angle = i * 2 * Mathf.PI / RingSteps;
                var next = _center + Radius * (Mathf.Cos(angle) * u + Mathf.Sin(angle) * v);
                nearest = Mathf.Min(nearest, Apart(position, last, next));
                last = next;
            }
            return Mathf.Sqrt(nearest);
        }

        // Squared distance from a point to a segment.
        private static float Apart(Vector2 point, Vector2 from, Vector2 to)
        {
            var along = to - from;
            var share = Mathf.Clamp01(Vector2.Dot(point - from, along) / along.sqrMagnitude);
            return (point - from - along * share).sqrMagnitude;
        }

        // Where on the held ring the finger is, also when it strays inside or outside.
        private float AngleAt(Vector2 position)
        {
            RingSides(_held, out var u, out var v);
            var p = position - _center;
            var area = u.x * v.y - u.y * v.x;
            return Mathf.Atan2((u.x * p.y - u.y * p.x) / area, (p.x * v.y - p.y * v.x) / area) * Mathf.Rad2Deg;
        }

        // Two directions on the ring as seen on screen, the same as in its mesh, so the ring is taken where it is drawn.
        // A positive turn leads from the first to the second.
        private void RingSides(int axis, out Vector2 u, out Vector2 v)
        {
            var turn = Quaternion.FromToRotation(Vector3.up, _shown[axis]);
            u = Across(turn * Vector3.right);
            v = Across(turn * Vector3.back);
        }

        private static float Keep(float value, float from, float to, float margin)
        {
            return to - from < 2 * margin ? (from + to) / 2 : Mathf.Clamp(value, from + margin, to - margin);
        }

        // Points on an outline. The third value is the angle that the surface faces there.
        private static List<Vector3> Arc(float x, float y, float radius, float from, float to, int steps)
        {
            var points = new List<Vector3>();
            for (var i = 0; i <= steps; i++)
            {
                var angle = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                points.Add(new Vector3(x + radius * Mathf.Cos(angle), y + radius * Mathf.Sin(angle), angle));
            }
            return points;
        }

        // A thick shaft and a blunt cone with rounded corners.
        private static List<Vector3> ArrowOutline()
        {
            const float shaft = 6.5f;
            const float neck = 78;
            const float corner = 5;
            const float brim = 13;
            var slope = Mathf.Atan2(brim, Tip - neck - 2 * corner) * Mathf.Rad2Deg;
            var points = Arc(0, Gap + shaft, shaft, -90, 0, 6);
            points.Add(new Vector3(shaft, neck, 0));
            points.Add(new Vector3(shaft, neck, -Mathf.PI / 2));
            points.AddRange(Arc(brim, neck + corner, corner, -90, slope, 8));
            points.AddRange(Arc(0, Tip - corner, corner, slope, 90, 6));
            return points;
        }

        // Spins an outline around the Y axis.
        private static Mesh Revolve(string name, List<Vector3> outline, int segments)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            for (var i = 0; i <= segments; i++)
            {
                var spin = Quaternion.AngleAxis(360f * i / segments, Vector3.up);
                for (var j = 0; j < outline.Count; j++)
                {
                    var point = outline[j];
                    vertices.Add(spin * new Vector3(point.x, point.y, 0));
                    normals.Add(spin * new Vector3(Mathf.Cos(point.z), Mathf.Sin(point.z), 0));
                    if (i < segments && j < outline.Count - 1)
                    {
                        var a = i * outline.Count + j;
                        var b = a + outline.Count;
                        indices.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
                }
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
