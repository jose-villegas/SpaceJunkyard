using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Editor;
using SpaceJunkyard.Presentation.Yard;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Yard
{
    // The air and the clay of the yard's bake against answers that are known without it. They run the bake's own shader code, so they need
    // a device that computes, but take well under a second of it.
    public sealed class YardAirTests
    {
        private const string TracePath = "Assets/Source/Presentation/Editor/YardTrace.compute";
        private const string AskPath = "Assets/Editor/Yard/YardAirTests.compute";
        private const int Lanes = 4096;
        private const int Runs = 32;
        private const int Repeats = 8;
        private const float Scattering = 0.12f;
        private const float Absorption = 0.05f;
        private const float Forward = 0.45f;
        private const float LampLight = 8 / 0.6f;
        private static readonly float3 Wide = 50;

        private readonly List<Object> _made = new();
        private readonly List<IDisposable> _buffers = new();

        [SetUp]
        public void NeedsADevice()
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12 || !SystemInfo.supportsInlineRayTracing)
            {
                Assert.Ignore("The yard's bake needs Direct3D 12 and a card that traces rays.");
            }
        }

        [TearDown]
        public void Clean()
        {
            _buffers.ForEach(buffer => buffer.Dispose());
            _made.ForEach(Object.DestroyImmediate);
            _buffers.Clear();
            _made.Clear();
        }

        [TestCase(0f, 0f)]
        [TestCase(1.5f, 0f)]
        [TestCase(0f, 2f)]
        [TestCase(1.5f, 2f)]
        public void ASlabLetsThroughWhatBeerSays(float shell, float fade)
        {
            float3 low = new(-3, -2, -1), high = new(4, 5, 2), from = new(0.5f, 1, 0.3f);
            const float Far = 9;
            var shader = Copy(AskPath);
            YardPictureBake.SetMedia(shader, new YardMedia(low, high, 0, Scattering, Absorption, Forward, default, new float2(shell, shell * 2), fade), 0, false);
            shader.SetVector("probe", new float4(from, 0));
            shader.SetFloat("probeFar", Far);
            foreach (var answer in Ask(shader, "Clear"))
            {
                var ends = math.max((low - from) / answer.xyz, (high - from) / answer.xyz);
                var far = math.min(Far, math.cmin(ends));
                Assert.AreEqual(math.exp(-(Scattering + Absorption) * Dust(from, answer.xyz, far, low.y, shell, fade)), answer.w, 2e-5f);
            }
        }

        // Counted in small steps.
        private static double Dust(float3 from, float3 way, double far, double deck, double shell, double fade)
        {
            const int Steps = 400;
            var sum = 0.0;
            for (var i = 0; i < Steps; ++i)
            {
                var at = new double3(from) + new double3(way) * ((i + 0.5) * far / Steps);
                var ship = shell > 0 ? math.smoothstep(shell * shell, 4 * shell * shell, math.lengthsq(at)) : 1;
                sum += ship * (fade > 0 ? math.smoothstep(0, fade, at.y - deck) : 1);
            }
            return sum * far / Steps;
        }

        [TestCase(0, 1f)]
        [TestCase(1, 1f)]
        [TestCase(0, 0.03f)]
        [TestCase(1, 0.03f)]
        public void ALampIsScatteredOnceAsTheIntegralSays(int camera, float thin)
        {
            var from = new float3(-6, 1.6f, 0);
            const float Far = 12;
            var shader = Copy(AskPath);
            using var yard = Yard(("panel", new float3(0, 2.07f, 0), new float3(1, 0.1f, 0.6f), new float3(0, -1, 0), LampLight));
            yard.Bind(shader, shader.FindKernel("Once"));
            shader.SetTexture(shader.FindKernel("Once"), "prints", Flat());
            SetScene(shader, yard);
            // The last lamp is the planet, which the integral does not know.
            shader.SetInt("lamps", yard.Lamps - 1);
            YardPictureBake.SetMedia(shader, new YardMedia(-Wide, Wide, 0, Scattering * thin, Absorption * thin, Forward), yard.Glows, true);
            shader.SetVector("probe", new float4(from, 0));
            shader.SetVector("probeWay", new Vector4(1, 0, 0));
            shader.SetFloat("probeNear", 0);
            shader.SetFloat("probeFar", Far);
            shader.SetInt("probeRuns", Runs * Repeats);
            shader.SetInt("probeAir", camera);
            var light = Ask(shader, "Once").Average(answer => (double)answer.x);
            var expected = ScatteredOnce(from, Far, Scattering * thin, Absorption * thin);
            Assert.AreEqual(expected, light, expected * 0.015);
        }

        // The same rectangle without a part, held together downwards.
        [Test]
        public void ALightFromAboveIsScatteredAsTheIntegralSays()
        {
            const float Far = 12;
            var from = new float3(-6, 1.6f, 0);
            var shader = Copy(AskPath);
            var above = new YardOverhead { Light = "white", Strength = LampLight * 0.6, Middle = new double[] { 0, 2, 0 }, Size = new[] { 1, 0.6 }, Half = 30 };
            using var yard = Yard(above, ("far", new float3(40, 0, 0), new float3(1, 1, 1), new float3(0, -1, 0), 0.0001f));
            yard.Bind(shader, shader.FindKernel("Once"));
            shader.SetTexture(shader.FindKernel("Once"), "prints", Flat());
            SetScene(shader, yard);
            shader.SetInt("lamps", 1);
            YardPictureBake.SetMedia(shader, new YardMedia(-Wide, Wide, 0, Scattering, Absorption, Forward), 0, false);
            shader.SetVector("probe", new float4(from, 0));
            shader.SetVector("probeWay", new Vector4(1, 0, 0));
            shader.SetFloat("probeFar", Far);
            shader.SetInt("probeRuns", Runs * Repeats);
            var light = Ask(shader, "Once").Average(answer => (double)answer.x);
            var beam = math.log(0.5) / math.log(math.cos(math.radians(30.0)));
            var expected = ScatteredOnce(from, Far, Scattering, Absorption, beam) * (beam + 1) / 2;
            Assert.AreEqual(expected, light, expected * 0.015);
        }

        // Walls that shine 0.2 and give back half of what falls on them see 0.4 everywhere. Air that swallows nothing cannot
        // change that, however often the light turns in it.
        [TestCase(0f, 0f)]
        [TestCase(0.5f, 0f)]
        [TestCase(2f, 0.6f)]
        public void AClosedBoxKeepsItsLight(float scattering, float forward)
        {
            using var yard = Box();
            var pixels = Trace(yard, new YardMedia(-Wide, Wide, 0, scattering, 0, forward));
            var cover = pixels.Average(pixel => (double)pixel.Light.w);
            Assert.AreEqual(1, cover, 1e-6, "A ray saw no wall.");
            Assert.AreEqual(0.4, pixels.Average(pixel => (double)pixel.Light.x), 0.004);
            Assert.AreEqual(0, pixels.Average(pixel => (double)pixel.Lost), 0.0001);
        }

        // However it scatters inside, a deep piece looks like its paint.
        [Test]
        public void DeepClayKeepsItsPaint()
        {
            var paint = new float3(0.8f, 0.5f, 0.2f);
            var light = LeavesClay(new float3(6, 3, 6), new float3(0.05f), paint, Runs);
            for (var i = 0; i < 3; ++i)
            {
                Assert.AreEqual(paint[i], light[i], paint[i] * 0.03f);
            }
        }

        // A thin sheet of white clay loses nothing. How much comes back and how much goes through is known from the exact equation
        // for light that scatters evenly between two open sides, here for 0.83, 2.5 and 6.7 mean free paths.
        [Test]
        public void WhiteClaySplitsTheLightAsTheoryDoes()
        {
            float3 size = new(6, 0.1f, 6), path = new(0.12f, 0.04f, 0.015f), through = new(0.5955f, 0.3402f, 0.1649f);
            var all = LeavesClay(size, path, 1, Runs);
            var back = LeavesClay(size, path, 1, Runs, true);
            Assert.Less(math.cmax(math.abs(back - (1 - through))), 0.015f, $"Comes back: {back}");
            Assert.Less(math.cmax(math.abs(all - back - through)), 0.015f, $"Goes through: {all - back}");
        }

        // The same equation for a sheet of 0.1 whose pigment swallows light on top of what white clay does. Without that on top, the
        // darkest would let through 0.31 instead of 0.009, and every dark edge would glow.
        [Test]
        public void DarkClayLetsNoLightThrough()
        {
            float3 size = new(6, 0.1f, 6), paint = new(0.7f, 0.3f, 0.05f);
            float3 comesBack = new(0.3888f, 0.2613f, 0.0512f), through = new(0.5715f, 0.3644f, 0.0094f);
            var all = LeavesClay(size, 0.12f, paint, Runs);
            var back = LeavesClay(size, 0.12f, paint, Runs, true);
            Assert.Less(math.cmax(math.abs(back - comesBack)), 0.012f, $"Comes back: {back}");
            Assert.Less(math.cmax(math.abs(all - back - through)), 0.012f, $"Goes through: {all - back}");
        }

        // The paint of the decks at the paths of the yard. They are so short that light could get lost right below the surface.
        [Test]
        public void TheDarkestDeckKeepsItsPaint()
        {
            var paint = new float3(0.02f, 0.025f, 0.05f);
            var light = LeavesClay(new float3(6, 3, 6), new float3(0.035f, 0.0112f, 0.0042f), paint, Runs * Repeats);
            Assert.Less(math.cmax(math.abs(light / paint - 1)), 0.05f, $"{light}");
        }

        // The place that so much dust lies before, through both fades at the size of the hall: from beside the ship and from far out.
        [TestCase(-6f, 1.6f, 0.3f)]
        [TestCase(-40f, 20f, -30f)]
        [TestCase(12f, -7f, 9f)]
        public void TheWayThroughTheFadesIsFoundAgain(float x, float y, float z)
        {
            var shader = Copy(AskPath);
            YardPictureBake.SetMedia(shader, new YardMedia(new float3(-90, -8.2f, -85), new float3(30.5f, 66, 24.5f), 0, 0.006f, 0.00067f, Forward, default,
                new float2(9.74f, 23.74f), 6), 0, false);
            shader.SetVector("probe", new Vector4(x, y, z, 0));
            shader.SetFloat("probeNear", 0);
            shader.SetFloat("probeFar", 1000);
            shader.SetInt("probeRuns", Runs);
            var answers = Ask(shader, "Back");
            Assert.Greater(answers.Average(answer => answer.w), Runs / 2);
            Assert.Less(answers.Max(answer => answer.x), 0.002f, "As dust.");
            Assert.Less(answers.Max(answer => answer.y), 0.02f, "As a distance.");
        }

        private float3 LeavesClay(float3 size, float3 path, float3 paint, int runs, bool onlyBack = false)
        {
            var shader = Copy(AskPath);
            var kernel = shader.FindKernel("Clay");
            using var yard = Yard(("clay", new float3(0, -size.y / 2, 0), size, new float3(0, 1, 0), 1));
            yard.Bind(shader, kernel);
            shader.SetTexture(kernel, "prints", Flat());
            SetScene(shader, yard);
            YardPictureBake.SetMedia(shader, new YardMedia(0, 0, 0, 0, 0, 0, path), yard.Glows, true);
            shader.SetVector("probe", new Vector4(0.01f, 0.0005f, 0.02f, 0));
            shader.SetVector("probePaint", new float4(paint, 0));
            shader.SetInt("probeRuns", runs);
            shader.SetInt("probeAir", onlyBack ? 1 : 0);
            var answers = Ask(shader, "Clay");
            return answers.Aggregate(float3.zero, (sum, answer) => sum + answer.xyz) / answers.Length;
        }

        [Test]
        public void AirElsewhereChangesNothing()
        {
            using var yard = Box();
            var empty = Trace(yard, default);
            CollectionAssert.AreEqual(empty, Trace(yard, new YardMedia(Wide, Wide * 2, 0, Scattering, Absorption, Forward)));
        }

        // One step says that it was slow, and the bake goes on as it does then: after its pause, in small pieces.
        [Test]
        public void ThePictureIsTheSameAfterASlowStep()
        {
            using var yard = Box();
            CollectionAssert.AreEqual(Bake(yard, false), Bake(yard, true));
        }

        private byte[] Bake(YardBuffers yard, bool slow)
        {
            const int Enough = 1000;
            const double TooLong = 150;
            var folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var record = new YardSlowStep(folder, "source");
            var pacer = new YardGpuPacer(YardGpuShare.Full);
            pacer.Remember(record);
            try
            {
                using var picture = new YardPictureBake(Copy(TracePath), yard, Flat(), new YardMedia(-Wide, Wide, 0, Scattering, 0, Forward),
                    new Vector4(0, 0, 4, 2), new Vector2Int(YardPictureBake.TileWidth, YardPictureBake.TileHeight), false, false, pacer, null);
                YardGpuWork before = default;
                foreach (var work in picture.Render())
                {
                    // Not the first step of these pixels, so that as many went well before.
                    if (slow && !record.Used && work.Stage == YardGpuStage.Trace && work.Units >= Enough &&
                        before.Stage == YardGpuStage.Trace && (before.Units, before.First) == (work.Units, work.First))
                    {
                        work.Wait();
                        pacer.Record(work.Stage, work.Units, TooLong, false, work.First);
                        work.Consume();
                    }
                    else
                    {
                        pacer.Complete(work);
                    }
                    before = work;
                }
                Assert.AreEqual(slow, record.Used);
                Assert.IsFalse(pacer.InDoubt);
                return picture.RawColor;
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        // The rectangle hangs at a height of 2 and shines down.
        private static double ScatteredOnce(float3 from, float far, double scattering, double absorption, double beam = 1)
        {
            const int Steps = 600, Side = 24;
            const double Width = 1, Depth = 0.6, G = Forward, Height = 2;
            var sum = 0.0;
            for (var i = 0; i < Steps; ++i)
            {
                var t = (i + 0.5) * far / Steps;
                for (var j = 0; j < Side * Side; ++j)
                {
                    var to = new double3(((j % Side + 0.5) / Side - 0.5) * Width, Height, ((j / Side + 0.5) / Side - 0.5) * Depth) -
                        new double3(from.x + t, from.y, from.z);
                    var way = math.length(to);
                    var turn = to.x / way;
                    var phase = (1 - G * G) / (4 * math.PI_DBL * math.pow(1 + G * G - 2 * G * turn, 1.5));
                    sum += LampLight * math.pow(to.y / way, beam) / (way * way) * phase * math.exp(-(scattering + absorption) * (way + t));
                }
            }
            return sum * scattering * far / Steps * Width * Depth / (Side * Side);
        }

        private YardBuffers Box()
        {
            const float Shine = 0.2f;
            float3 across = new(0.1f, 2.2f, 2.2f), along = new(2, 2.2f, 0.1f), flat = new(2, 0.1f, 2);
            return Yard(("floor", new float3(0, -0.05f, 0), flat, new float3(0, 1, 0), Shine),
                ("ceiling", new float3(0, 2.05f, 0), flat, new float3(0, -1, 0), Shine),
                ("left", new float3(-1.05f, 1, 0), across, new float3(1, 0, 0), Shine),
                ("right", new float3(1.05f, 1, 0), across, new float3(-1, 0, 0), Shine),
                ("back", new float3(0, 1, -1.05f), along, new float3(0, 0, 1), Shine),
                ("front", new float3(0, 1, 1.05f), along, new float3(0, 0, -1), Shine));
        }

        // Half-white boxes that shine so much for each unit of their face.
        private YardBuffers Yard(params (string Name, float3 At, float3 Size, float3 Out, float Shine)[] boxes) => Yard(null, boxes);

        private YardBuffers Yard(YardOverhead above, params (string Name, float3 At, float3 Size, float3 Out, float Shine)[] boxes)
        {
            var parts = new Dictionary<string, BakedPart>();
            foreach (var box in boxes)
            {
                // Not from a definition: a part of a ship cannot face to its side.
                var part = ScriptableObject.CreateInstance<BakedPart>();
                part.Color = 0.5f;
                part.Out = box.Out;
                part.Shapes = new[] { new PartShape { Inner = box.Size * 0.5f, Copies = 1 } };
                (part.Dents, part.Grooves) = (Array.Empty<PartDent>(), Array.Empty<PartDent>());
                _made.Add(part);
                parts.Add(box.Name, part);
            }
            return new YardBuffers(new YardDefinition
            {
                Turn = -YardDock.Yaw,
                Overhead = above,
                Lights = new[] { new YardColor { Name = "white", Color = new double[] { 1, 1, 1 } } },
                Parts = boxes.Select(box => new YardPart { Id = box.Name, Name = box.Name, Position = new double[] { box.At.x, box.At.y, box.At.z } })
                    .ToArray(),
                Lamps = boxes.Select(box => new YardLamp { On = box.Name, Light = "white",
                    Strength = box.Shine * math.csum(math.abs(box.Out) * box.Size.yxx * box.Size.zzy) }).ToArray()
            }, parts);
        }

        // The kernel of the bake itself, from inside the box.
        private YardSavedPixel[] Trace(YardBuffers yard, YardMedia media)
        {
            const int Samples = 32, Batch = 4, Group = 64, Pixels = YardPictureBake.TileWidth * YardPictureBake.TileHeight;
            var shader = Copy(TracePath);
            var kernel = shader.FindKernel("Path");
            yard.Bind(shader, kernel);
            shader.SetTexture(kernel, "prints", Flat());
            SetScene(shader, yard);
            YardPictureBake.SetMedia(shader, media, yard.Glows, true);
            var picture = Buffer(Pixels, Marshal.SizeOf<YardSavedPixel>());
            var active = Buffer(Pixels / Group, sizeof(uint));
            shader.SetBuffer(kernel, "picture", picture);
            shader.SetBuffer(kernel, "unfinished", Buffer(Pixels, YardPictureBake.PathStride));
            shader.SetBuffer(kernel, "activePaths", active);
            var tiles = Buffer(1, sizeof(uint));
            tiles.SetData(new uint[1]);
            shader.SetBuffer(kernel, "openTiles", tiles);
            shader.SetVector("camera", new Vector4(0.1f, 0, 0.2f / YardPictureBake.TileWidth, 0.1f / YardPictureBake.TileHeight));
            shader.SetInt("pixelStart", 0);
            shader.SetInt("pixelCount", Pixels);
            shader.SetInt("sampleCount", Batch);
            shader.SetInt("pilotSamples", 0);
            shader.SetFloat("sampleWeight", 1f / Samples);
            var left = new uint[Pixels / Group];
            for (var sample = 0; sample < Samples; sample += Batch)
            {
                shader.SetInt("sampleStart", sample);
                shader.SetInt("resumePaths", 0);
                do
                {
                    shader.Dispatch(kernel, Pixels / Group, 1, 1);
                    active.GetData(left);
                    shader.SetInt("resumePaths", 1);
                }
                while (left.Any(count => count != 0));
            }
            var pixels = new YardSavedPixel[Pixels];
            picture.GetData(pixels);
            return pixels;
        }

        private static void SetScene(ComputeShader shader, YardBuffers yard)
        {
            math.sincos(math.radians(YardDock.Pitch), out var down, out var away);
            shader.SetVector("gridLow", new float4(yard.Low, 0));
            shader.SetInts("dimensions", yard.Dimensions.x, yard.Dimensions.y, yard.Dimensions.z);
            shader.SetInt("keys", yard.Keys);
            shader.SetInt("overheads", yard.Overheads);
            shader.SetInt("lamps", yard.Lamps);
            shader.SetVector("forward", new Vector4(0, -down, away, 0));
            shader.SetVector("up", new Vector4(0, away, down, 0));
            // Every ray starts inside the closed box and meets its floor.
            shader.SetFloat("middleHeight", 0.3f);
            shader.SetFloat("farDistance", 2);
            shader.SetInt("width", YardPictureBake.TileWidth);
            shader.SetInt("height", YardPictureBake.TileHeight);
            shader.SetInt("tileWide", YardPictureBake.TileWidth);
            shader.SetInt("tileHigh", YardPictureBake.TileHeight);
            shader.SetInt("printSide", 1);
        }

        private float4[] Ask(ComputeShader shader, string name)
        {
            const int Group = 64;
            var kernel = shader.FindKernel(name);
            var results = Buffer(Lanes, Marshal.SizeOf<float4>());
            shader.SetBuffer(kernel, "results", results);
            shader.Dispatch(kernel, Lanes / Group, 1, 1);
            var answers = new float4[Lanes];
            results.GetData(answers);
            return answers;
        }

        private ComputeShader Copy(string path)
        {
            var shader = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(path));
            _made.Add(shader);
            return shader;
        }

        // Clay without any prints of fingers.
        private Texture2D Flat()
        {
            var texture = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            texture.SetPixel(0, 0, new Color(0.5f, 0.5f, 0.5f));
            texture.Apply();
            _made.Add(texture);
            return texture;
        }

        private GraphicsBuffer Buffer(int count, int stride)
        {
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, count, stride);
            buffer.SetData(new byte[count * stride]);
            _buffers.Add(buffer);
            return buffer;
        }
    }
}
