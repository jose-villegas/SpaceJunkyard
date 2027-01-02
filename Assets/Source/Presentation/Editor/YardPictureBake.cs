using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using SpaceJunkyard.Presentation.Yard;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using Debug = UnityEngine.Debug;

namespace SpaceJunkyard.Presentation.Editor
{
    // What light goes through in a yard, as the tracing needs it. Without Air and Clay it only meets surfaces.
    internal readonly struct YardMedia
    {
        internal readonly float3 Low, High;
        internal readonly float Turn, Scattering, Absorption, Forward;
        internal readonly float3 Clay;
        // Radius of the shell around the ship without dust and where the dust is full, and the same above the deck.
        internal readonly float2 Shell;
        internal readonly float Fade;

        internal YardMedia(float3 low, float3 high, float turn, float scattering, float absorption, float forward,
            float3 clay = default, float2 shell = default, float fade = 0) =>
            (Low, High, Turn, Scattering, Absorption, Forward, Clay, Shell, Fade) =
            (low, high, turn, scattering, absorption, forward, clay, shell, fade);

        internal YardMedia(YardDefinition yard)
        {
            this = default;
            Turn = YardCheck.ViewTurn(yard);
            if (yard.Clay != null)
            {
                Clay = YardCheck.ClayPath(yard.Clay);
            }
            if (yard.Air != null)
            {
                (Low, High) = YardCheck.AirBox(yard.Air);
                var room = YardCheck.ShipRoom(yard);
                (Shell, Fade) = (new float2(room, room + (float)yard.Air.ShipFade), (float)yard.Air.DeckFade);
                (Scattering, Absorption, Forward) = ((float)yard.Air.Scattering, (float)yard.Air.Absorption, (float)yard.Air.Forward);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct YardSavedPixel
    {
        internal float4 Light;
        internal float Key, SquaredLight;
        internal uint Seed;
        internal float Lost, Transport;
        internal float3 Emission, Paint, Face;
        internal float Over;
    }

    // One picture at a time. A small readback fences each tile before another can be submitted.
    internal sealed class YardPictureBake : IDisposable
    {
        internal const int AverageSamples = 100;
        private const int Group = 64;
        internal const int TileWidth = 128;
        internal const int TileHeight = 64;
        // The size of PathWork in YardTrace.compute. With another one the paths come back as nonsense, which YardAirTests shows.
        internal const int PathStride = 312;
        private const int PathBatch = 8;
        // Traced together at most. Cheap places must not grow the work until the next dense one takes far too long.
        private const int MostTiles = 4;
        private const string Pilot = "pilot";
        private const string Final = "final";
        private const string TileSeparator = " + ";
        private const int TransferBytes = 256 * 1024;
        private const int PackGroups = 128;
        private const int PreviewSamples = 8;
        private const int PilotSamples = 8;
        private const int BaseSamples = 80;
        private const int MaximumSamples = 400;
        private const int SampleStep = 8;
        private const int BudgetSearchSteps = 16;
        private const float PilotShare = 1f / 8;
        private const float TargetDeviation = 2.5f / 255;
        private const float Far = 240;
        private const int HalfArea = 4;
        private const string PathKernel = "Path";
        private const string NoiseKernel = "Noise";
        private const string ColorKernel = "Color";
        private const string KeyKernel = "Key";
        private const string PrintsTexture = "prints";
        private const string GridLow = "gridLow";
        private const string Keys = "keys";
        private const string Overheads = "overheads";
        private const string Dimensions = "dimensions";
        private const string Lamps = "lamps";
        private const string Forward = "forward";
        private const string MiddleHeight = "middleHeight";
        private const string Up = "up";
        private const string FarDistance = "farDistance";
        private const string Camera = "camera";
        private const string Width = "width";
        private const string Height = "height";
        private const string PrintSide = "printSide";
        private const string AirLow = "airLow";
        private const string AirHigh = "airHigh";
        private const string AirTurn = "airTurn";
        private const string AirScattering = "airScattering";
        private const string AirAbsorption = "airAbsorption";
        private const string AirForward = "airForward";
        private const string ClayPath = "clayPath";
        private const string AirShell = "airShell";
        private const string AirFade = "airFade";
        private const string GlowRays = "glowRays";
        private const string GlowCount = "glowCount";
        private const string PixelStart = "pixelStart";
        private const string PixelCount = "pixelCount";
        private const string SampleStart = "sampleStart";
        private const string SampleCount = "sampleCount";
        private const string ResumePaths = "resumePaths";
        private const string WorkStart = "workStart";
        private const string TileWide = "tileWide";
        private const string TileHigh = "tileHigh";
        private const string PilotCount = "pilotSamples";
        private const string PilotWeight = "pilotShare";
        private const string SampleWeight = "sampleWeight";
        private const uint AlphaMask = 0xff000000;
        private const uint EmptySky = 1;
        private const uint KeyWritten = 1 << 16;
        // Above the share of the key.
        private const int OverShift = 8;
        private const string PictureBuffer = "picture";
        private const string ColorBuffer = "colors";
        private const string KeyBuffer = "shares";
        private const string LossBuffer = "losses";
        private const string NoiseBuffer = "tileNoise";
        private const string PreviewFlag = "preview";
        private const string CleanedBuffer = "cleaned";
        private const string DenoisedFlag = "denoised";
        private const string ActivePaths = "activePaths";
        private const string Unfinished = "unfinished";
        private const string OpenTiles = "openTiles";
        private readonly List<GraphicsBuffer> _owned = new();
        private readonly ComputeShader _shader;
        private readonly YardGpuPacer _pacer;
        private readonly YardTileCheckpoint _checkpoint;
        private readonly int _width, _height, _tile, _tileCount, _pixelStride;
        private readonly bool _preview, _keepKey, _keepOver;
        private readonly int _trace, _noise, _color, _key;
        private readonly GraphicsBuffer _picture, _colors, _shares, _losses, _variance, _unfinished, _active, _open, _cleaned;

        internal byte[] Color { get; private set; }
        internal byte[] Key { get; private set; }
        // The share of the light from above. None without one.
        internal byte[] Over { get; private set; }
        // The same before the denoiser.
        internal byte[] RawColor { get; private set; }
        internal byte[] RawKey { get; private set; }
        internal byte[] RawOver { get; private set; }
        internal int TileCount => _tileCount;
        // The share of the sampled light that the limiter took away. Emitters that a pixel sees directly do not count.
        internal double Lost { get; private set; }

        internal YardPictureBake(ComputeShader shader, YardBuffers yard, Texture prints, YardMedia media, Vector4 window, Vector2Int size,
            bool preview, bool keepKey, YardGpuPacer pacer, YardTileCheckpoint checkpoint)
        {
            (_shader, _pacer, _checkpoint) = (shader, pacer, checkpoint);
            (_width, _height, _preview, _keepKey, _keepOver) = (size.x, size.y, preview, keepKey, keepKey && yard.Overheads > 0);
            _tile = TileWidth * TileHeight;
            _tileCount = _width * _height / _tile;
            _pixelStride = Marshal.SizeOf<YardSavedPixel>();
            try
            {
                var pixels = _width * _height;
                _picture = Allocate(pixels, _pixelStride);
                _unfinished = Allocate(MostTiles * _tile, PathStride);
                _active = Allocate(MostTiles * _tile / Group, sizeof(uint));
                _open = Allocate(_tileCount, sizeof(uint));
                _colors = Allocate(pixels, sizeof(uint));
                _shares = Allocate(keepKey ? pixels / HalfArea : 1, sizeof(uint));
                _losses = Allocate((pixels + Group - 1) / Group, Marshal.SizeOf<float2>());
                _variance = Allocate(_tileCount, sizeof(float));
                _cleaned = Allocate(preview ? 1 : pixels, Marshal.SizeOf<YardLitPixel>());
                _trace = shader.FindKernel(PathKernel);
                _noise = shader.FindKernel(NoiseKernel);
                _color = shader.FindKernel(ColorKernel);
                _key = shader.FindKernel(KeyKernel);
                yard.Bind(shader, _trace);
                shader.SetTexture(_trace, PrintsTexture, prints);
                SetScene(yard, prints.width, window);
                SetMedia(shader, media, yard.Glows, true);
                BindKernels();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static YardTileCheckpoint Checkpoint(string folder, string source, string picture) =>
            new(folder, source, picture, TileWidth * TileHeight);

        internal IEnumerable<YardGpuWork> Render()
        {
            foreach (var request in Spared(WarmUp().Concat(_preview ? Preview() : Bake()).Concat(PackPictures())))
            {
                yield return request;
            }
            if (_preview)
            {
                yield break;
            }
            (RawColor, RawKey, RawOver) = (Color, Key, Over);
            foreach (var request in Spared(Denoise().Concat(PackPictures())))
            {
                yield return request;
            }
        }

        // After a slow step the card is asked for nothing until it answers quickly. Only then the work goes on.
        private IEnumerable<YardGpuWork> Spared(IEnumerable<YardGpuWork> work)
        {
            foreach (var request in work)
            {
                yield return request;
                while (_pacer.Asks)
                {
                    _shader.SetInt(PixelCount, 0);
                    yield return Dispatch(_trace, 1, _active, _active.stride, 0, YardGpuStage.Empty, 1);
                }
            }
        }

        private IEnumerable<YardGpuWork> PackPictures()
        {
            var pixels = _width * _height;
            foreach (var request in Pack(_color, YardGpuStage.Color, _losses, pixels))
            {
                yield return request;
            }
            var totals = new float2[pixels / Group];
            foreach (var request in Download(_losses, totals, Marshal.SizeOf<float2>()))
            {
                yield return request;
            }
            MeasureLoss(totals);
            var rgba = new uint[pixels];
            foreach (var request in Download(_colors, rgba, sizeof(uint)))
            {
                yield return request;
            }
            CheckColor(rgba);
            if (_preview)
            {
                for (var i = 0; i < rgba.Length; ++i)
                {
                    rgba[i] |= AlphaMask;
                }
            }
            Color = ImageConversion.EncodeArrayToPNG(rgba, GraphicsFormat.R8G8B8A8_UNorm, (uint)_width, (uint)_height);
            if (_keepKey)
            {
                foreach (var request in Pack(_key, YardGpuStage.Key, _shares, pixels / HalfArea))
                {
                    yield return request;
                }
                var words = new uint[pixels / HalfArea];
                foreach (var request in Download(_shares, words, sizeof(uint)))
                {
                    yield return request;
                }
                CheckKey(words);
                Key = Share(words, 0);
                Over = _keepOver ? Share(words, OverShift) : null;
            }
        }

        private byte[] Share(uint[] words, int shift)
        {
            var bytes = Array.ConvertAll(words, word => (byte)(word >> shift));
            return ImageConversion.EncodeArrayToPNG(bytes, GraphicsFormat.R8_UNorm, (uint)(_width / 2), (uint)(_height / 2));
        }

        // Takes the grain out of the light and of the parts of it that the ship can take away, apart from the lamps one sees directly.
        private IEnumerable<YardGpuWork> Denoise()
        {
            using var layers = new YardDenoiser(new Vector2Int(_width, _height), _keepKey, _keepOver);
            var step = TransferBytes / _pixelStride;
            for (var first = 0; first < _picture.count; first += step)
            {
                var start = first;
                yield return Read(_picture, math.min(step, _picture.count - start) * _pixelStride, start * _pixelStride, Stopwatch.GetTimestamp(), request =>
                {
                    var pixels = request.GetData<YardSavedPixel>();
                    for (var i = 0; i < pixels.Length; ++i)
                    {
                        layers.Put(PlaceOf(start + i), pixels[i]);
                    }
                });
            }
            layers.Clean();
            var tile = new YardLitPixel[_tile];
            for (var first = 0; first < _cleaned.count; first += _tile)
            {
                var started = Stopwatch.GetTimestamp();
                for (var i = 0; i < _tile; ++i)
                {
                    tile[i] = layers.Take(PlaceOf(first + i));
                }
                _cleaned.SetData(tile, 0, first, _tile);
                yield return Read(_cleaned, _cleaned.stride, first * _cleaned.stride, started);
            }
            _shader.SetInt(DenoisedFlag, 1);
        }

        // The pixels lie tile by tile, as tilePixel in YardTrace.hlsl says. This is the place in rows over the whole picture.
        private int PlaceOf(int index)
        {
            var (tile, pixel) = (index / _tile, index % _tile);
            var across = _width / TileWidth;
            return (tile / across * TileHeight + pixel / TileWidth) * _width + tile % across * TileWidth + pixel % TileWidth;
        }

        // Unity and the driver may compile a kernel at its first dispatch. Without pixels that time is not taken for a slow card.
        private IEnumerable<YardGpuWork> WarmUp()
        {
            _shader.SetInt(PixelStart, 0);
            _shader.SetInt(PixelCount, 0);
            yield return Dispatch(_trace, 1, _active, _active.stride, 0, YardGpuStage.Warm, 1);
            yield return Dispatch(_noise, 1, _variance, _variance.stride, 0, YardGpuStage.Warm, 1);
            yield return Dispatch(_color, 1, _losses, _losses.stride, 0, YardGpuStage.Warm, 1);
            yield return Dispatch(_key, 1, _shares, _shares.stride, 0, YardGpuStage.Warm, 1);
        }

        // The kernels mark every pixel they write from a traced one. A lost device leaves some without the mark.
        internal static void CheckColor(uint[] rgba)
        {
            if (Array.IndexOf(rgba, 0u) >= 0 || !Array.Exists(rgba, pixel => (pixel & AlphaMask) != 0))
            {
                throw new InvalidOperationException("The GPU returned a yard picture with empty places. Nothing was replaced.");
            }
            for (var i = 0; i < rgba.Length; ++i)
            {
                rgba[i] = rgba[i] == EmptySky ? 0 : rgba[i];
            }
        }

        internal static void CheckKey(uint[] shares)
        {
            if (Array.Exists(shares, share => (share & KeyWritten) == 0) || !Array.Exists(shares, share => (share & byte.MaxValue) != 0))
            {
                throw new InvalidOperationException("The GPU returned a lamp map with empty places. Nothing was replaced.");
            }
        }

        private IEnumerable<YardGpuWork> Preview()
        {
            foreach (var request in TraceTiles(Enumerable.Repeat(PreviewSamples, _tileCount).ToArray(), 0))
            {
                yield return request;
            }
        }

        private IEnumerable<YardGpuWork> Bake()
        {
            foreach (var request in TraceTiles(Enumerable.Repeat(PilotSamples, _tileCount).ToArray(), 0))
            {
                yield return request;
            }
            Debug.Log("Yard sampling pilot complete.");
            var variance = new float[_tileCount];
            for (var tile = 0; tile < _tileCount;)
            {
                var start = tile;
                var count = _pacer.Units(YardGpuStage.Noise, math.min(PackGroups, _tileCount - tile));
                _shader.SetInt(PixelStart, start);
                yield return Dispatch(_noise, count, _variance, count * sizeof(float), start * sizeof(float),
                    YardGpuStage.Noise, count, request => Copy(request, variance, start));
                tile += count;
            }
            var counts = SampleBudget(variance);
            Debug.Log("Yard sampling variance read back; starting the final path pass.");
            foreach (var request in TraceTiles(counts, PilotSamples))
            {
                yield return request;
            }
            Debug.Log($"Yard sampling: {counts.Average():F1} paths per pixel on average, {counts.Max()} in the noisiest tiles.");
        }

        // All tiles that are not saved yet, those with equally many paths together. Few pixels would leave the card waiting: each
        // dispatch takes as long as its longest path, however many others are traced beside it.
        private IEnumerable<YardGpuWork> TraceTiles(int[] ends, int start)
        {
            var pilot = start == 0;
            var open = new List<int>(ends.Length);
            for (var tile = 0; tile < ends.Length; ++tile)
            {
                var saved = _checkpoint?.Read(pilot, tile, ends[tile]);
                if (saved == null)
                {
                    open.Add(tile);
                    continue;
                }
                var started = Stopwatch.GetTimestamp();
                _picture.SetData(saved, 0, tile * _tile, saved.Length);
                yield return Read(_picture, _pixelStride, tile * _tile * _pixelStride, started);
            }
            if (open.Count == 0)
            {
                yield break;
            }
            // Keeps the order of the picture among equals.
            var order = open.OrderBy(tile => ends[tile]).ToArray();
            _open.SetData(order);
            for (var first = 0; first < order.Length;)
            {
                var end = ends[order[first]];
                var count = 1;
                while (count < MostTiles && first + count < order.Length && ends[order[first + count]] == end)
                {
                    ++count;
                }
                _pacer.Enter($"{(pilot ? Pilot : Final)} tile {string.Join(TileSeparator, order.Skip(first).Take(count))} of {_tileCount}");
                foreach (var request in TraceTogether(first * _tile, count * _tile, start, end))
                {
                    yield return request;
                }
                for (var i = first; i < first + count && _checkpoint != null; ++i)
                {
                    var tile = order[i];
                    yield return Read(_picture, _tile * _pixelStride, tile * _tile * _pixelStride, Stopwatch.GetTimestamp(),
                        request => _checkpoint.Save(pilot, tile, end, request.GetData<YardSavedPixel>().ToArray()));
                }
                first += count;
            }
        }

        private IEnumerable<YardGpuWork> TraceTogether(int first, int pixels, int start, int end)
        {
            // The pilot always has the same share. Its result cannot acquire more weight by asking for fewer paths.
            _shader.SetFloat(SampleWeight, _preview ? 1f / PreviewSamples : start == 0 ? PilotShare / PilotSamples : (1 - PilotShare) / (end - start));
            // The size is measured anew for every few paths, so a slow place shrinks the work while it is still being traced.
            for (var sample = start; sample < end; sample += PathBatch)
            {
                for (var offset = 0; offset < pixels;)
                {
                    var count = _pacer.Units(YardGpuStage.Trace, pixels - offset);
                    foreach (var request in TraceSlice(first, offset, count, sample, math.min(PathBatch, end - sample)))
                    {
                        yield return request;
                    }
                    offset += count;
                }
            }
        }

        private IEnumerable<YardGpuWork> TraceSlice(int first, int offset, int count, int sample, int samples)
        {
            _shader.SetInt(SampleStart, sample);
            _shader.SetInt(SampleCount, samples);
            var active = true;
            foreach (var (lane, piece, begun) in Pieces(_pacer, count, () => active))
            {
                var groups = (piece + Group - 1) / Group;
                _shader.SetInt(PixelStart, first + offset + lane);
                _shader.SetInt(PixelCount, piece);
                _shader.SetInt(WorkStart, lane);
                _shader.SetInt(ResumePaths, begun ? 1 : 0);
                yield return Dispatch(_trace, groups, _active, groups * sizeof(uint), 0,
                    YardGpuStage.Trace, piece, request =>
                    {
                        active = StillTracing(request);
                        if (!active)
                        {
                            _pacer.CountPaths(piece * samples);
                        }
                    }, offset + lane);
            }
        }

        // The steps until all paths of these pixels are done. The first one begins them all. Once a step was slow, the pixels
        // that are left go on in smaller pieces, each from where its paths are.
        internal static IEnumerable<(int Lane, int Count, bool Begun)> Pieces(YardGpuPacer pacer, int count, Func<bool> active)
        {
            var begun = false;
            for (var lane = 0; lane < count;)
            {
                var piece = begun ? pacer.Units(YardGpuStage.Trace, count - lane) : count;
                do
                {
                    yield return (lane, piece, begun);
                    begun = true;
                }
                while (active() && piece <= pacer.Most);
                lane += active() ? 0 : piece;
            }
        }

        private static bool StillTracing(AsyncGPUReadbackRequest request)
        {
            foreach (var count in request.GetData<uint>())
            {
                if (count != 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static int[] SampleBudget(float[] variance)
        {
            var target = TargetDeviation * TargetDeviation;
            var upper = target;
            foreach (var value in variance)
            {
                upper = math.max(upper, value / BaseSamples);
            }
            var counts = new int[variance.Length];
            // Raise the acceptable variance only if the scene would exceed the average-work budget.
            for (var search = 0; search < BudgetSearchSteps; ++search)
            {
                var mid = (target + upper) * .5f;
                var sum = FillCounts(variance, counts, mid);
                if (sum > AverageSamples * counts.Length)
                {
                    target = mid;
                }
                else
                {
                    upper = mid;
                }
            }
            FillCounts(variance, counts, upper);
            return counts;
        }

        private static int FillCounts(float[] variance, int[] counts, float target)
        {
            var total = 0;
            for (var i = 0; i < counts.Length; ++i)
            {
                var estimate = math.min(variance[i] / target, MaximumSamples);
                var rounded = (int)math.ceil(estimate / SampleStep) * SampleStep;
                counts[i] = math.max(BaseSamples, rounded);
                total += counts[i];
            }
            return total;
        }

        public void Dispose()
        {
            foreach (var buffer in _owned)
            {
                buffer.Dispose();
            }
            _owned.Clear();
        }

        private IEnumerable<YardGpuWork> Pack(int kernel, YardGpuStage stage, GraphicsBuffer output, int pixels)
        {
            for (var first = 0; first < pixels;)
            {
                var groups = _pacer.Units(stage, math.min(PackGroups, (pixels - first) / Group));
                var count = groups * Group;
                _shader.SetInt(PixelStart, first);
                _shader.SetInt(PixelCount, count);
                var word = stage == YardGpuStage.Color ? first / Group : (_height / 2 - 1 - first / (_width / 2)) * (_width / 2) + first % (_width / 2);
                yield return Dispatch(kernel, groups, output, output.stride, word * output.stride, stage, groups);
                first += count;
            }
        }

        private static IEnumerable<YardGpuWork> Download<T>(GraphicsBuffer buffer, T[] data, int stride) where T : struct
        {
            var step = TransferBytes / stride;
            for (var first = 0; first < data.Length; first += step)
            {
                var start = first;
                var count = math.min(step, data.Length - start);
                yield return Read(buffer, count * stride, start * stride, Stopwatch.GetTimestamp(),
                    request => Copy(request, data, start));
            }
        }

        private static void Copy<T>(AsyncGPUReadbackRequest request, T[] data, int offset) where T : struct
        {
            var words = request.GetData<T>();
            for (var i = 0; i < words.Length; ++i)
            {
                data[offset + i] = words[i];
            }
        }

        private static YardGpuWork Read(GraphicsBuffer output, int size, int offset, long started,
            Action<AsyncGPUReadbackRequest> consume = null) =>
            new(AsyncGPUReadback.Request(output, size, offset), started, YardGpuStage.Read, 1, 0, consume);

        private YardGpuWork Dispatch(int kernel, int groups, GraphicsBuffer output, int size, int offset,
            YardGpuStage stage, int units, Action<AsyncGPUReadbackRequest> consume = null, int first = 0)
        {
            _pacer.AwaitTurn();
            var started = Stopwatch.GetTimestamp();
            _shader.Dispatch(kernel, groups, 1, 1);
            return new YardGpuWork(AsyncGPUReadback.Request(output, size, offset), started, stage, units, first, consume);
        }

        private void SetScene(YardBuffers yard, int side, Vector4 window)
        {
            math.sincos(math.radians(YardDock.Pitch), out var down, out var away);
            _shader.SetVector(GridLow, new Vector4(yard.Low.x, yard.Low.y, yard.Low.z, 0));
            _shader.SetInt(Keys, yard.Keys);
            _shader.SetInt(Overheads, yard.Overheads);
            _shader.SetInts(Dimensions, yard.Dimensions.x, yard.Dimensions.y, yard.Dimensions.z);
            _shader.SetInt(Lamps, yard.Lamps);
            _shader.SetVector(Forward, new Vector4(0, -down, away, 0));
            _shader.SetFloat(MiddleHeight, YardDock.MiddleHeight);
            _shader.SetVector(Up, new Vector4(0, away, down, 0));
            _shader.SetFloat(FarDistance, Far);
            _shader.SetVector(Camera, new Vector4(window.x, window.y, window.z / _width, window.w / _height));
            _shader.SetInt(Width, _width);
            _shader.SetInt(Height, _height);
            _shader.SetInt(PrintSide, side);
            _shader.SetInt(TileWide, TileWidth);
            _shader.SetInt(TileHigh, TileHeight);
            _shader.SetInt(PilotCount, _preview ? 0 : PilotSamples);
            _shader.SetFloat(PilotWeight, PilotShare);
        }

        internal static void SetMedia(ComputeShader shader, YardMedia media, int glows, bool glowRays)
        {
            shader.SetVector(AirLow, new float4(media.Low, 0));
            shader.SetVector(AirHigh, new float4(media.High, 0));
            shader.SetVector(AirTurn, new Vector4(math.cos(media.Turn), math.sin(media.Turn)));
            shader.SetFloat(AirScattering, media.Scattering);
            shader.SetFloat(AirAbsorption, media.Absorption);
            shader.SetFloat(AirForward, media.Forward);
            shader.SetVector(AirShell, new float4(media.Shell, 0, 0));
            shader.SetFloat(AirFade, media.Fade);
            shader.SetVector(ClayPath, new float4(media.Clay, 0));
            shader.SetInt(GlowRays, glowRays ? 1 : 0);
            shader.SetInt(GlowCount, glows);
        }

        private void BindKernels()
        {
            _shader.SetBuffer(_trace, PictureBuffer, _picture);
            _shader.SetBuffer(_trace, Unfinished, _unfinished);
            _shader.SetBuffer(_trace, ActivePaths, _active);
            _shader.SetBuffer(_trace, OpenTiles, _open);
            _shader.SetBuffer(_noise, PictureBuffer, _picture);
            _shader.SetBuffer(_noise, NoiseBuffer, _variance);
            _shader.SetBuffer(_color, PictureBuffer, _picture);
            _shader.SetBuffer(_color, ColorBuffer, _colors);
            _shader.SetBuffer(_color, LossBuffer, _losses);
            _shader.SetBuffer(_key, PictureBuffer, _picture);
            _shader.SetBuffer(_key, KeyBuffer, _shares);
            _shader.SetBuffer(_color, CleanedBuffer, _cleaned);
            _shader.SetBuffer(_key, CleanedBuffer, _cleaned);
            _shader.SetInt(PreviewFlag, _preview ? 1 : 0);
            _shader.SetInt(DenoisedFlag, 0);
        }

        private void MeasureLoss(float2[] result)
        {
            double lost = 0, total = 0;
            foreach (var value in result)
            {
                lost += value.x;
                total += value.y;
            }
            Lost = total > 0 ? lost / total : 0;
        }

        private GraphicsBuffer Allocate(int count, int stride)
        {
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride);
            _owned.Add(buffer);
            return buffer;
        }

    }
}
