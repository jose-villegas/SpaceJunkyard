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
        private readonly List<float4> _bodies = new(4);
        private readonly List<float4> _sampledBodies = new(4);
        private TripPrediction _trip;
        private int _tripFrame;
        private bool _dirty;
        private float3 _sun;
        private float _range;

        internal Vector3[] Points { get; } = new Vector3[Samples];
        internal byte[] Light { get; } = new byte[Samples];
        internal byte[] Planned { get; } = new byte[Samples];
        internal float3[] Route { get; } = new float3[Samples];
        internal IReadOnlyList<float4> Bodies => _bodies;
        internal float Length { get; private set; }
        internal int TripRevision { get; private set; }
        internal OrbitShape Path { get; private set; }
        internal MapEnds Ends { get; private set; }
        internal int Revision { get; private set; }
        internal int SampleRevision { get; private set; }

        internal static void Trace(OrbitShape path, Vector3[] points)
        {
            for (var i = 0; i < Samples; i++)
            {
                points[i] = path.Point(2 * math.PI_DBL * i / Samples);
            }
        }

        internal void Begin(OrbitShape path, float3 sun, float range, MapEnds? ends = null)
        {
            var next = ends ?? new MapEnds(path.Low, path.High);
            _dirty |= next.Low != Ends.Low || next.High != Ends.High || !_sun.Equals(sun) || _range != range;
            Ends = next;
            if (!Path.SamePath(path))
            {
                _dirty = true;
                Path = path;
                Trace(path, Points);
            }
            _sun = sun;
            _range = range;
            _bodies.Clear();
        }

        internal void Include(float3 center, float radius)
        {
            _bodies.Add(new float4(center, radius));
        }

        internal void Sample(TripPrediction trip)
        {
            if (!Remember(_bodies, _sampledBodies) && !_dirty && _trip == trip && _tripFrame == trip.Revision)
            {
                return;
            }
            _dirty = false;
            _trip = trip;
            _tripFrame = trip.Revision;
            SampleRevision++;
            _blockers.Clear();
            // Both paths fit inside the larger apoapsis, except for a phasing loop.
            var reach = math.max((float)Path.High, trip.ShipPath.Reach);
            var length = math.max(math.lengthsq(_sun), 1e-12f);
            foreach (var body in _bodies)
            {
                var radius = reach + body.w;
                if (ShadowCaster.SeparationSquared(body.xyz, _sun, length) <= radius * radius)
                {
                    _blockers.Add(body);
                }
            }
            Sample();
            SampleRoute(trip.ShipPath);
        }

        // Compare positions and radii, including additions and removals during a pause.
        internal static bool Remember(List<float4> balls, List<float4> previous)
        {
            if (balls.Count != previous.Count)
            {
                previous.Clear();
                foreach (var ball in balls)
                {
                    previous.Add(ball);
                }
                return true;
            }
            var changed = false;
            for (var i = 0; i < balls.Count; i++)
            {
                if (!balls[i].Equals(previous[i]))
                {
                    previous[i] = balls[i];
                    changed = true;
                }
            }
            return changed;
        }

        private void Sample()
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

        // Stretch UVs run by distance, not time. A short burn and a long coast can have very
        // different sample spacings. Keep index zero anchored at the meeting as the line shortens.
        private void SampleRoute(TripPath path)
        {
            Length = 0;
            if (path.Count < 2)
            {
                return;
            }
            for (var i = 1; i < path.Count; i++)
            {
                Length += math.distance(path[i - 1].Local, path[i].Local);
            }
            var index = 1;
            var start = path[0].Local;
            var end = path[1].Local;
            var length = math.distance(start, end);
            var offset = 0f;
            var changed = false;
            for (var i = 0; i < Samples; i++)
            {
                var along = Length * i / (Samples - 1);
                while (along > offset + length && index + 1 < path.Count)
                {
                    offset += length;
                    start = end;
                    end = path[++index].Local;
                    length = math.distance(start, end);
                }
                var point = math.lerp(start, end, math.saturate((along - offset) / math.max(length, 1e-6f)));
                Route[i] = point;
                var value = Illuminated(point) ? byte.MaxValue : (byte)0;
                changed |= value != Planned[i];
                Planned[i] = value;
            }
            if (changed)
            {
                TripRevision++;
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
        private static readonly int Hole = Shader.PropertyToID("_Hole");
        private static readonly int Strength = Shader.PropertyToID("_Strength");
        private static readonly int Rim = Shader.PropertyToID("_Rim");
        private static readonly int Route = Shader.PropertyToID("_Route");
        private static readonly int Exposure = Shader.PropertyToID("_Exposure");
        private static readonly int ShadowTint = Shader.PropertyToID("_ShadowTint");
        private static readonly int DashCount = Shader.PropertyToID("_DashCount");
        [SerializeField] private Material _material;
        private readonly Vector3[] _points = new Vector3[OrbitExposure.Samples];
        private MaterialPropertyBlock _properties;
        private Texture2D _exposure;
        private Texture2D _planned;
        private int _tripRevision = -1;
        private int _revision = -1;
        private bool? _sunlit;
        private SalvageHudSystem _bridge;
        private LineRenderer _current;
        private LineRenderer _target;
        private LineRenderer _shipPath;
        private LineRenderer _targetPath;
        private LineRenderer _intercept;
        private Material _throughBody;
        private float _ringStrength = 1;
        private LineRenderer _direction;
        private double _targetRadius;
        private OrbitShape _path;
        private float _scale = 1;
        private float _radius = 1;
        private OrbitColors _colors;
        private Vector3 _ship;
        private Vector3 _meeting;
        private double _until;
        private bool _approaching;
        private bool _clipPending;
        private int _sample = -1;
        private Vector3 _center;

        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
            _exposure = LightMap(TextureWrapMode.Repeat);
            _planned = LightMap(TextureWrapMode.Clamp);
            _current = Line("Current orbit", CurrentWidth, true);
            _current.sortingOrder = 1;
            _target = Line("Target orbit", TargetWidth);
            _intercept = Line("Rendezvous", InterceptWidth, marker: true);
            // Depth testing is material state. Only the ring behind a body uses this copy.
            _throughBody = new Material(_material);
            _throughBody.SetInt("_DepthTest", (int)CompareFunction.Always);
            _intercept.sortingOrder = 4;
            _intercept.positionCount = 48;
            for (var i = 0; i < _intercept.positionCount; i++)
            {
                _intercept.SetPosition(i, new OrbitShape(1).Point(2 * math.PI_DBL * i / _intercept.positionCount));
            }
            _shipPath = Line("Ship path", CurrentWidth, true, route: true);
            _targetPath = Line("Target path", TargetWidth, route: true);
            _shipPath.sortingOrder = 3;
            _targetPath.sortingOrder = 2;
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
            _bridge.RingSized += ResizeRing;
            _bridge.ViewReady += ClipLines;
        }

        private void OnDisable()
        {
            _bridge.OrbitChanged -= Draw;
            _bridge.ViewScaled -= Scale;
            _bridge.RingSized -= ResizeRing;
            _bridge.ViewReady -= ClipLines;
            Draw(default, default, default);
        }

        private void OnDestroy()
        {
            Destroy(_exposure);
            Destroy(_planned);
            Destroy(_throughBody);
        }

        private static Texture2D LightMap(TextureWrapMode wrap)
        {
            return new Texture2D(OrbitExposure.Samples, 1, TextureFormat.R8, false, true)
            {
                wrapMode = wrap, filterMode = FilterMode.Bilinear
            };
        }

        private LineRenderer Line(string label, float width, bool dashed = false, bool marker = false, bool route = false)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.enabled = false;
            line.useWorldSpace = false;
            line.loop = !route;
            line.widthMultiplier = width;
            line.positionCount = OrbitExposure.Samples;
            line.textureMode = route ? LineTextureMode.Stretch : LineTextureMode.DistributePerSegment;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = _material;
            _properties.Clear();
            _properties.SetFloat(Dashed, dashed ? 1 : 0);
            _properties.SetFloat(Marker, marker ? 1 : 0);
            _properties.SetFloat(Route, route ? 1 : 0);
            if (dashed)
            {
                _properties.SetTexture(Exposure, route ? _planned : _exposure);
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
            Paint(_shipPath, Tint, colors.OrbitLine);
            Paint(_shipPath, ShadowTint, colors.Shadow);
            Paint(_targetPath, Tint, colors.TargetLine);
            Paint(_intercept, Tint, colors.TargetLine);
            Paint(_intercept, Rim, colors.Rim);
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
            if (selected && _sample == _bridge.Exposure.SampleRevision && _colors == _bridge.Colors &&
                _sunlit == _bridge.Sunlit && _center.Equals(center))
            {
                return;
            }
            _sample = selected ? _bridge.Exposure.SampleRevision : -1;
            _center = center;
            var trip = _bridge.Trip;
            var matching = selected && trip.Approaching;
            _current.enabled = selected;
            _direction.enabled = selected && !matching;
            _target.enabled = _intercept.enabled = _targetPath.enabled = _shipPath.enabled = matching;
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
            if (matching != _approaching || trip.Changed || _until != trip.UntilMeeting)
            {
                _until = trip.UntilMeeting;
                _approaching = matching;
                UpdateRoute(trip);
            }
            if (matching && _tripRevision != _bridge.Exposure.TripRevision)
            {
                _tripRevision = _bridge.Exposure.TripRevision;
                _planned.SetPixelData(_bridge.Exposure.Planned, 0);
                _planned.Apply(false);
            }
        }

        private void UpdateRoute(TripPrediction trip)
        {
            _meeting = trip.Meeting.Local;
            _clipPending = true;
            if (!_approaching)
            {
                return;
            }
            if (_targetRadius != trip.TargetRadius)
            {
                _targetRadius = trip.TargetRadius;
                OrbitExposure.Trace(new OrbitShape(_targetRadius), _points);
                _target.SetPositions(_points);
            }
            _intercept.transform.localPosition = _meeting;
            Trace(_targetPath, trip.TargetPath);
            Trace(_shipPath, trip.ShipPath);
        }

        private void Trace(LineRenderer line, TripPath path)
        {
            for (var i = 0; i < path.Count; i++)
            {
                _points[i] = path[i].Local;
            }
            line.positionCount = path.Count;
            line.SetPositions(_points);
        }

        private void ClipLines()
        {
            if (!_clipPending)
            {
                return;
            }
            _clipPending = false;
            // Cut the guides only, leaving the planet and any traffic inside the ring untouched.
            var hole = new Vector4(_meeting.x, _meeting.y, _meeting.z, _approaching ? _radius : 0);
            Clip(_current, hole, _approaching ? 0.3f : 1);
            Clip(_target, hole, 0.3f);
            Clip(_targetPath, hole, 1);
            Clip(_shipPath, hole, 1);
        }

        private void Clip(LineRenderer line, Vector4 hole, float strength)
        {
            line.GetPropertyBlock(_properties);
            _properties.SetVector(Hole, hole);
            _properties.SetFloat(Strength, strength);
            if (line == _shipPath)
            {
                _properties.SetFloat(DashCount, _bridge.Exposure.Length);
            }
            line.SetPropertyBlock(_properties);
        }

        // Also as the camera moves, before the frame is drawn.
        private void Scale(float scale)
        {
            if (scale == _scale)
            {
                return;
            }
            _scale = scale;
            _current.widthMultiplier = _shipPath.widthMultiplier = CurrentWidth * scale;
            _target.widthMultiplier = _targetPath.widthMultiplier = TargetWidth * scale;
            _direction.widthMultiplier = DirectionWidth * scale;
            _direction.transform.localScale = Vector3.one * scale;
            PlaceDirection();
        }

        private void ResizeRing(float radius, MarkReveal reveal)
        {
            var material = reveal.Behind ? _throughBody : _material;
            if (_intercept.sharedMaterial != material)
            {
                _intercept.sharedMaterial = material;
            }
            if (_ringStrength != reveal.Strength)
            {
                _ringStrength = reveal.Strength;
                _intercept.GetPropertyBlock(_properties);
                _properties.SetFloat(Strength, _ringStrength);
                _intercept.SetPropertyBlock(_properties);
            }
            if (_radius == radius)
            {
                return;
            }
            _radius = radius;
            _intercept.transform.localScale = Vector3.one * radius;
            _intercept.widthMultiplier = InterceptWidth * radius;
            _clipPending = true;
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
