using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Yard.Checks;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // Three arrows or three rings around the selected part. It shows and measures, and the yard moves the part.
    internal sealed class YardGizmo : IDisposable
    {
        // All sizes are in points of the panel, so the handles look the same at every zoom. A small bench shrinks them.
        private const float Gap = 30;
        internal const float Tip = 112;
        private const float Radius = 92;
        private const float Edge = 14;
        private const float ArrowShaft = 6.5f;
        private const float ArrowNeck = 78;
        private const float ArrowHead = 18;
        private const float RingTube = 5.5f;
        private const float LabelRoom = 5;
        // However small the bench, a ring stays this big, in dp: about 18 mm across, wider than two fingertips.
        private const float LeastRadiusDp = 56;
        // How far an arrow may point into the screen, and how far a ring has to face the viewer.
        private const float Deepest = 0.866f;
        private const float Flattest = 0.4f;
        // Segments of a ring, as drawn and as measured.
        private const int RingSteps = 72;
        private const int AxesCount = 3;
        private const float FullTurn = 360;
        // The near half of a ring, and a little more where it meets the far half. Only that much can be taken.
        private const float NearHalf = 96;

        internal static readonly Vector3[] Axes = { Vector3.right, Vector3.up, Vector3.forward };

        // Fore and aft, up, sideways. They also differ in brightness.
        private static readonly Color[] Paints =
        {
            new(1, 0.4f, 0.33f), new(0.42f, 0.96f, 0.86f), new(0.74f, 0.58f, 1)
        };
        private static readonly Color Night = new(0.07f, 0.09f, 0.2f);
        private static readonly int Paint = Shader.PropertyToID("_Color");

        private readonly Mesh _arrow;
        private readonly Mesh _arch;
        private readonly Mesh _hoop;
        private readonly MeshFilter[] _shapes = new MeshFilter[3];
        private readonly MeshRenderer[] _handles = new MeshRenderer[3];
        private readonly MeshRenderer[] _backs = new MeshRenderer[3];
        private readonly Vector3[] _shown = new Vector3[3];
        private readonly List<LabelStroke> _labelStrokes = new(AxesCount * RingSteps);
        private readonly MaterialPropertyBlock _look = new();
        // Where the viewer is, as seen from the ship. The handles belong to the ship and turn with it.
        private Pose _eye;
        private Vector2 _center;
        private bool _turning;
        private int _held = -1;
        // What the handles were last drawn for.
        private bool _drawnTurning;
        private int _drawnHeld = -2;
        private Vector3 _drawnView;
        private Vector2 _start;
        private Vector2 _last;
        private float _turned;
        // How much of their usual size the handles have room for.
        private float _size = 1;
        private (Vector2 Center, Quaternion View, float Size, bool Turning, int Held) _labelView;

        internal readonly struct LabelStroke
        {
            internal readonly Vector2 From;
            internal readonly Vector2 To;
            internal readonly float Width;

            internal LabelStroke(Vector2 from, Vector2 to, float width)
            {
                (From, To, Width) = (from, to, width);
            }
        }

        internal GameObject Root { get; }
        internal bool Visible => Root.activeSelf;
        // World units for each point of the panel.
        internal float PerPoint { get; private set; }

        internal YardGizmo(Material clay, Transform ship)
        {
            _arrow = Revolve("Yard arrow", ArrowOutline(), 24);
            _arch = Arch("Yard ring", Radius, 5.5f, NearHalf, 14);
            _hoop = Revolve("Yard far ring", Arc(Radius, 0, 2.5f, 0, 360, 8), RingSteps);
            Root = new GameObject("Yard handles");
            Root.transform.SetParent(ship, false);
            Root.SetActive(false);
            for (var i = 0; i < _handles.Length; i++)
            {
                var handle = new GameObject("Handle " + "XYZ"[i]);
                handle.transform.SetParent(Root.transform, false);
                _shapes[i] = handle.AddComponent<MeshFilter>();
                _handles[i] = Paintable(handle, clay);
                // The far half of a ring, thin and dark, so the near half stands out as the one to take.
                var back = new GameObject("Far side");
                back.transform.SetParent(handle.transform, false);
                back.AddComponent<MeshFilter>().sharedMesh = _hoop;
                _backs[i] = Paintable(back, clay);
            }
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_arrow);
            UnityEngine.Object.Destroy(_arch);
            UnityEngine.Object.Destroy(_hoop);
            UnityEngine.Object.Destroy(Root);
        }

        internal void Hide()
        {
            if (Visible)
            {
                Root.SetActive(false);
            }
        }

        // The labels use the same projected handles as picking, including the thin far sides of rings.
        internal IReadOnlyList<LabelStroke> LabelStrokes()
        {
            if (!Visible)
            {
                return Array.Empty<LabelStroke>();
            }
            var view = (_center, _eye.rotation, _size, _turning, _held);
            if (!_labelView.Equals(view))
            {
                _labelView = view;
                _labelStrokes.Clear();
                for (var axis = 0; axis < _handles.Length; axis++)
                {
                    if (_held < 0 || _held == axis)
                    {
                        AddLabelStrokes(axis);
                    }
                }
            }
            return _labelStrokes;
        }

        private void AddLabelStrokes(int axis)
        {
            if (!_turning)
            {
                var way = Across(_shown[axis]) * _size;
                var neck = _center + way * ArrowNeck;
                _labelStrokes.Add(new LabelStroke(_center + way * Gap, neck, ArrowShaft * _size + LabelRoom));
                _labelStrokes.Add(new LabelStroke(neck, _center + way * Tip, ArrowHead * _size + LabelRoom));
                return;
            }
            RingSides(axis, out var u, out var v);
            var radius = Radius * _size;
            var width = RingTube * _size + LabelRoom;
            var last = _center + radius * u;
            for (var i = 1; i <= RingSteps; i++)
            {
                var next = _center + Spoke(u, v, Mathf.Lerp(0, FullTurn, (float)i / RingSteps)) * radius;
                _labelStrokes.Add(new LabelStroke(last, next, width));
                last = next;
            }
        }

        // The part shows at this spot. The bench is the free space between the panels. A part outside it still has its
        // handles inside. A bench too small for them shrinks them, but never below a size a finger can tell apart, given in
        // dp for each point.
        internal void Show(Pose eye, Vector3 part, Vector2 spot, float perPoint, bool turning, Rect bench, float dpPerPoint)
        {
            _eye = eye;
            _turning = turning;
            var reach = (turning ? Radius : Tip) + Edge;
            var least = dpPerPoint > 0 ? LeastRadiusDp / (Radius * dpPerPoint) : 0.5f;
            _size = Mathf.Clamp(Mathf.Min(bench.width, bench.height) / (2 * reach), Mathf.Min(least, 1), 1);
            PerPoint = perPoint;
            var margin = reach * _size;
            _center = new Vector2(Keep(spot.x, bench.xMin, bench.xMax, margin), Keep(spot.y, bench.yMin, bench.yMax, margin));
            var shift = (_center - spot) * PerPoint;
            Root.transform.localPosition = part + _eye.right * shift.x - _eye.up * shift.y;
            Root.transform.localScale = Vector3.one * (PerPoint * _size);
            var redraw = turning != _drawnTurning || _held != _drawnHeld || _eye.forward != _drawnView;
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
                _drawnView = _eye.forward;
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

        // More than one handle is within reach, as where two rings cross.
        internal bool Crowded(Vector2 position, float reach)
        {
            var count = 0;
            for (var i = 0; i < _handles.Length; i++)
            {
                if (Visible && Distance(i, position) <= reach)
                {
                    count++;
                }
            }
            return count > 1;
        }

        // Of the handles within reach of where a drag began, the one the finger has kept to since. Where two rings cross
        // almost the same way, they part only a little further on.
        internal int Steer(Vector2 from, Vector2 to, float reach)
        {
            var found = -1;
            var best = float.MaxValue;
            for (var i = 0; i < _handles.Length; i++)
            {
                var apart = Distance(i, to);
                if (Distance(i, from) <= reach && apart < best)
                {
                    best = apart;
                    found = i;
                }
            }
            return found;
        }

        // The handle in hand lights up and the others go, so a wrong one shows before it moves anything.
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
            // The arrow as drawn also tells the way of an axis that points straight at the viewer.
            var way = Across(_shown[_held]).normalized * Side(_held);
            return Vector2.Dot(position - _start, way) * PerPoint /
                Mathf.Max(Across(Axes[_held]).magnitude, Mathf.Sqrt(1 - Deepest * Deepest));
        }

        private void Draw(int axis)
        {
            // The others would only be in the way of the one in hand.
            var shown = _held < 0 || _held == axis;
            _handles[axis].enabled = shown;
            _backs[axis].enabled = shown && _turning;
            _shapes[axis].sharedMesh = _turning ? _arch : _arrow;
            _handles[axis].transform.localRotation = Facing(axis);
            var paint = _held == axis ? Color.Lerp(Paints[axis], Color.white, 0.35f) : Paints[axis];
            _look.SetColor(Paint, paint);
            _handles[axis].SetPropertyBlock(_look);
            _look.SetColor(Paint, Color.Lerp(paint, Night, 0.55f));
            _backs[axis].SetPropertyBlock(_look);
        }

        // An arrow along its axis. A ring around its axis, turned so that its near half faces the viewer.
        private Quaternion Facing(int axis)
        {
            var turn = Quaternion.FromToRotation(Vector3.up, _shown[axis]);
            if (!_turning)
            {
                return turn;
            }
            var toward = Quaternion.Inverse(turn) * -_eye.forward;
            return turn * Quaternion.AngleAxis(Mathf.Atan2(-toward.z, toward.x) * Mathf.Rad2Deg, Vector3.up);
        }

        // Level arrows point down the screen, so they never lie on top of the one that points up. From above that is toward
        // the viewer, from below away. Exactly level counts as from above, or both could point the same way.
        private float Side(int axis)
        {
            var away = Vector3.Dot(Axes[axis], _eye.forward);
            return axis != 1 && (_eye.forward.y > 0 ? away < 0 : away > 0) ? -1 : 1;
        }

        // Turns an axis just enough for its handle to be seen and dragged from here.
        private Vector3 Lean(Vector3 axis, float least, float most)
        {
            var depth = Vector3.Dot(axis, _eye.forward);
            var across = axis - depth * _eye.forward;
            // Straight at the viewer or away, down the screen is as good as any way.
            across = across.sqrMagnitude > 1e-6f ? across.normalized : -_eye.up;
            depth = Mathf.Clamp(Mathf.Abs(depth), least, most) * (depth < 0 ? -1 : 1);
            return across * Mathf.Sqrt(1 - depth * depth) + _eye.forward * depth;
        }

        private Vector2 Across(Vector3 direction)
        {
            return new Vector2(Vector3.Dot(direction, _eye.right), -Vector3.Dot(direction, _eye.up));
        }

        // How far a point is from a handle as drawn. Only the near half of a ring counts.
        private float Distance(int axis, Vector2 position)
        {
            if (!_turning)
            {
                var along = Across(_shown[axis]);
                var share = Vector2.Dot(position - _center, along) / along.sqrMagnitude;
                var closest = _center + along * (_size * Mathf.Clamp(share / _size, Gap, Tip));
                return Vector2.Distance(position, closest);
            }
            RingSides(axis, out var u, out var v);
            var radius = Radius * _size;
            var nearest = float.MaxValue;
            var last = Spoke(u, v, -NearHalf) * radius + _center;
            for (var i = 1; i <= RingSteps / 2; i++)
            {
                var next = Spoke(u, v, Mathf.Lerp(-NearHalf, NearHalf, 2f * i / RingSteps)) * radius + _center;
                nearest = Mathf.Min(nearest, Apart(position, last, next));
                last = next;
            }
            return Mathf.Sqrt(nearest);
        }

        // A point on a ring as seen on screen, at this angle in degrees from the middle of its near half.
        private static Vector2 Spoke(Vector2 u, Vector2 v, float angle)
        {
            angle *= Mathf.Deg2Rad;
            return Mathf.Cos(angle) * u + Mathf.Sin(angle) * v;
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
            var turn = Facing(axis);
            u = Across(turn * Vector3.right);
            v = Across(turn * Vector3.back);
        }

        private static float Keep(float value, float from, float to, float margin)
        {
            return to - from < 2 * margin ? (from + to) / 2 : Mathf.Clamp(value, from + margin, to - margin);
        }

        internal static MeshRenderer Paintable(GameObject item, Material clay)
        {
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = clay;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        // Points on an outline. The third value is the angle that the surface faces there.
        internal static List<Vector3> Arc(float x, float y, float radius, float from, float to, int steps)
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
        internal static List<Vector3> ArrowOutline()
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

        // Part of a ring around the Y axis, from -half to half degrees, closing to a round end on both sides.
        private static Mesh Arch(string name, float radius, float thickness, float half, int around)
        {
            const float rounding = 8;
            var steps = Mathf.CeilToInt(half / 2.5f) * 2;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            for (var i = 0; i <= steps; i++)
            {
                var angle = Mathf.Lerp(-half, half, (float)i / steps);
                var end = Mathf.Clamp01((half - Mathf.Abs(angle)) / rounding);
                var tube = thickness * Mathf.Sqrt(end * (2 - end));
                var spin = Quaternion.AngleAxis(angle, Vector3.up);
                for (var j = 0; j <= around; j++)
                {
                    var face = 2 * Mathf.PI * j / around;
                    var normal = new Vector3(Mathf.Cos(face), Mathf.Sin(face), 0);
                    vertices.Add(spin * (Vector3.right * radius + normal * tube));
                    normals.Add(spin * normal);
                    if (i < steps && j < around)
                    {
                        var a = i * (around + 1) + j;
                        var b = a + around + 1;
                        indices.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                    }
                }
            }
            return Build(name, vertices, normals, indices);
        }

        // Spins an outline around the Y axis.
        internal static Mesh Revolve(string name, List<Vector3> outline, int segments)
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
            return Build(name, vertices, normals, indices);
        }

        private static Mesh Build(string name, List<Vector3> vertices, List<Vector3> normals, List<int> indices)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
