using SpaceJunkyard.World.Dynamics.Orbiting;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    internal sealed class OrbitGuide : MonoBehaviour
    {
        private const int Samples = 256;
        private static readonly int Tint = Shader.PropertyToID("_Tint");
        private static readonly int Dashed = Shader.PropertyToID("_Dashed");
        private static readonly int Marker = Shader.PropertyToID("_Marker");
        [SerializeField] private Material _material;
        [SerializeField] private Color _currentColor = new(0.43f, 0.94f, 0.94f, 0.86f);
        [SerializeField] private Color _targetColor = new(1, 0.76f, 0.36f, 0.95f);
        private readonly Vector3[] _points = new Vector3[Samples];
        private SalvageHudSystem _bridge;
        private LineRenderer _current;
        private LineRenderer _target;
        private LineRenderer _intercept;
        private LineRenderer _direction;
        private double _radius;
        private OrbitTransfer _path;

        private void Awake()
        {
            _current = Line("Current orbit", _currentColor, 0.16f, true);
            _current.sortingOrder = 1;
            _target = Line("Target orbit", _targetColor, 0.13f);
            _intercept = Line("Rendezvous", _targetColor, 0.32f, marker: true);
            _intercept.sortingOrder = 3;
            _intercept.positionCount = 4;
            _intercept.SetPositions(new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left });
            _direction = Line("Direction of travel", _currentColor, 0.19f);
            _direction.sortingOrder = 2;
            _direction.loop = false;
            _direction.positionCount = 3;
            _direction.SetPositions(new[] { new Vector3(-0.4f, 0, 0.32f), Vector3.zero, new Vector3(-0.4f, 0, -0.32f) });
        }

        private void OnEnable()
        {
            _bridge = Unity.Entities.World.DefaultGameObjectInjectionWorld.GetExistingSystemManaged<SalvageHudSystem>();
            _bridge.OrbitChanged += Draw;
        }

        private void OnDisable()
        {
            _bridge.OrbitChanged -= Draw;
            Draw(default, default, default);
        }

        private LineRenderer Line(string label, Color color, float width, bool dashed = false, bool marker = false)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.enabled = false;
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = width;
            line.positionCount = Samples;
            line.textureMode = LineTextureMode.Tile;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = _material;
            var properties = new MaterialPropertyBlock();
            properties.SetColor(Tint, color);
            properties.SetFloat(Dashed, dashed ? 1 : 0);
            properties.SetFloat(Marker, marker ? 1 : 0);
            line.SetPropertyBlock(properties);
            return line;
        }

        private void Draw(Vector3 center, Orbiter ship, OrbitTransfer flight)
        {
            var selected = ship.Radius > 0;
            var matching = flight.Remaining > 0;
            _current.enabled = _direction.enabled = selected;
            _target.enabled = _intercept.enabled = matching;
            if (!selected)
            {
                return;
            }

            transform.position = center;
            var direction = Quaternion.Euler(0, (float)math.degrees(flight.Heading), 0);
            _direction.transform.localRotation = direction;
            _direction.transform.localPosition = (Vector3)ship.CalculateCurrentEllipticalPosition(default)
                + direction * Vector3.right * 2;

            // Rebuild the curves only at a burn or a change of plan.
            var radius = matching && !flight.Coasting ? 0 : ship.Radius;
            var path = matching ? flight : default;
            if (_radius == radius && _path.SamePath(path))
            {
                return;
            }
            _radius = radius;
            _path = path;
            SetOrbit(_current, radius, flight);
            if (matching)
            {
                var arrival = flight.Arrival;
                SetOrbit(_target, arrival.Radius, default);
                _intercept.transform.localPosition = arrival.CalculateCurrentEllipticalPosition(default);
            }
        }

        private void SetOrbit(LineRenderer line, double radius, OrbitTransfer flight)
        {
            for (var i = 0; i < Samples; i++)
            {
                var anomaly = 2 * math.PI_DBL * i / Samples;
                var point = radius > 0 ? new Orbiter(radius, anomaly) : flight.AtEccentricAnomaly(anomaly);
                _points[i] = point.CalculateCurrentEllipticalPosition(default);
            }
            line.SetPositions(_points);
        }
    }
}
