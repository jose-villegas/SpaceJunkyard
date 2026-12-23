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
        private const int Count = PanelSpace.Nodes * PanelSpace.Nodes;
        private static readonly int Shown = Shader.PropertyToID("_Shown");
        private static readonly int Blocked = Shader.PropertyToID("_Blocked");
        private static readonly int ToMount = Shader.PropertyToID("_ToMount");
        private static readonly int ToGrain = Shader.PropertyToID("_ToGrain");
        private static readonly int Reach = Shader.PropertyToID("_Reach");

        private readonly Mesh _space;
        private readonly Texture2D _map;
        private readonly Material _ghostClay;
        private readonly Material _markClay;
        private readonly GameObject _ghost;
        private readonly GameObject _mark;
        private PanelSpace _job;
        private JobHandle _running;
        private bool _busy;
        // The running job looks at the whole ship after a refused launch, not at a part in hand.
        private bool _judging;
        private bool _refused;
        private PanelSpace.Finding _found = new() { Side = -1 };
        private float _until;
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
            _space.SetVertexBufferParams(Count, new VertexAttributeDescriptor(VertexAttribute.Position),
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
            _job = new PanelSpace
            {
                Reach = new NativeArray<float>(Count, Allocator.Persistent),
                Pole = new NativeReference<float3>(Allocator.Persistent),
                Found = new NativeReference<PanelSpace.Finding>(Allocator.Persistent),
                Surface = new NativeArray<PanelSpace.Point>(Count, Allocator.Persistent),
                Map = new NativeArray<half>(Count, Allocator.Persistent)
            };
        }

        public void Dispose()
        {
            _running.Complete();
            _job.Reach.Dispose();
            _job.Pole.Dispose();
            _job.Found.Dispose();
            _job.Surface.Dispose();
            _job.Map.Dispose();
            UnityEngine.Object.Destroy(_space);
            UnityEngine.Object.Destroy(_map);
            UnityEngine.Object.Destroy(_ghostClay);
            UnityEngine.Object.Destroy(_markClay);
            UnityEngine.Object.Destroy(Root);
        }

        // The part in hand moved. Looks at one set of wings against all the clay, or at the clay in hand against all wings.
        // The grip is the pose of the clay in hand.
        internal void Follow(in ClayField clay, in FixedList4096Bytes<ClayPiece> wings, int held, Pose grip)
        {
            _grain = Matrix4x4.TRS(grip.position, grip.rotation, Vector3.one).inverse;
            Look(clay, wings, held, false);
        }

        // Shows where the panels are blocked for a while, and keeps the mark until something changes.
        internal void Refuse(in ClayField clay, in FixedList4096Bytes<ClayPiece> wings)
        {
            _running.Complete();
            _busy = false;
            _refused = true;
            Look(clay, wings, -1, true);
        }

        // The design is no longer the one that was refused.
        internal void Forget()
        {
            _refused = false;
        }

        internal void Update(in FixedList4096Bytes<ClayPiece> wings, float now, float step)
        {
            if (_busy && _running.IsCompleted)
            {
                Finish(now);
            }
            // A set of wings may have been taken off since.
            var there = _found.Side >= 0 && _found.Side < 2 * wings.Length;
            var ghost = there && now < _until;
            var mark = there && _found.Inside && (ghost || _refused);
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
            _markClay.SetMatrix(ToMount, _ghost.transform.worldToLocalMatrix);
            _markClay.SetMatrix(ToGrain, _grain * Root.transform.worldToLocalMatrix);
        }

        private void Look(in ClayField clay, in FixedList4096Bytes<ClayPiece> wings, int held, bool judging)
        {
            if (_busy)
            {
                return;
            }
            (_job.Clay, _job.Wings, _job.Held, _judging) = (clay, wings, held, judging);
            _busy = true;
            _running = _job.Schedule();
            JobHandle.ScheduleBatchedJobs();
        }

        private void Finish(float now)
        {
            _running.Complete();
            _busy = false;
            var found = _job.Found.Value;
            if (found.Side < 0)
            {
                // The last shape stays while it fades.
                _until = now;
                _refused = false;
                return;
            }
            // Until here a refused mark stays, or it would dip when its part is picked up.
            _refused &= _judging;
            _found = found;
            _until = now + (_judging ? RefusedSeconds : LingerSeconds);
            _space.SetVertexBufferData(_job.Surface, 0, 0, Count, 0, MeshUpdateFlags.DontRecalculateBounds);
            _map.SetPixelData(_job.Map, 0);
            _map.Apply(false);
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
    }
}
