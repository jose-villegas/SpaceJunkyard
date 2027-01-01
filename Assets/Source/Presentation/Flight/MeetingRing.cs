using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Flight
{
    // The place of a burn: a roll of clay lying around its middle in the plane of the orbit. Before the ship gets ready it opens, and the
    // arrow of the push grows out of it. When the ship is there it widens and fades. The orbits run through it. Its far part is drawn
    // before them and its near part after them, so the order decides who covers whom, whatever the depth says once it has been raised.
    internal sealed class MeetingRing : IDisposable
    {
        internal struct Goal
        {
            internal Entity Ship;
            // Another trip or another ship than in the last frame.
            internal bool Changed;
            internal bool Shown, Open, Passed;
            // Until the engines start, in seconds of real time.
            internal float Left;
            // Seen from the planet.
            internal float3 Place;
            internal float Push;
        }

        // How long it takes to open, and how long before the ship begins to fold or turn it starts to. Both in seconds of real time.
        internal const float OpenSeconds = 3;
        internal const float OpenLead = OpenSeconds;
        // How long before the middle of the burn it goes, in seconds of the game. Only here, as a burn by hand will want another moment.
        internal const double LeaveLead = 0;
        // In points of the screen, at any distance: to the middle of the roll, half its width, and to the outer edge.
        internal const float Radius = 15;
        internal const float Roll = 1.7f;
        internal const float Edge = Radius + Roll;
        // Never flatter than 1 to 4.
        internal const float Least = 0.25f;
        // The lines of OrbitGuide lie between them.
        internal const int FarOrder = 0;
        internal const int NearOrder = 6;
        // The arrow from the middle to its tip, in points for a change of speed of one, and its limits.
        private const float ArrowScale = 900;
        private const float ShortestArrow = 11;
        private const float LongestArrow = 40;
        private const float Barb = 6.5f;
        private const float BarbAngle = 0.72f;
        private const float HalfGap = Mathf.PI / 4;
        // The gap is a little ahead of the arrow, so that its head never touches the roll.
        private const float GapAhead = 0.35f;
        // The share of the opening in which it gets up speed, and in which it slows down.
        private const float Soft = 0.15f;
        private const float ArrowSeen = 0.25f;
        private const float LeaveSeconds = 0.45f;
        private const float Widening = 0.6f;
        private const float Faintest = 0.02f;
        // Planned anew it glides over to a place nearer than this, in points. To any other it fades.
        private const float SamePlace = 24;
        // The near part goes a little past the widest places, so that a line from the side ends under the roll. This is the sine of
        // the angle.
        private const float Cut = 0.3f;
        // Steps of the angle that nobody sees, for one radian. In between the mesh stays as it is.
        private const float AngleSteps = 400;
        // How far along the ring its ends are round.
        private const float EndSpan = 1.6f * Roll / Radius;
        private const string Behind = " behind";
        private const string ArrowName = " arrow";
        private const string NearPart = "Near part of the ring";
        private const string FarPart = "Far part of the ring";
        private const string ArrowOfIt = "Arrow of the ring";
        private const int Around = 72;
        private const int Across = 16;
        private const int CapSteps = 4;
        private const int Rods = 3;
        private const int RodSections = 2 * (CapSteps + 1);
        private static readonly Vector3[] RingPoints = new Vector3[(Around + 1) * (Across + 1)];
        private static readonly Vector3[] RingNormals = new Vector3[RingPoints.Length];
        private static readonly Vector3[] ArrowPoints = new Vector3[Rods * RodSections * (Across + 1)];
        private static readonly Vector3[] ArrowNormals = new Vector3[ArrowPoints.Length];
        private static readonly Vector2[] Circle = MakeCircle();

        private readonly Mesh _farMesh = Part(false);
        private readonly Mesh _nearMesh = Part(true);
        private readonly Mesh _arrowMesh = ArrowPart();
        private readonly SpaceMark _far, _near, _arrow;
        private Goal _held;
        private float3 _slip;
        private float _slipLeft, _seen, _open, _leaving;
        private bool _another;
        private (float Gap, float Angle) _bent;
        private (float Length, float Barb) _grown;

        internal bool Moving { get; private set; }
        // Its arrow is out, or on its way.
        internal bool Opening { get; private set; }
        internal bool Visible => _seen > 0;
        // And it does not fade from an earlier trip.
        internal bool Current => Visible && !_another && _leaving == 0;
        internal float Opened => Gap(Even(_open));
        internal float3 Place => _held.Place + _slip * Mathf.SmoothStep(0, 1, _slipLeft);
        // The push along the ground of the orbit, which is a circle around the planet, as long as its arrow.
        internal Vector3 Way => math.normalizesafe(new float3(_held.Place.z, 0, -_held.Place.x)) *
            (math.sign(_held.Push) * Length);
        private float Length => math.clamp(ArrowScale * math.abs(_held.Push), ShortestArrow, LongestArrow);

        internal MeetingRing(string name, VisualElement owner, Transform camera, Material material)
        {
            _far = new SpaceMark(name + Behind, owner, camera, material, FarOrder, _farMesh, true);
            _near = new SpaceMark(name, owner, camera, material, NearOrder, _nearMesh, true);
            _arrow = new SpaceMark(name + ArrowName, owner, camera, material, NearOrder + 1, _arrowMesh, true);
        }

        public void Dispose()
        {
            _far.Dispose();
            _near.Dispose();
            _arrow.Dispose();
            Object.Destroy(_farMesh);
            Object.Destroy(_nearMesh);
            Object.Destroy(_arrowMesh);
        }

        internal void Clear()
        {
            _seen = _open = _leaving = 0;
            Opening = Moving = _another = false;
            Hide();
        }

        // Every way on and back starts from what is seen. Points tells how many of the screen a step in space has at the place.
        internal void Follow(in Goal goal, float points, float seconds)
        {
            var before = (_seen, _open, _leaving, _slipLeft);
            var frame = LabelPresence.Frame(seconds);
            var step = frame / UiMotion.Long;
            _slipLeft = Mathf.MoveTowards(_slipLeft, 0, step);
            if (_seen == 0)
            {
                _another = false;
                _slipLeft = 0;
            }
            else if (goal.Changed)
            {
                var apart = math.distance(goal.Place, Place) * points;
                _another = goal.Ship != _held.Ship || apart > (UiMotion.Reduced ? 1 : SamePlace);
                if (!_another && goal.Shown && !UiMotion.Reduced)
                {
                    _slip = Place - goal.Place;
                    _slipLeft = 1;
                }
            }
            // Once begun it goes on, also if the time runs slower now and there would be more of it left.
            Opening = goal.Shown && !_another && (goal.Open || Opening && !goal.Changed);
            if (_leaving > 0 || _seen > 0 && goal.Passed && !_another)
            {
                _leaving = Mathf.MoveTowards(_leaving, 1, frame / LeaveSeconds);
                if (_leaving >= 1)
                {
                    _seen = _open = _leaving = 0;
                }
            }
            else if (goal.Shown && !_another)
            {
                var push = goal.Open ? goal.Push : _held.Push;
                _held = goal;
                _held.Push = push;
                Turn(frame, step);
            }
            else
            {
                _seen = Mathf.MoveTowards(_seen, 0, step);
                _open = _seen == 0 ? 0 : UiMotion.Reduced ? _open : Mathf.MoveTowards(_open, 0, step);
            }
            Moving = before != (_seen, _open, _leaving, _slipLeft);
        }

        private void Turn(float frame, float step)
        {
            var goal = Opening ? 1 : 0;
            if (UiMotion.Reduced && _open != goal)
            {
                // Out of sight it is another ring.
                _seen = Mathf.MoveTowards(_seen, 0, step);
                _open = _seen > 0 ? _open : goal;
                return;
            }
            _seen = Mathf.MoveTowards(_seen, 1, step);
            // Faster if the engines would start before it is open, but never at once.
            var pace = Mathf.Clamp((1 - _open) / Mathf.Max(frame, _held.Left), 1 / OpenSeconds, 1 / UiMotion.Long);
            _open = Mathf.MoveTowards(_open, goal, Opening ? pace * frame : step);
        }

        // The place as the camera sees it, and how it is turned. A point of the screen is as large as its depth over the focal length.
        internal void Show(Vector3 place, Quaternion view, float focal, float beat, Color face, Color flame)
        {
            if (!Visible || !(place.z > 0))
            {
                Hide();
                return;
            }
            var turn = Turn(place, view * Vector3.up);
            var push = Quaternion.Inverse(turn) * view * Way;
            var angle = Mathf.Atan2(push.z, push.x);
            Bend(angle);
            var left = Mathf.Max(Faintest, 1 - Mathf.SmoothStep(0, 1, _leaving));
            var opacity = _seen * left;
            // A mark gets smaller as it fades. This one gets larger.
            var growth = beat * (UiMotion.Reduced ? 1 : (1 + Widening * _leaving * (2 - _leaving)) / left);
            var point = place.z / focal;
            _far.Show(place, turn, point, growth, face, opacity);
            _near.Show(place, turn, point, growth, face, opacity);
            if (_open > 0)
            {
                // Not as long as the push in the view: turning rounds it, and the mesh would be written anew.
                Grow(Length);
                _arrow.Show(place, turn * Quaternion.AngleAxis(-angle * Mathf.Rad2Deg, Vector3.up), point, growth, flame, opacity * Mathf.Min(1, _open / ArrowSeen));
            }
            else
            {
                _arrow.Hide();
            }
        }

        private void Hide()
        {
            _far.Hide();
            _near.Hide();
            _arrow.Hide();
        }

        // As fast all the way, but for a soft start and a soft end.
        private static float Even(float share)
        {
            var rest = Mathf.Min(share, 1 - share);
            var way = (rest < Soft ? rest * rest / (2 * Soft) : rest - Soft / 2) / (1 - Soft);
            return share < 0.5f ? way : 1 - way;
        }

        private static float Gap(float even) => even * (1 + GapAhead * (1 - even));

        private void Bend(float angle)
        {
            var bent = (HalfGap * Opened, _open > 0 ? Mathf.Round(angle * AngleSteps) / AngleSteps : 0);
            if (_bent != bent)
            {
                _bent = bent;
                Bend(_farMesh, false, _bent.Gap, _bent.Angle);
                Bend(_nearMesh, true, _bent.Gap, _bent.Angle);
            }
        }

        private void Grow(float length)
        {
            var even = Even(_open);
            var now = length * even * (1 - GapAhead * (1 - even));
            var grown = (now, Barb * Mathf.Min(1, now / ShortestArrow));
            if (_grown != grown)
            {
                _grown = grown;
                var tip = now * Vector3.right;
                Rod(0, Vector3.zero, tip);
                for (var side = 1; side <= 2; side++)
                {
                    var back = Mathf.PI + (side == 1 ? BarbAngle : -BarbAngle);
                    Rod(side, tip, tip + _grown.Barb * new Vector3(Mathf.Cos(back), 0, Mathf.Sin(back)));
                }
                _arrowMesh.SetVertices(ArrowPoints);
                _arrowMesh.SetNormals(ArrowNormals);
            }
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

        // One of the two parts, in points.
        internal static Mesh Part(bool near)
        {
            var mesh = New(near ? NearPart : FarPart);
            Bend(mesh, near, 0, 0);
            Cover(mesh, RingPoints, Around + 1);
            return mesh;
        }

        private static Mesh ArrowPart()
        {
            var mesh = New(ArrowOfIt);
            mesh.SetVertices(ArrowPoints);
            Cover(mesh, ArrowPoints, RodSections);
            return mesh;
        }

        private static Mesh New(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        private static (float From, float To) Ends(bool near)
        {
            var end = Mathf.Asin(Cut);
            return near ? (Mathf.PI - end, 2 * Mathf.PI + end) : (end, Mathf.PI - end);
        }

        // Whatever lies in the gap is drawn back to its edge and rounds the end there.
        private static void Bend(Mesh mesh, bool near, float gap, float middle)
        {
            var (from, to) = Ends(near);
            for (var i = 0; i <= Around; i++)
            {
                var along = Mathf.Lerp(from, to, (float)i / Around);
                var off = Mathf.Repeat(along - middle + Mathf.PI, 2 * Mathf.PI) - Mathf.PI;
                var side = off < 0 ? 1 : -1;
                var inside = Mathf.Max(0, gap - Mathf.Abs(off));
                along -= side * inside;
                var way = new Vector3(Mathf.Cos(along), 0, Mathf.Sin(along));
                Section(RingPoints, RingNormals, i, Radius * way, way, side * new Vector3(-way.z, 0, way.x), Mathf.Min(1, inside / EndSpan) * Mathf.PI / 2);
            }
            mesh.SetVertices(RingPoints);
            mesh.SetNormals(RingNormals);
        }

        // From one end to the other, both round.
        private static void Rod(int index, Vector3 from, Vector3 to)
        {
            var ahead = (to - from).normalized;
            var side = Vector3.Cross(Vector3.up, ahead);
            for (var i = 0; i < RodSections; i++)
            {
                var first = i <= CapSteps;
                var close = (first ? CapSteps - i : i - CapSteps - 1) * Mathf.PI / 2 / CapSteps;
                Section(ArrowPoints, ArrowNormals, index * RodSections + i, first ? from : to, side, first ? -ahead : ahead, close);
            }
        }

        // A circle around a point of the roll. At an end it closes to a tip, as the half of a ball does.
        private static void Section(Vector3[] points, Vector3[] normals, int section, Vector3 middle, Vector3 side, Vector3 ahead, float close)
        {
            var (wide, tip) = (Mathf.Cos(close), Mathf.Sin(close) * ahead);
            var at = section * (Across + 1);
            foreach (var round in Circle)
            {
                // Both lie in the plane of the ring.
                var flat = wide * round.x;
                var normal = new Vector3(flat * side.x + tip.x, wide * round.y, flat * side.z + tip.z);
                normals[at] = normal;
                points[at++] = new Vector3(middle.x + Roll * normal.x, middle.y + Roll * normal.y, middle.z + Roll * normal.z);
            }
        }

        // Nothing writes depth, so the triangles come from far to near as a low view sees them. Every so many sections a new piece begins.
        private static void Cover(Mesh mesh, Vector3[] points, int sections)
        {
            var eye = new Vector3(0, Least, -Mathf.Sqrt(1 - Least * Least));
            var squares = new List<(float Near, int Corner)>();
            for (var corner = 0; corner + Across + 2 < points.Length; corner++)
            {
                var section = corner / (Across + 1);
                if (corner % (Across + 1) < Across && (section + 1) % sections != 0)
                {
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
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, 2 * (LongestArrow + Roll) * Vector3.one);
        }

        private static Vector2[] MakeCircle()
        {
            var circle = new Vector2[Across + 1];
            for (var i = 0; i < circle.Length; i++)
            {
                var around = 2 * Mathf.PI * i / Across;
                circle[i] = new Vector2(Mathf.Cos(around), Mathf.Sin(around));
            }
            return circle;
        }
    }
}
