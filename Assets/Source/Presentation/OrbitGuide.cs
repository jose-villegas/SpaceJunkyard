using System.Collections.Generic;
using SpaceJunkyard.World.Astronomical;
using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    // Both guides index the same snapshot by eccentric anomaly, including during a burn.
    internal sealed class OrbitExposure
    {
        internal const int Samples = 256;
        private readonly List<float4> _blockers = new(4);
        private float3 _sun;
        private float _range;

        internal Vector3[] Points { get; } = new Vector3[Samples];
        internal byte[] Light { get; } = new byte[Samples];
        internal OrbitShape Path { get; private set; }
        internal MapEnds Ends { get; private set; }
        internal int Revision { get; private set; }

        internal static void Trace(OrbitShape path, Vector3[] points)
        {
            for (var i = 0; i < Samples; i++)
            {
                points[i] = path.Point(2 * math.PI_DBL * i / Samples);
            }
        }

        internal void Begin(OrbitShape path, float3 sun, float range, MapEnds? ends = null)
        {
            Ends = ends ?? new MapEnds(path.Low, path.High);
            if (!Path.SamePath(path))
            {
                Path = path;
                Trace(path, Points);
            }
            _sun = sun;
            _range = range;
            _blockers.Clear();
        }

        internal void Include(float3 center, float radius)
        {
            // Every ray from the orbit lies within one apoapsis of the center-to-Sun segment.
            var reach = (float)Path.High + radius;
            if (ShadowCaster.SeparationSquared(center, _sun, math.max(math.lengthsq(_sun), 1e-12f)) <= reach * reach)
            {
                _blockers.Add(new float4(center, radius));
            }
        }

        internal void Sample()
        {
            var changed = false;
            for (var i = 0; i < Samples; i++)
            {
                var value = Illuminated(Points[i]) ? byte.MaxValue : (byte)0;
                changed |= Light[i] != value;
                Light[i] = value;
            }
            if (changed)
            {
                Revision++;
            }
        }

        private bool Illuminated(float3 point)
        {
            var ray = _sun - point;
            var distance = math.lengthsq(ray);
            if (_range <= 0 || distance > _range * _range)
            {
                return false;
            }
            foreach (var blocker in _blockers)
            {
                if (distance > 0 && ShadowCaster.SeparationSquared(blocker.xyz - point, ray, distance) < blocker.w * blocker.w)
                {
                    return false;
                }
            }
            return true;
        }
    }

    internal sealed class OrbitGuide : MonoBehaviour
    {
        // Widths in the usual view. They grow and shrink with the zoom so that they look the same on screen.
        private const float CurrentWidth = 0.16f;
        private const float TargetWidth = 0.13f;
        private const float InterceptWidth = 0.32f;
        private const float DirectionWidth = 0.19f;
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Dashed = Shader.PropertyToID("_Dashed");
        private static readonly int Marker = Shader.PropertyToID("_Marker");
        private static readonly int Exposure = Shader.PropertyToID("_Exposure");
        private static readonly int ShadowTint = Shader.PropertyToID("_ShadowTint");
        private static readonly int DashCount = Shader.PropertyToID("_DashCount");
        [SerializeField] private Material _material;
        private readonly Vector3[] _points = new Vector3[OrbitExposure.Samples];
        private MaterialPropertyBlock _properties;
        private Texture2D _exposure;
        private int _revision = -1;
        private bool? _sunlit;
        private SalvageHudSystem _bridge;
        private LineRenderer _current;
        private LineRenderer _target;
        private LineRenderer _intercept;
        private LineRenderer _direction;
        private double _targetRadius;
        private OrbitShape _path;
        private float _scale = 1;
        private OrbitColors _colors;
        private Vector3 _ship;

        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
            _exposure = new Texture2D(OrbitExposure.Samples, 1, TextureFormat.R8, false, true)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            _current = Line("Current orbit", CurrentWidth, true);
            _current.sortingOrder = 1;
            _target = Line("Target orbit", TargetWidth);
            _intercept = Line("Rendezvous", InterceptWidth, marker: true);
            _intercept.sortingOrder = 3;
            _intercept.positionCount = 4;
            _intercept.SetPositions(new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left });
            _direction = Line("Direction of travel", DirectionWidth);
            _direction.sortingOrder = 2;
            _direction.loop = false;
            _direction.positionCount = 3;
            _direction.SetPositions(new[] { new Vector3(-0.4f, 0, 0.32f), Vector3.zero, new Vector3(-0.4f, 0, -0.32f) });
        }

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            _bridge.OrbitChanged += Draw;
            _bridge.ViewScaled += Scale;
        }

        private void OnDisable()
        {
            _bridge.OrbitChanged -= Draw;
            _bridge.ViewScaled -= Scale;
            Draw(default, default, default);
        }

        private void OnDestroy()
        {
            Destroy(_exposure);
        }

        private LineRenderer Line(string label, float width, bool dashed = false, bool marker = false)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.enabled = false;
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.positionCount = OrbitExposure.Samples;
            line.textureMode = LineTextureMode.DistributePerSegment;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = _material;
            _properties.Clear();
            _properties.SetFloat(Dashed, dashed ? 1 : 0);
            _properties.SetFloat(Marker, marker ? 1 : 0);
            if (dashed)
            {
                _properties.SetTexture(Exposure, _exposure);
            }
            line.SetPropertyBlock(_properties);
            return line;
        }

        private void Paint(OrbitColors colors)
        {
            _colors = colors;
            Paint(_current, Tint, colors.OrbitLine);
            Paint(_current, ShadowTint, colors.Shadow);
            Paint(_target, Tint, colors.TargetLine);
            Paint(_intercept, Tint, colors.TargetLine);
            _sunlit = null;
        }

        private void Paint(LineRenderer line, int part, Color color)
        {
            line.GetPropertyBlock(_properties);
            _properties.SetColor(part, color);
            line.SetPropertyBlock(_properties);
        }

        private void Draw(Vector3 center, Orbiter ship, OrbitTransfer flight)
        {
            // The colours come with the style sheets of the screen, and before them there is nothing to show.
            var selected = ship.Radius > 0 && _bridge.Colors != null;
            var matching = selected && flight.Remaining > 0;
            _current.enabled = _direction.enabled = selected;
            _target.enabled = matching;
            _intercept.enabled = matching && !flight.Circularizing;
            if (!selected)
            {
                return;
            }

            if (_colors != _bridge.Colors)
            {
                Paint(_bridge.Colors);
            }
            transform.position = center;
            _direction.transform.localRotation = Quaternion.Euler(0, (float)math.degrees(flight.Heading), 0);
            _ship = ship.CalculateCurrentEllipticalPosition(default);
            Scale(_bridge.ViewScale);
            PlaceDirection();

            UpdateCurrent(_bridge.Exposure);
            if (matching)
            {
                var arrival = flight.Arrival;
                if (_targetRadius != arrival.Radius)
                {
                    _targetRadius = arrival.Radius;
                    OrbitExposure.Trace(new OrbitShape(_targetRadius), _points);
                    _target.SetPositions(_points);
                }
                _intercept.transform.localPosition = arrival.CalculateCurrentEllipticalPosition(default);
            }
        }

        // Also as the camera moves, before the frame is drawn.
        private void Scale(float scale)
        {
            if (scale == _scale)
            {
                return;
            }
            _scale = scale;
            _current.widthMultiplier = CurrentWidth * scale;
            _target.widthMultiplier = TargetWidth * scale;
            _intercept.widthMultiplier = InterceptWidth * scale;
            _direction.widthMultiplier = DirectionWidth * scale;
            _intercept.transform.localScale = _direction.transform.localScale = Vector3.one * scale;
            PlaceDirection();
        }

        // The chevron rides just ahead of the ship, the same distance on screen at every zoom.
        private void PlaceDirection()
        {
            var direction = _direction.transform;
            direction.localPosition = _ship + direction.localRotation * Vector3.right * (2 * _scale);
        }

        private void UpdateCurrent(OrbitExposure exposure)
        {
            if (!_path.SamePath(exposure.Path))
            {
                _path = exposure.Path;
                _current.SetPositions(exposure.Points);
                _current.GetPropertyBlock(_properties);
                _properties.SetFloat(DashCount, (float)math.round(math.PI_DBL * (_path.Low + _path.High)));
                _current.SetPropertyBlock(_properties);
            }
            if (_revision != exposure.Revision)
            {
                _revision = exposure.Revision;
                _exposure.SetPixelData(exposure.Light, 0);
                _exposure.Apply(false);
            }
            if (_sunlit != _bridge.Sunlit)
            {
                _sunlit = _bridge.Sunlit;
                Paint(_direction, Tint, _bridge.Sunlit ? _colors.OrbitLine : _colors.Shadow);
            }
        }
    }
}
