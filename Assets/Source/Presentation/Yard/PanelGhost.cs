using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard.Checks;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // Shows a little of the space that solar panels need, only where clay gets in the way of it, and marks that clay.
    internal sealed class PanelGhost : IDisposable
    {
        private const float FadeSeconds = 0.25f;
        // How long the space stays after the part is let go, and after a refused launch.
        private const float LingerSeconds = 0.5f;
        private const float RefusedSeconds = 4;
        // Answers about where a part in hand was that may be dropped in a row, because it moved on while a job ran.
        private const int MostDropped = 3;
        private static readonly int Shown = Shader.PropertyToID("_Shown");
        private static readonly int Blocked = Shader.PropertyToID("_Blocked");
        private static readonly int ToMount = Shader.PropertyToID("_ToMount");
        private static readonly int ToGrain = Shader.PropertyToID("_ToGrain");
        private static readonly int Reach = Shader.PropertyToID("_Reach");
        private static readonly int Spot = Shader.PropertyToID("_Spot");

        private readonly Mesh _space;
        private readonly Texture2D _map;
        private readonly Material _ghostClay;
        private readonly Material _markClay;
        private readonly GameObject _ghost;
        // The mark on the whole clay, and on each unit that is drawn in its place while edits come.
        private readonly GameObject _mark;
        private readonly List<GameObject> _units = new();
        private PanelSpace _job;
        private JobHandle _running;
        private bool _busy;
        // The running job is about a design that is gone.
        private bool _stale;
        // The part in hand has moved since the running job started.
        private bool _late;
        // The running job looks at the whole ship after a refused launch, not at a part in hand.
        private bool _judging;
        // Starts once the running job is done. Only the newest one counts.
        private Request _next;
        private bool _waiting;
        // Where the look goes on if nothing newer waits, or zero.
        private int _more;
        private int _dropped;
        // The side that an answer hit which was dropped, or -1. The next look begins there.
        private int _hit = -1;
        // What shows, or side -1 once it has faded away.
        private PanelSpace.Finding _found = new() { Side = -1, Other = -1 };
        // The set of wings that it is about.
        private SolarMast _mount;
        // It is about the design as it is now. Otherwise it is only on its way out.
        private bool _sure;
        // How long the space and the mark last before they fade. Only an answer makes them last, a part at rest keeps up
        // what is still there, and any change can only cut them short. So nothing comes back without a new answer.
        private float _spaceUntil;
        private float _markUntil;
        private float _now;
        private float _shown;
        private float _marked;
        private float _warmth;
        // Where the stripes on the clay start. They move along with the part in hand.
        private Matrix4x4 _grain = Matrix4x4.identity;

        internal GameObject Root { get; }
        internal bool GhostVisible => _ghost.activeSelf;
        internal bool MarkVisible => _mark.activeSelf;
        // On the ship, in the middle of the mark.
        internal Vector3 MarkPlace => _found.Contact;

        internal PanelGhost(Material clay, MeshFilter ship)
        {
            Root = new GameObject("Panel space");
            Root.transform.SetParent(ship.transform, false);
            _space = new Mesh { name = "Panel space" };
            _space.MarkDynamic();
            _space.SetVertexBufferParams(PanelSpace.Count, new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 1));
            _space.SetIndices(Triangles(), MeshTopology.Triangles, 0, false);
            _space.bounds = new Bounds(Vector3.zero, Vector3.one * 8);
            _map = new Texture2D(PanelSpace.Nodes, PanelSpace.Nodes, TextureFormat.RHalf, false, true)
            {
                wrapMode = TextureWrapMode.Clamp
            };
            // One pass draws the space, the other goes over the ship's clay once more.
            _ghostClay = new Material(clay);
            _ghostClay.SetShaderPassEnabled("SRPDefaultUnlit", false);
            _markClay = new Material(clay) { renderQueue = clay.renderQueue - 1 };
            _markClay.SetShaderPassEnabled("UniversalForwardOnly", false);
            _markClay.SetTexture(Reach, _map);
            _ghost = Item("Space", Root, _space, _ghostClay);
            _mark = Item("Blocked clay", Root, ship.sharedMesh, _markClay);
            _job = new PanelSpace(Allocator.Persistent);
            var map = new half[PanelSpace.Count];
            for (var i = 0; i < map.Length; i++)
            {
                map[i] = (half)_job.Reach[i];
            }
            _map.SetPixelData(map, 0);
            _map.Apply(false);
        }

        public void Dispose()
        {
            _job.Dispose(_running);
            UnityEngine.Object.Destroy(_space);
            UnityEngine.Object.Destroy(_map);
            UnityEngine.Object.Destroy(_ghostClay);
            UnityEngine.Object.Destroy(_markClay);
            UnityEngine.Object.Destroy(Root);
        }

        // The part in hand moved. Looks at one set of wings against all the clay, or at one piece of the clay against all
        // wings. The grip is the pose of the clay in hand.
        internal void Follow(in ClayField clay, in FixedList4096Bytes<SolarMast> wings, int wing, int piece, Pose grip)
        {
            Release();
            _grain = Matrix4x4.TRS(grip.position, grip.rotation, Vector3.one).inverse;
            _next = new Request { Clay = clay, Wings = wings, Wing = wing, Piece = piece };
            _waiting = true;
            Look();
        }

        // The part in hand moved, so what shows is about another design. Comes before the next answer is taken, and one about
        // a refusal no longer counts. What shows lasts a little longer, in case a new answer says that it is still so.
        internal void Release()
        {
            _stale |= _busy && _judging;
            _late = _busy;
            _sure = false;
            _spaceUntil = math.min(_spaceUntil, _now + LingerSeconds);
            _markUntil = math.min(_markUntil, _now + LingerSeconds);
        }

        // The part in hand rests. Comes before the next answer is taken, which may say otherwise.
        internal void Stay(float now)
        {
            if (_sure && _shown > 0)
            {
                _spaceUntil = math.max(_spaceUntil, now + LingerSeconds);
            }
            if (_sure && _found.Inside && _marked > 0)
            {
                _markUntil = math.max(_markUntil, now + LingerSeconds);
            }
        }

        // The answer shows where the panels are blocked for a while, and the mark until something changes.
        internal void Refuse(in ClayField clay, in FixedList4096Bytes<SolarMast> wings)
        {
            _stale = _busy;
            // The drag is over, and the next one counts for itself.
            _dropped = 0;
            _next = new Request { Clay = clay, Wings = wings, Wing = -1, Piece = -1, Judging = true };
            _waiting = true;
            Look();
        }

        // The design is no longer the one that was looked at. What shows fades if its set of wings is still there, whatever
        // its place in the list is now, and otherwise goes at once.
        internal void Forget(in FixedList4096Bytes<SolarMast> wings)
        {
            var side = _found.Side;
            _found.Side = -1;
            for (var i = 0; i < wings.Length && side >= 0 && _found.Side < 0; i++)
            {
                var same = wings[i].Hinge.Equals(_mount.Hinge);
                _found.Side = same ? i : -1;
            }
            if (_found.Side < 0)
            {
                _shown = _marked = 0;
            }
            _stale = _busy;
            _waiting = _sure = false;
            _more = _dropped = 0;
            _hit = -1;
            _spaceUntil = _markUntil = 0;
        }

        internal void Update(in FixedList4096Bytes<SolarMast> wings, float now, float step)
        {
            _now = now;
            if (_busy && _running.IsCompleted)
            {
                Finish(now);
            }
            // A wing may have been taken off since.
            var there = _found.Side >= 0 && _found.Side < wings.Length;
            // The colour only changes while there is something to see. Otherwise the space comes in the right one.
            _warmth = _shown > 0 ? Fade(_warmth, _found.Inside, step) : _found.Inside ? 1 : 0;
            _shown = Fade(_shown, there && now < _spaceUntil, step);
            _marked = Fade(_marked, there && now < _markUntil, step);
            _ghost.SetActive(there && _shown > 0);
            _mark.SetActive(there && _marked > 0);
            if (!there || (_shown <= 0 && _marked <= 0))
            {
                _found.Side = -1;
                _sure = false;
                return;
            }
            _mount = wings[_found.Side];
            var mount = new PanelDrum(_mount).Hinge;
            _ghost.transform.SetLocalPositionAndRotation(mount.pos, mount.rot);
            _ghostClay.SetFloat(Shown, _shown);
            _ghostClay.SetFloat(Blocked, _warmth);
            _markClay.SetFloat(Shown, _marked);
            _markClay.SetVector(Spot, _found.Spot);
        }

        // The mark is drawn by its place in the world, where the ship may have turned.
        internal void Place()
        {
            _markClay.SetMatrix(ToMount, _ghost.transform.worldToLocalMatrix);
            _markClay.SetMatrix(ToGrain, _grain * Root.transform.worldToLocalMatrix);
        }

        // The mark goes over the clay as it is drawn now. Only once it was updated.
        internal void Cover(ClaySurface clay)
        {
            if (!MarkVisible)
            {
                return;
            }
            while (_units.Count < clay.Units)
            {
                _units.Add(Item("Blocked unit", _mark, clay.UnitMesh(_units.Count), _markClay));
            }
            _mark.GetComponent<MeshRenderer>().enabled = !clay.ShowingUnits;
            var area = MarkedArea();
            for (var i = 0; i < _units.Count; i++)
            {
                _units[i].SetActive(clay.ShowingUnits && area.Intersects(clay.UnitMesh(i).bounds));
            }
        }

        // A box around the space and the round place that may be marked besides, with room for the edge of the mark.
        private Bounds MarkedArea()
        {
            var area = _space.bounds;
            area.Encapsulate(new Bounds((Vector3)_found.Spot.xyz, 2 * _found.Spot.w * Vector3.one));
            area.Expand(0.3f);
            _ghost.transform.GetLocalPositionAndRotation(out var place, out var turn);
            var axes = new float3x3(turn);
            var half = math.abs(axes.c0) * area.extents.x + math.abs(axes.c1) * area.extents.y + math.abs(axes.c2) * area.extents.z;
            return new Bounds(place + turn * area.center, 2 * half);
        }

        // Starts what waits, or goes on with the last look, unless a job still runs. Nothing ever waits for the workers.
        internal void Look()
        {
            if (_busy)
            {
                return;
            }
            if (!_waiting)
            {
                if (_more > 0)
                {
                    Run(_more);
                }
                return;
            }
            (_job.Clay, _job.Wings, _job.HeldWing, _job.HeldPiece) = (_next.Clay, _next.Wings, _next.Wing, _next.Piece);
            _job.Shown = _hit >= 0 ? _hit : _now < math.max(_spaceUntil, _markUntil) ? _found.Side : -1;
            _job.Marked = _found.Inside && _now < _markUntil;
            _judging = _next.Judging;
            _waiting = false;
            _hit = -1;
            Run(0);
        }

        private void Run(int from)
        {
            _job.Next = from;
            _more = 0;
            _busy = true;
            _running = _job.Schedule();
            PartLibrary.Watch(_running);
            JobHandle.ScheduleBatchedJobs();
        }

        private void Finish(float now)
        {
            _running.Complete();
            _busy = _job.Anew = false;
            var late = _late;
            _late = false;
            if (_stale)
            {
                _stale = false;
                return;
            }
            var found = _job.Found.Value;
            // Only while a part moves on during every single job, an answer about where it just was is better than none.
            if (late && _dropped < MostDropped)
            {
                _dropped++;
                _hit = found.Inside ? found.Side : -1;
                return;
            }
            _dropped = 0;
            _job.Anew = found.Inside;
            _more = math.max(found.Next, 0);
            if (!found.Fresh)
            {
                if (found.Next < 0)
                {
                    // Nothing is close. The last shape stays while it fades.
                    _sure = false;
                    _spaceUntil = _markUntil = now;
                }
                return;
            }
            _found = found;
            _sure = !late;
            _spaceUntil = now + (_judging ? RefusedSeconds : LingerSeconds);
            // Stripes go on clay, not on other panels.
            _markUntil = !found.Inside || found.Other >= 0 ? now : _judging ? float.PositiveInfinity : _spaceUntil;
            _space.SetVertexBufferData(_job.Surface, 0, 0, PanelSpace.Count, 0, MeshUpdateFlags.DontRecalculateBounds);
            _space.RecalculateBounds();
        }

        private static float Fade(float value, bool on, float step)
        {
            return Mathf.MoveTowards(value, on ? 1 : 0, step / FadeSeconds);
        }

        private static GameObject Item(string name, GameObject parent, Mesh mesh, Material clay)
        {
            // A refit draws only the yard's own layer.
            var item = new GameObject(name) { layer = parent.layer };
            item.transform.SetParent(parent.transform, false);
            item.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = clay;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            item.SetActive(false);
            return item;
        }

        // Each cell is cut along the line that keeps the folded map symmetric.
        private static int[] Triangles()
        {
            const int half = PanelSpace.Cells / 2;
            var indices = new int[6 * PanelSpace.Cells * PanelSpace.Cells];
            for (var i = 0; i < indices.Length / 6; i++)
            {
                var (x, y) = (i % PanelSpace.Cells, i / PanelSpace.Cells);
                var a = y * PanelSpace.Nodes + x;
                var (b, c, d) = (a + 1, a + PanelSpace.Nodes, a + PanelSpace.Nodes + 1);
                var cell = x < half == y < half ? new[] { a, c, b, b, c, d } : new[] { a, d, b, a, c, d };
                cell.CopyTo(indices, 6 * i);
            }
            return indices;
        }

        private struct Request
        {
            internal ClayField Clay;
            internal FixedList4096Bytes<SolarMast> Wings;
            // The wing or the piece of clay in hand, or -1.
            internal int Wing;
            internal int Piece;
            internal bool Judging;
        }
    }
}
