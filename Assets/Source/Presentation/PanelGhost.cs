using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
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
        private readonly GameObject _mark;
        private PanelSpace _job;
        private JobHandle _running;
        private bool _busy;
        // The running job is about a design that is gone.
        private bool _stale;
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
        private bool _refused;
        // The last look found something.
        private bool _near;
        // The last look was about where the part is now.
        private bool _sure;
        private PanelSpace.Finding _found = new() { Side = -1 };
        // The map on the graphics card is the one for this mount.
        private float3 _pole;
        private float _until;
        // How long the mark stays after a refusal while the part in hand waits for a new answer.
        private float _hold;
        private float _now;
        private float _shown;
        private float _marked;
        private float _warmth;
        // Where the stripes on the clay start. They move along with the part in hand.
        private Matrix4x4 _grain = Matrix4x4.identity;

        internal GameObject Root { get; }
        internal bool GhostVisible => _ghost.activeSelf;
        internal bool MarkVisible => _mark.activeSelf;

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
            _ghost = Item("Space", _space, _ghostClay);
            _mark = Item("Blocked clay", ship.sharedMesh, _markClay);
            _job = new PanelSpace(Allocator.Persistent);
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
        internal void Follow(in ClayField clay, in FixedList4096Bytes<ClayPiece> wings, int wing, int piece, Pose grip)
        {
            Release();
            _grain = Matrix4x4.TRS(grip.position, grip.rotation, Vector3.one).inverse;
            _next = new Request { Clay = clay, Wings = wings, Wing = wing, Piece = piece };
            _waiting = true;
            Look();
        }

        // The part in hand moved, so the design is another one than was refused. Comes before the next answer is taken. An
        // answer about the refusal no longer counts. What shows already fades, unless a new one says in time that it is
        // still so.
        internal void Release()
        {
            _stale |= _busy && _judging;
            if (_refused)
            {
                _hold = _near && _sure ? _now + LingerSeconds : 0;
                _until = math.min(_until, _hold);
            }
            _refused = _sure = false;
        }

        // The part in hand rests where the last look found it.
        internal void Stay(float now)
        {
            _until = _near && _sure ? math.max(_until, now + LingerSeconds) : _until;
        }

        // Shows where the panels are blocked for a while, and keeps the mark until something changes. What shows until the
        // answer comes has to be about the same design. Otherwise forget it first.
        internal void Refuse(in ClayField clay, in FixedList4096Bytes<ClayPiece> wings)
        {
            _stale = _busy;
            _refused = true;
            _next = new Request { Clay = clay, Wings = wings, Wing = -1, Piece = -1, Judging = true };
            _waiting = true;
            Look();
        }

        // The design is no longer the one that was looked at.
        internal void Forget()
        {
            _stale = _busy;
            _refused = _waiting = _near = _sure = false;
            _more = _dropped = 0;
            _hit = -1;
            _until = _hold = 0;
        }

        internal void Update(in FixedList4096Bytes<ClayPiece> wings, float now, float step)
        {
            _now = now;
            if (_busy && _running.IsCompleted)
            {
                Finish(now);
            }
            // A set of wings may have been taken off since.
            var there = _found.Side >= 0 && _found.Side < 2 * wings.Length;
            var ghost = there && now < _until;
            var mark = there && _found.Inside && (ghost || now < _hold || (_refused && _near && _sure));
            _shown = Fade(_shown, ghost, step);
            _marked = Fade(_marked, mark, step);
            _warmth = Fade(_warmth, _found.Inside, step);
            _ghost.SetActive(there && _shown > 0);
            _mark.SetActive(there && _marked > 0);
            if (!there || (_shown <= 0 && _marked <= 0))
            {
                return;
            }
            var mount = PanelSpace.Mount(wings[_found.Side / 2], _found.Side);
            _ghost.transform.SetLocalPositionAndRotation(mount.pos, mount.rot);
            _ghostClay.SetFloat(Shown, _shown);
            _ghostClay.SetFloat(Blocked, _warmth);
            _markClay.SetFloat(Shown, _marked);
            _markClay.SetVector(Spot, _found.Spot);
            _markClay.SetMatrix(ToMount, _ghost.transform.worldToLocalMatrix);
            _markClay.SetMatrix(ToGrain, _grain * Root.transform.worldToLocalMatrix);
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
            _job.Shown = _hit >= 0 ? _hit : _near ? _found.Side : -1;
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
            JobHandle.ScheduleBatchedJobs();
        }

        private void Finish(float now)
        {
            _running.Complete();
            _busy = false;
            if (_stale)
            {
                _stale = false;
                return;
            }
            var found = _job.Found.Value;
            // Out of date once something newer waits. Only while a part moves on during every single job, an answer about
            // where it just was is better than none.
            if (_waiting && _dropped < MostDropped)
            {
                _dropped++;
                _hit = found.Inside ? found.Side : -1;
                return;
            }
            _dropped = 0;
            _more = math.max(found.Next, 0);
            if (!found.Fresh)
            {
                if (found.Next < 0)
                {
                    // Nothing is close. The last shape stays while it fades.
                    _near = false;
                    _until = _hold = now;
                    _refused = false;
                }
                return;
            }
            _near = true;
            _sure = !_waiting;
            _found = found;
            _until = now + (_judging ? RefusedSeconds : LingerSeconds);
            _space.SetVertexBufferData(_job.Surface, 0, 0, PanelSpace.Count, 0, MeshUpdateFlags.DontRecalculateBounds);
            if (math.any(_pole != found.Pole))
            {
                _pole = found.Pole;
                _map.SetPixelData(_job.Map, 0);
                _map.Apply(false);
            }
        }

        private static float Fade(float value, bool on, float step)
        {
            return Mathf.MoveTowards(value, on ? 1 : 0, step / FadeSeconds);
        }

        private GameObject Item(string name, Mesh mesh, Material clay)
        {
            var item = new GameObject(name);
            item.transform.SetParent(Root.transform, false);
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
            internal FixedList4096Bytes<ClayPiece> Wings;
            // The set of wings or the piece of clay in hand, or -1.
            internal int Wing;
            internal int Piece;
            internal bool Judging;
        }
    }
}
