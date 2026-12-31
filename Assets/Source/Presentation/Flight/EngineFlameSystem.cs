using System.Collections.Generic;
using System.Runtime.InteropServices;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Flight
{
    // Not in Models beside EngineExhaustSystem: it asks the UI for reduced motion, which Models does not know.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(AutoSaveSystem))]
    internal partial class EngineFlameSystem : SystemBase
    {
        private const string ShaderResource = "EngineFlame";
        private const string VeilKeyword = "FLAME_VEIL";
        private const float LeastFlamePixels = 1.5f;
        private const float LeastVeilPixels = 12;
        private const int InitialInstances = 32;
        private const int CoreSides = 16;
        private const int CoreRings = 12;
        private const int VeilSides = 9;
        private const int VeilRings = 8;
        private const float LeastDepth = 0.01f;
        private const int SlotsPerQuad = 6;

        private static readonly int FlamesProperty = Shader.PropertyToID("_Flames");
        private static readonly int WriteDepth = Shader.PropertyToID("_WriteDepth");
        private static readonly int BlendDestination = Shader.PropertyToID("_BlendDestination");
        private static readonly int BendShare = Shader.PropertyToID("_BendShare");

        private readonly List<Instance> _visible = new();
        private readonly List<Instance> _coreOnly = new();
        private readonly Plane[] _planes = new Plane[6];
        private GraphicsBuffer _instances;
        private MaterialPropertyBlock _properties;
        private Material _core;
        private Material _veil;
        private Mesh _coreTube;
        private Mesh _veilTube;
        private Bounds _bounds;

        protected override void OnCreate()
        {
            RequireForUpdate<EngineExhaust>();
        }

        protected override void OnStartRunning()
        {
            RenderPipelineManager.beginContextRendering += Draw;
        }

        protected override void OnStopRunning()
        {
            RenderPipelineManager.beginContextRendering -= Draw;
        }

        protected override void OnUpdate()
        {
        }

        protected override void OnDestroy()
        {
            RenderPipelineManager.beginContextRendering -= Draw;
            _instances?.Dispose();
            CoreUtils.Destroy(_core);
            CoreUtils.Destroy(_veil);
            CoreUtils.Destroy(_coreTube);
            CoreUtils.Destroy(_veilTube);
        }

        // After the camera's LateUpdate, before URP culls and draws the flight camera.
        private void Draw(ScriptableRenderContext context, List<Camera> cameras)
        {
            var camera = Camera.main;
            if (camera == null || !cameras.Contains(camera) || !SystemInfo.supportsInstancing ||
                SystemAPI.HasSingleton<RefitBay>())
            {
                return;
            }
            Collect(camera);
            var veilCount = _visible.Count;
            _visible.AddRange(_coreOnly);
            if (_visible.Count == 0)
            {
                return;
            }
            Prepare();
            _instances.SetData(_visible);
            DrawLayer(camera, _core, _coreTube, _visible.Count);
            if (veilCount > 0)
            {
                DrawLayer(camera, _veil, _veilTube, veilCount);
            }
        }

        private void Collect(Camera camera)
        {
            _visible.Clear();
            _coreOnly.Clear();
            GeometryUtility.CalculateFrustumPlanes(camera, _planes);
            var eye = camera.transform;
            var pixels = camera.pixelHeight * 0.5f / math.tan(math.radians(camera.fieldOfView * 0.5f));
            var frames = SystemAPI.GetComponentLookup<LocalToWorld>(true);
            var engines = SystemAPI.GetBufferLookup<ShipEngine>(true);
            var nozzles = SystemAPI.GetBufferLookup<EngineNozzle>(true);
            var reduced = UiMotion.Reduced;
            foreach (var (burn, rig, ship) in SystemAPI.Query<RefRO<EngineExhaust>, RefRO<ClayShip>>()
                .WithAll<EngineNozzle, ShipEngine>().WithEntityAccess())
            {
                var shape = burn.ValueRO.Shape(reduced);
                if (shape.y > 0 && frames.TryGetComponent(rig.ValueRO.Frame, out var frame))
                {
                    var drive = engines[ship];
                    foreach (var nozzle in nozzles[ship])
                    {
                        Add(nozzle, drive[nozzle.Engine], shape, frame.Value, eye, pixels);
                    }
                }
            }
        }

        private void Add(in EngineNozzle nozzle, in ShipEngine engine, float4 shape, float4x4 frame, Transform eye, float pixels)
        {
            if (engine.Throttle <= 0)
            {
                return;
            }
            var root = math.transform(frame, nozzle.Root);
            var axis = math.rotate(frame, nozzle.Direction);
            var scale = math.length(axis);
            var length = EngineNozzle.Length(engine.Throttle) * scale;
            var radius = nozzle.Radius * scale;
            var rim = nozzle.Rim * scale;
            var direction = math.normalizesafe(axis);
            var way = FlameBend.Way(engine.Direction, direction, frame);
            var bend = FlameBend.Length(rim, radius);
            var span = length * new float2(shape.x, shape.x + shape.y);
            var bounds = FlameBend.Bounds(root, direction, way, new float2(rim, bend), span, radius);
            var depth = math.max(LeastDepth, math.dot((float3)bounds.center - (float3)eye.position, eye.forward));
            var screenLength = length * shape.y * pixels / depth;
            if (screenLength < LeastFlamePixels || !GeometryUtility.TestPlanesAABB(_planes, bounds))
            {
                return;
            }

            var list = screenLength < LeastVeilPixels ? _coreOnly : _visible;
            if (_visible.Count + _coreOnly.Count == 0)
            {
                _bounds = bounds;
            }
            else
            {
                _bounds.Encapsulate(bounds);
            }
            list.Add(new Instance
            {
                RootLength = new float4(root, length),
                AxisRadius = new float4(direction, radius),
                Shape = shape,
                WayRim = new float4(way, rim)
            });
        }

        private void Prepare()
        {
            if (_core == null)
            {
                var shader = Resources.Load<Shader>(ShaderResource);
                _core = MakeMaterial(shader, false);
                _veil = MakeMaterial(shader, true);
                _coreTube = Tube(CoreSides, CoreRings);
                _veilTube = Tube(VeilSides, VeilRings);
                _properties = new MaterialPropertyBlock();
            }
            if (_instances == null || _instances.count < _visible.Count)
            {
                _instances?.Dispose();
                _instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured,
                    math.ceilpow2(math.max(_visible.Count, InitialInstances)), Marshal.SizeOf<Instance>());
                _properties.SetBuffer(FlamesProperty, _instances);
            }
        }

        private static Material MakeMaterial(Shader shader, bool veil)
        {
            var material = new Material(shader)
            {
                enableInstancing = true,
                hideFlags = HideFlags.HideAndDontSave,
                renderQueue = (int)(veil ? RenderQueue.Transparent : RenderQueue.GeometryLast)
            };
            material.SetFloat(WriteDepth, veil ? 0 : 1);
            material.SetFloat(BendShare, FlameBend.Share);
            material.SetFloat(BlendDestination, (float)(veil ? BlendMode.One : BlendMode.Zero));
            if (veil)
            {
                material.EnableKeyword(VeilKeyword);
            }
            return material;
        }

        private void DrawLayer(Camera camera, Material material, Mesh tube, int count)
        {
            var draw = new RenderParams(material)
            {
                camera = camera, worldBounds = _bounds, matProps = _properties, shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            Graphics.RenderMeshPrimitives(draw, tube, 0, count);
        }

        private static Mesh Tube(int sides, int rings)
        {
            var vertices = new Vector3[(rings + 1) * sides];
            var indices = new int[rings * sides * SlotsPerQuad];
            for (var ring = 0; ring <= rings; ring++)
            {
                for (var side = 0; side < sides; side++)
                {
                    var i = ring * sides + side;
                    math.sincos(side * 2 * math.PI / sides, out var z, out var y);
                    vertices[i] = new Vector3((float)ring / rings, y, z);
                    if (ring < rings)
                    {
                        var next = ring * sides + (side + 1) % sides;
                        var offset = i * SlotsPerQuad;
                        indices[offset] = i;
                        indices[offset + 1] = next;
                        indices[offset + 2] = i + sides;
                        indices[offset + 3] = next;
                        indices[offset + 4] = next + sides;
                        indices[offset + 5] = i + sides;
                    }
                }
            }
            var mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, vertices = vertices, triangles = indices };
            mesh.UploadMeshData(true);
            return mesh;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Instance
        {
            public float4 RootLength;
            public float4 AxisRadius;
            public float4 Shape;
            public float4 WayRim;
        }
    }
}
