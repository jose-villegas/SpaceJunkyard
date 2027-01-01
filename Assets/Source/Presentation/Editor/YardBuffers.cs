using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SpaceJunkyard.Presentation.Clay;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SpaceJunkyard.Presentation.Editor
{
    // Uploads the already imported shapes and the placements used by the yard checks.
    internal sealed class YardBuffers : IDisposable
    {
        private const float Weakest = 5;
        private const float LampOffset = 0.02f;
        private const float PlanetStrength = 401f / 84;
        private const int NoGlass = -1;
        private const int Whole = -1;
        private const int CellMargin = 2;
        private const int GridEnd = 4;
        private const byte Widest = 60;
        private const int GridCellLimit = 12_000_000;
        private const float CellDistance = 0.98f;
        private const string SolidsBuffer = "solids";
        private const string PlacesBuffer = "places";
        private const string ShapesBuffer = "shapes";
        private const string StampsBuffer = "stamps";
        private const string PartsBuffer = "parts";
        private const string LightsBuffer = "lights";
        private const string GlowsBuffer = "glows";
        private const string GlassBuffer = "glasses";
        private const string CellsBuffer = "cells";
        private const string MembersBuffer = "members";
        private const string BoxTree = "boxes";
        // As in YardTrace.hlsl.
        private const float BoxMargin = 0.003f;
        private static readonly float3 Luminance = new(0.2126f, 0.7152f, 0.0722f);

        private readonly Dictionary<string, GraphicsBuffer> _buffers = new();
        private readonly List<Solid> _solids = new();
        private readonly List<Place> _places = new();
        private readonly List<Shape> _shapes = new();
        private readonly List<Stamp> _stamps = new();
        private readonly List<Part> _parts = new();
        private readonly List<Light> _lights = new();
        private readonly List<Glass> _glass = new();
        private readonly List<Glow> _glows = new();
        private RayTracingAccelerationStructure _tree;
        private GraphicsBuffer _boxes;

        internal float3 Low { get; private set; }
        internal int3 Dimensions { get; private set; }
        internal int Keys { get; private set; }
        internal int Lamps => _lights.Count;
        internal int Glows => _glows.Count;

        internal YardBuffers(YardDefinition yard, IReadOnlyDictionary<string, BakedPart> parts)
        {
            try
            {
                Assemble(yard, parts);
                var (cells, members) = Grid();
                Upload(SolidsBuffer, _solids);
                Upload(PlacesBuffer, _places);
                Upload(ShapesBuffer, _shapes);
                Upload(StampsBuffer, _stamps);
                Upload(PartsBuffer, _parts);
                Upload(LightsBuffer, _lights);
                Upload(GlassBuffer, _glass);
                Upload(GlowsBuffer, _glows);
                Upload(CellsBuffer, cells);
                Upload(MembersBuffer, members);
                GrowTree();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Bind(ComputeShader shader, int kernel)
        {
            foreach (var (name, buffer) in _buffers)
            {
                shader.SetBuffer(kernel, name, buffer);
            }
            shader.SetRayTracingAccelerationStructure(kernel, BoxTree, _tree);
        }

        public void Dispose()
        {
            foreach (var buffer in _buffers.Values)
            {
                buffer.Dispose();
            }
            _buffers.Clear();
            _tree?.Dispose();
            _boxes?.Dispose();
            (_tree, _boxes) = (null, null);
        }

        // The box with the number of a solid is the one around it.
        private void GrowTree()
        {
            var boxes = _solids.Select(s => new Box { Low = s.At - s.Reach - BoxMargin, High = s.At + s.Reach + BoxMargin }).ToList();
            _boxes = new GraphicsBuffer(GraphicsBuffer.Target.Structured, boxes.Count, Marshal.SizeOf<Box>());
            _boxes.SetData(boxes);
            _tree = new RayTracingAccelerationStructure();
            _tree.AddInstance(new RayTracingAABBsInstanceConfig(_boxes, boxes.Count, false, null), Matrix4x4.identity);
            var timer = Stopwatch.StartNew();
            _tree.Build();
            // Nothing else goes to the card before it is done with this.
            var built = AsyncGPUReadback.Request(_boxes, sizeof(float), 0);
            built.WaitForCompletion();
            if (built.hasError)
            {
                throw new InvalidOperationException("The GPU was lost while it sorted the yard's boxes.");
            }
            Debug.Log($"Yard bake: {boxes.Count} boxes sorted for ray tracing in {timer.Elapsed.TotalMilliseconds:F1} ms.");
        }

        private void Assemble(YardDefinition yard, IReadOnlyDictionary<string, BakedPart> parts)
        {
            DefinitionChecks.Expect(yard.Parts is { Length: > 0 }, "A yard needs parts.");
            var tints = Colors(yard.Tints);
            var hues = Colors(yard.Lights);
            var lamps = (yard.Lamps ?? Array.Empty<YardLamp>()).ToDictionary(lamp => lamp.On);
            var ids = new Dictionary<string, PartEntry>();
            foreach (var entry in yard.Parts)
            {
                var part = parts[entry.Id];
                if (!ids.TryGetValue(entry.Id, out var item))
                {
                    item = AddPart(part);
                    ids.Add(entry.Id, item);
                }
                var tint = string.IsNullOrEmpty(entry.Tint) ? new float3(1) : tints[entry.Tint];
                var lamp = string.IsNullOrEmpty(entry.Name) ? null : lamps.GetValueOrDefault(entry.Name);
                var hue = lamp == null ? default : hues[lamp.Light];
                foreach (var (center, turn, scale) in YardCheck.Places(yard, entry))
                {
                    AddPlace(part, item, new Place { At = center, X = turn.c0, Y = turn.c1, Z = turn.c2, Scale = scale,
                        Tint = tint, Part = item.Index }, lamp, hue);
                }
            }
            AddPlanet();
        }

        private PartEntry AddPart(BakedPart part)
        {
            var record = new Part { Paint = part.Color, FirstShape = _shapes.Count, FirstStamp = _stamps.Count };
            foreach (var s in part.Shapes)
            {
                _shapes.Add(new Shape { At = s.Place, Inner = s.Inner, Step = s.Step, Radius = s.Round,
                    Disc = s.Disc, Ring = s.Ring, Soft = s.Soft, Copies = s.Copies, Cuts = Flag(s.Cuts) });
            }
            // Parts that only a test makes have no file, and no stamps.
            var file = AssetDatabase.GetAssetPath(part);
            var stamps = string.IsNullOrEmpty(file) ? null : PartDefinition.Read(File.ReadAllText(file)).Stamps;
            foreach (var stamp in stamps ?? Array.Empty<DefinitionStamp>())
            {
                _stamps.Add(StampOf(stamp));
            }
            record.EndShape = _shapes.Count;
            record.EndStamp = _stamps.Count;
            var index = _parts.Count;
            _parts.Add(record);
            // The approved picture models both the shallow grooves and the deep dents as relief.
            var whole = part.Dents.Length != 0 || part.Grooves.Length != 0 || part.Shapes.Any(s => s.Cuts || s.Soft > 0);
            return new PartEntry(index, whole);
        }

        private void AddPlace(BakedPart part, PartEntry item, Place place, YardLamp lamp, float3 hue)
        {
            var index = _places.Count;
            _places.Add(place);
            if (item.Whole)
            {
                DefinitionChecks.Expect(lamp == null, $"{part.name} has cuts or relief, so it cannot shine yet.");
                var low = new float3(float.PositiveInfinity);
                var high = new float3(float.NegativeInfinity);
                foreach (var s in part.Shapes.Where(s => !s.Cuts))
                {
                    var reach = Reach(s) + math.abs(Last(s));
                    low = math.min(low, s.Place - reach);
                    high = math.max(high, s.Place + reach);
                }
                _solids.Add(SolidOf(place, (low + high) * 0.5f, (high - low) * 0.5f, index, Whole));
                return;
            }
            var glassShape = lamp == null ? NoGlass : Shine(part, place, lamp, hue);
            for (var i = 0; i < part.Shapes.Length; ++i)
            {
                var s = part.Shapes[i];
                for (var copy = 0; copy < s.Copies; ++copy)
                {
                    var solid = SolidOf(place, s.Place + s.Step * copy - Last(s), Reach(s), index, i);
                    (solid.Inner, solid.Radius, solid.Disc, solid.Ring) =
                        (s.Inner * place.Scale, s.Round * place.Scale, s.Disc * place.Scale, s.Ring * place.Scale);
                    solid.Glass = i == glassShape ? _glass.Count - 1 : NoGlass;
                    _solids.Add(solid);
                }
            }
        }

        private int Shine(BakedPart part, Place place, YardLamp lamp, float3 hue)
        {
            var facing = part.Out;
            DefinitionChecks.Expect(math.any(facing != 0), $"{lamp.On}: a lamp needs an outward direction.");
            var far = float.NegativeInfinity;
            var outer = 0;
            for (var i = 0; i < part.Shapes.Length; ++i)
            {
                var shape = part.Shapes[i];
                var reach = math.dot(shape.Place, facing) + math.dot(Reach(shape) + Last(shape), math.abs(facing));
                if (reach > far)
                {
                    (far, outer) = (reach, i);
                }
            }
            var s = part.Shapes[outer];
            var strong = lamp.Strength >= Weakest;
            DefinitionChecks.Expect(s.Copies == 1 && (!strong || s.Ring == 0) && (strong || lamp.Key != 1),
                $"{lamp.On}: a shining shape cannot repeat, and a key lamp must be a strong rectangle.");
            var u = facing.y == 0 ? new float3(0, 1, 0) : new float3(1, 0, 0);
            var v = math.cross(facing, u);
            var a = math.dot(Reach(s), math.abs(u)) * place.Scale;
            var b = math.dot(Reach(s), math.abs(v)) * place.Scale;
            const float Quarter = 4;
            var area = s.Ring > 0 ? Quarter * math.PI * s.Ring * s.Round * place.Scale * place.Scale : Quarter * a * b;
            DefinitionChecks.Expect(area > 0, $"{lamp.On}: the shining face has no area.");
            var strength = (float)lamp.Strength / area;
            _glass.Add(new Glass { Color = hue * strength, Strong = Flag(strong) });
            // Strong ones are sampled as rectangles. A ring would need nearly all directions, so it is only met by chance.
            _glows.Add(new Glow { At = place.At + place.Turn(s.Place) * place.Scale, Reach = math.length(Reach(s)) * place.Scale,
                Area = area, Flux = strong || s.Ring > 0 ? 0 : math.dot(hue, Luminance) * (float)lamp.Strength });
            if (strong)
            {
                var front = s.Place + facing * (far - math.dot(s.Place, facing));
                var at = place.At + place.Turn(front) * place.Scale + place.Turn(facing) * LampOffset;
                var light = LightOf(at, place.Turn(u) * a, place.Turn(v) * b, hue * strength);
                if (lamp.Key == 1)
                {
                    _lights.Insert(0, light);
                    Keys = 1;
                }
                else
                {
                    _lights.Add(light);
                }
            }
            return outer;
        }

        private void AddPlanet()
        {
            // A broad source below the hatch, outside the yard.
            var at = new float3(-9, -16, 8); // literal-ok: planet position
            var aim = math.normalize(-at);
            var u = math.normalize(math.cross(new float3(0, 1, 0.01f), aim)); // literal-ok: planet up tilt
            _lights.Add(LightOf(at, u * 7, math.cross(aim, u) * 3, new float3(0.30f, 0.52f, 1) * PlanetStrength)); // literal-ok: planet size and tint
        }

        private (List<Cell>, List<uint>) Grid()
        {
            var low = new float3(float.PositiveInfinity);
            var high = new float3(float.NegativeInfinity);
            foreach (var s in _solids)
            {
                low = math.min(low, s.At - s.Reach);
                high = math.max(high, s.At + s.Reach);
            }
            Low = math.floor(low) - CellMargin;
            Dimensions = (int3)(high - Low) + GridEnd;
            var count = (long)Dimensions.x * Dimensions.y * Dimensions.z;
            DefinitionChecks.Expect(count is > 0 and <= GridCellLimit, "The yard's bake grid is too large.");
            var lists = new List<uint>[(int)count];
            for (var i = 0; i < _solids.Count; ++i)
            {
                Fill(lists, _solids[i], (uint)i);
            }
            var gaps = Measure(lists, Dimensions);
            var cells = new List<Cell>(lists.Length);
            var members = new List<uint>();
            for (var i = 0; i < lists.Length; ++i)
            {
                var start = members.Count;
                if (lists[i] != null)
                {
                    members.AddRange(lists[i]);
                }
                cells.Add(new Cell { Start = start, End = members.Count, Gap = CellDistance + math.max(0, gaps[i] - 1) });
            }
            return (cells, members);
        }

        private void Fill(List<uint>[] lists, Solid s, uint id)
        {
            var first = math.max(0, (int3)(s.At - s.Reach - Low - 1));
            var last = math.min(Dimensions - 1, (int3)(s.At + s.Reach - Low + 1));
            for (var z = first.z; z <= last.z; ++z)
            {
                for (var y = first.y; y <= last.y; ++y)
                {
                    for (var x = first.x; x <= last.x; ++x)
                    {
                        var index = (z * Dimensions.y + y) * Dimensions.x + x;
                        (lists[index] ??= new List<uint>()).Add(id);
                    }
                }
            }
        }

        // The separable chessboard distance, capped so an empty cell never jumps over occupied ground.
        private static byte[] Measure(List<uint>[] lists, int3 size)
        {
            var gaps = new byte[lists.Length];
            for (var i = 0; i < lists.Length; ++i)
            {
                gaps[i] = lists[i] == null ? Widest : (byte)0;
            }
            var strides = new int3(1, size.x, size.x * size.y);
            const int Axes = 3;
            for (var axis = 0; axis < Axes; ++axis)
            {
                var stride = strides[axis];
                var count = size[axis];
                var line = new byte[count];
                for (var start = 0; start < gaps.Length; ++start)
                {
                    if (start / stride % count == 0)
                    {
                        MeasureLine(gaps, start, stride, line);
                    }
                }
            }
            return gaps;
        }

        private static void MeasureLine(byte[] gaps, int start, int stride, byte[] line)
        {
            for (var k = 0; k < line.Length; ++k)
            {
                line[k] = gaps[start + k * stride];
            }
            for (var k = 0; k < line.Length; ++k)
            {
                var best = (int)line[k];
                for (var j = math.max(0, k - best + 1); j < math.min(line.Length, k + best); ++j)
                {
                    best = math.min(best, math.max(line[j], math.abs(j - k)));
                }
                gaps[start + k * stride] = (byte)best;
            }
        }

        private void Upload<T>(string name, List<T> values) where T : unmanaged
        {
            var buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, math.max(1, values.Count), Marshal.SizeOf<T>());
            _buffers.Add(name, buffer);
            if (values.Count != 0)
            {
                buffer.SetData(values);
            }
        }

        private static Stamp StampOf(DefinitionStamp m)
        {
            const int Band = 0, Cap = 1, Circle = 2, Panel = 3;
            const string BandName = "band", CapName = "cap", CircleName = "circle";
            var paint = !string.IsNullOrEmpty(m.Color);
            var mark = m.Mark == BandName ? Band : m.Mark == CapName ? Cap : m.Mark == CircleName ? Circle : Panel;
            var a = mark == Cap ? 0 : (float)m.Size[0] * 0.5f;
            var round = (float)m.Round;
            return new Stamp { Mark = mark, At = Vector(m.Place), Step = Vector(m.Step), Color = paint ? PartBake.Pigments[m.Color] : 0,
                A = mark == Panel ? a - round : a, B = mark == Panel ? (float)m.Size[1] * 0.5f - round : 0, Radius = round,
                Depth = -(float)m.Depth, Soft = (float)m.Soft, Copies = math.max(1, m.Repeat),
                Along = mark == Cap ? m.Along[^1] - 'x' : 0, Back = Flag(mark == Cap && m.Along[0] == '-'),
                Mirror = Flag(!string.IsNullOrEmpty(m.Mirror)), Paints = Flag(paint) };
        }

        private static Solid SolidOf(Place p, float3 at, float3 reach, int place, int shape)
        {
            return new Solid { At = p.At + p.Turn(at) * p.Scale, X = p.X, Y = p.Y, Z = p.Z,
                Reach = (math.abs(p.X) * reach.x + math.abs(p.Y) * reach.y + math.abs(p.Z) * reach.z) * p.Scale,
                Place = place, Shape = shape, Glass = NoGlass };
        }

        private static Light LightOf(float3 at, float3 u, float3 v, float3 color)
        {
            const float Quarter = 4;
            var area = Quarter * math.length(u) * math.length(v);
            return new Light { At = at, U = u, V = v, Color = color, Facing = math.normalize(math.cross(u, v)),
                Area = area, Root = math.sqrt(area), Flux = math.dot(color, Luminance) * area };
        }

        private static Dictionary<string, float3> Colors(YardColor[] colors) =>
            (colors ?? Array.Empty<YardColor>()).ToDictionary(c => c.Name, c => Vector(c.Color));

        private static float3 Last(PartShape s) => s.Step * ((s.Copies - 1) * 0.5f);
        private static float3 Reach(PartShape s) => s.Inner + new float3(s.Round, s.Round + s.Disc + s.Ring, s.Round + s.Disc + s.Ring);
        private static float3 Vector(double[] v) => v == null ? 0 : new float3((float)v[0], (float)v[1], (float)v[2]);
        private static int Flag(bool value) => value ? 1 : 0;

        private readonly struct PartEntry
        {
            public readonly int Index;
            public readonly bool Whole;

            public PartEntry(int index, bool whole) => (Index, Whole) = (index, whole);
        }

        // Structured buffer layouts are shared with YardTrace.hlsl. HLSL flags are 32-bit integers.
        private struct Solid
        {
            public float3 At, X, Y, Z, Inner, Reach;
            public float Radius, Disc, Ring;
            public int Place, Shape, Glass;
        }

        private struct Place
        {
            public float3 At, X, Y, Z, Tint;
            public float Scale;
            public int Part;
            public float3 Turn(float3 p) => X * p.x + Y * p.y + Z * p.z;
        }

        private struct Shape
        {
            public float3 At, Inner, Step;
            public float Radius, Disc, Ring, Soft;
            public int Copies, Cuts;
        }

        private struct Stamp
        {
            public int Mark;
            public float3 At, Step, Color;
            public float A, B, Radius, Depth, Soft;
            public int Copies, Along, Back, Mirror, Paints;
        }

        private struct Part
        {
            public float3 Paint;
            public int FirstShape, EndShape, FirstStamp, EndStamp;
        }

        private struct Light
        {
            public float3 At, U, V, Color, Facing;
            public float Area, Root, Flux;
        }

        private struct Glow
        {
            public float3 At;
            public float Reach, Area, Flux;
        }

        private struct Glass
        {
            public float3 Color;
            public int Strong;
        }

        private struct Box
        {
            public float3 Low, High;
        }

        private struct Cell
        {
            public int Start, End;
            public float Gap;
        }
    }
}
