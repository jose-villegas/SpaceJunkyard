using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // One orthographic workshop preview. The quad and the atlas share the same GPU field.
    [RequireComponent(typeof(MeshRenderer))]
    internal sealed class ClayProjection : MonoBehaviour
    {
        // Added to the shape of a hard piece. Matches ShipField.hlsl.
        private const float HardJoin = 8;
        // Pieces the preview draws. Matches the arrays in ShipField.hlsl.
        internal const int MostPieces = 15;
        private static readonly int Fade = Shader.PropertyToID("_Fade");

        [SerializeField, Min(1)] private float _farPixels = 192;
        [SerializeField, Min(2)] private float _nearPixels = 256;
        [SerializeField, Min(0)] private float _editDelay = 0.15f;

        private readonly Vector4[] _pieces = new Vector4[MostPieces];
        private readonly Vector4[] _rotations = new Vector4[MostPieces];
        private readonly RenderTargetIdentifier[] _targets = new RenderTargetIdentifier[2];
        private SolarLeafAuthoring[] _leaves;
        private float _deployment;
        private bool _open;
        private Material _material;
        private RenderTexture _paint;
        private RenderTexture _shape;
        private CommandBuffer _commands;
        private int _grid;
        private int _tileSize;
        private int _pass;
        private int _rows;
        private float _readyAt;
        private float _diameter;
        private int _lastPixels;
        private string _lastMode;

        internal static bool Mobile => Application.isMobilePlatform ||
            QualitySettings.names[QualitySettings.GetQualityLevel()] == "Mobile";

        private void Awake()
        {
            _leaves = GetComponentsInChildren<SolarLeafAuthoring>();
            // Odd grids keep an exact overhead view at the center on both tiers.
            var mobile = Mobile;
            _grid = mobile ? 9 : 13;
            _tileSize = mobile ? 96 : 144;
            var renderer = GetComponent<MeshRenderer>();
            _material = renderer.material;
            _material.SetFloat("_Grid", _grid);
            _material.SetFloat("_TileSize", _tileSize);
            _pass = _material.FindPass("BakeAtlas");
            // Some GLES devices can sample half floats but cannot render to them.
            if (_pass < 0 || SystemInfo.supportedRenderTargetCount < 2 ||
                !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
            {
                return;
            }
            _commands = new CommandBuffer { name = "Bake clay impostor row" };
            _paint = Atlas("Clay paint", RenderTextureFormat.ARGB32);
            _shape = Atlas("Clay normal and depth", RenderTextureFormat.ARGBHalf);
            _targets[0] = _paint;
            _targets[1] = _shape;
        }

        private void OnDestroy()
        {
            _commands?.Release();
            Destroy(_paint);
            Destroy(_shape);
            Destroy(_material);
        }

        internal void TogglePanels()
        {
            _open = !_open;
        }

        internal void ResetPanels()
        {
            _open = false;
        }

        internal void Render(Camera camera, in ClayField field, bool changed, bool dragging, Label status)
        {
            AnimatePanels();
            if (changed)
            {
                Upload(field);
                _rows = 0;
                _readyAt = Time.unscaledTime + _editDelay;
            }
            if (_commands != null && PrepareAtlas() && _rows < _grid && !dragging && Time.unscaledTime >= _readyAt)
            {
                BakeRow();
            }

            var pixels = camera.pixelHeight * _diameter / (2 * camera.orthographicSize);
            var near = Mathf.Max(_nearPixels, _farPixels + 1);
            var fade = _rows == _grid ? Mathf.InverseLerp(near, _farPixels, pixels) : 0;
            _material.SetFloat(Fade, fade);
            ShowMode(status, Mathf.RoundToInt(pixels), fade);
        }

        private void AnimatePanels()
        {
            var step = Time.unscaledDeltaTime / CollectorAuthoring.DefaultFoldSeconds;
            var next = Mathf.MoveTowards(_deployment, _open ? 1 : 0, step);
            if (next == _deployment)
            {
                return;
            }
            _deployment = next;
            foreach (var leaf in _leaves)
            {
                leaf.Preview(next);
            }
        }

        private bool PrepareAtlas()
        {
            if (_paint.IsCreated() && _shape.IsCreated())
            {
                return true;
            }
            _rows = 0;
            if (!_paint.Create() || !_shape.Create())
            {
                _commands.Release();
                _commands = null;
                _paint.Release();
                _shape.Release();
                return false;
            }
            _material.SetTexture("_PaintAtlas", _paint);
            _material.SetTexture("_ShapeAtlas", _shape);
            return true;
        }

        private RenderTexture Atlas(string label, RenderTextureFormat format)
        {
            var size = _grid * _tileSize;
            return new RenderTexture(size, size, 0, format, RenderTextureReadWrite.Linear)
            {
                name = label, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
        }

        private void Upload(in ClayField field)
        {
            // A conservative sphere for the proxy, and the longest layout axis for LOD.
            var radius = field.Reach();
            var bounds = new Bounds(new Vector3(-0.12f, 0.75f, 0), new Vector3(4.3f, 3.6f, 2.54f));
            for (var i = 0; i < field.Pieces.Length; i++)
            {
                var part = field.Pieces[i];
                Vector3 p = part.Center;
                _pieces[i] = new Vector4(p.x, p.y, p.z, PartTable.Row(part.Part).Paint + (part.Hard ? HardJoin : 0));
                _rotations[i] = part.Rotation.value;
                Vector3 extent = part.Extents();
                bounds.Encapsulate(p - extent);
                bounds.Encapsulate(p + extent);
            }
            _diameter = Mathf.Max(bounds.size.x, bounds.size.z);
            _material.SetFloat("_Radius", radius + 0.08f);
            _material.SetVectorArray("_Pieces", _pieces);
            _material.SetVectorArray("_Rotations", _rotations);
            _material.SetFloat("_Count", field.Pieces.Length);
            _material.SetFloat("_Blend", field.Blend);
            GetComponent<MeshRenderer>().localBounds = new Bounds(Vector3.zero, Vector3.one * (2 * radius + 0.16f));
        }

        private void BakeRow()
        {
            // GPU queue order guarantees the last row is written before the first atlas draw.
            _commands.Clear();
            _commands.SetRenderTarget(_targets, _targets[0]);
            _commands.SetViewport(new Rect(0, _rows * _tileSize, _paint.width, _tileSize));
            _commands.DrawProcedural(Matrix4x4.identity, _material, _pass, MeshTopology.Triangles, 3);
            Graphics.ExecuteCommandBuffer(_commands);
            _rows++;
        }

        private void ShowMode(Label status, int pixels, float fade)
        {
            var mode = _commands != null && _rows < _grid ? "Live SDF • updating atlas" :
                fade == 1 ? "Octahedral impostor" : fade == 0 ? "Direct SDF" : "Dithered transition";
            if (_lastPixels == pixels && _lastMode == mode)
            {
                return;
            }
            _lastPixels = pixels;
            _lastMode = mode;
            status.text = $"{mode}    /    {pixels} px";
        }
    }
}
