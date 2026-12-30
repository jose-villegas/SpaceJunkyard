using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    // One mesh for all the diagnostic arrows; even a yard full of opposing engines needs one draw.
    internal sealed class YardThrustMarks : IDisposable
    {
        private const string Artwork = "YardBalance/thrust-fault";
        private const int Columns = 5;
        private const float ShaftWidth = 6;
        private const float GapWidth = 5;
        private const float TipSize = 14;
        private const float Tail = 20;
        private const float Reach = 48;
        private const float EngineReach = 33;
        private const float BallRadius = 12;
        private const float EndOn = 0.939693f;
        private const int Corners = 4;
        private const int Indices = 6;
        private const float AtlasInset = 0.5f / (96 * Columns);

        private enum Art { Shaft, Tip, Gap, Towards, Away }

        private readonly GameObject _item;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly List<Vector3> _points = new(ShipBlueprint.MaxParts * Corners * 2);
        private readonly List<Vector2> _uv = new(ShipBlueprint.MaxParts * Corners * 2);
        private readonly List<int> _indices = new(ShipBlueprint.MaxParts * Indices * 2);
        private (int Sample, Quaternion View, float Point) _shown = (-1, default, 0);
        private float _opacity;

        internal YardThrustMarks(Transform view, Material material)
        {
            _item = new GameObject(name: "Unbalanced thrust");
            _item.transform.SetParent(view, false);
            _item.SetActive(false);
            _mesh = new Mesh { name = "Unbalanced thrust" };
            _mesh.MarkDynamic();
            _item.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(material) { mainTexture = Resources.Load<Texture2D>(Artwork) };
            var renderer = _item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_item);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }

        internal void Show(float opacity, in YardThrustFault fault, ReadOnlySpan<Engine> engines, int sample, Quaternion view, float point)
        {
            Fade(engines.IsEmpty ? 0 : opacity);
            if (!_item.activeSelf)
            {
                return;
            }
            var key = (sample, view, point);
            if (!_shown.Equals(key))
            {
                _shown = key;
                Paint(fault, engines, Quaternion.Inverse(view), point);
            }
        }

        internal void Fade(float opacity)
        {
            var visible = opacity > 0;
            if (_item.activeSelf != visible)
            {
                _item.SetActive(visible);
            }
            if (!visible)
            {
                return;
            }
            if (opacity != _opacity)
            {
                _opacity = opacity;
                _material.SetFloat(YardBalanceMarks.Opacity, opacity);
            }
        }

        private void Paint(in YardThrustFault fault, ReadOnlySpan<Engine> engines, Quaternion inverse, float point)
        {
            _points.Clear();
            _uv.Clear();
            _indices.Clear();
            if (fault.Individual)
            {
                foreach (ref readonly var engine in engines)
                {
                    var place = (Vector2)(inverse * ((Vector3)(float3)engine.Place - fault.Centre)) / point;
                    Arrow(place, inverse * (Vector3)(float3)math.normalizesafe(engine.Push), 0, EngineReach);
                }
            }
            else
            {
                Vector2 line = inverse * fault.Miss / point;
                if (line.magnitude > BallRadius)
                {
                    Strip(Art.Gap, line.normalized * BallRadius, line, GapWidth);
                }
                Arrow(line, inverse * fault.Way, Tail, Reach);
            }
            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetUVs(0, _uv);
            _mesh.SetTriangles(_indices, 0);
        }

        private void Arrow(Vector2 at, Vector3 way, float tail, float reach)
        {
            if (Mathf.Abs(way.z) >= EndOn)
            {
                Quad(way.z < 0 ? Art.Towards : Art.Away, at, Vector2.right * TipSize, Vector2.up * TipSize);
                return;
            }
            Vector2 flat = way;
            var end = at + flat * reach;
            var head = flat.normalized * TipSize;
            Strip(Art.Shaft, at - flat * tail, end - head / 2, ShaftWidth);
            Strip(Art.Tip, end - head, end, TipSize);
        }

        private void Strip(Art art, Vector2 from, Vector2 to, float width)
        {
            var along = to - from;
            Quad(art, (from + to) / 2, along, Vector2.Perpendicular(along.normalized) * width);
        }

        private void Quad(Art art, Vector2 at, Vector2 across, Vector2 along)
        {
            var a = _points.Count;
            var u = (int)art / (float)Columns + AtlasInset;
            var next = ((int)art + 1) / (float)Columns - AtlasInset;
            _points.Add(at - across / 2 - along / 2);
            _points.Add(at + across / 2 - along / 2);
            _points.Add(at + across / 2 + along / 2);
            _points.Add(at - across / 2 + along / 2);
            _uv.Add(new Vector2(u, 0));
            _uv.Add(new Vector2(next, 0));
            _uv.Add(new Vector2(next, 1));
            _uv.Add(new Vector2(u, 1));
            _indices.Add(a);
            _indices.Add(a + 1);
            _indices.Add(a + 2);
            _indices.Add(a);
            _indices.Add(a + 2);
            _indices.Add(a + Corners - 1);
        }
    }
}
