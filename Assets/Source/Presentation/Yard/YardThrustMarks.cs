using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // One mesh for all the diagnostic arrows; even a yard full of opposing engines needs one draw.
    internal sealed class YardThrustMarks : IDisposable
    {
        private const string Artwork = "YardBalance/thrust-fault";
        private const int Columns = 10;
        private const float ShaftWidth = 6;
        private const float GapWidth = 5;
        private const float TipSize = 14;
        private const float Tail = 20;
        private const float Reach = 48;
        private const float EngineReach = 50;
        private const float QuietRing = 11;
        private const float BallRadius = 12;
        private const float EndOn = 0.939693f;
        private const int Corners = 4;
        private const int Indices = 6;
        private const float AtlasInset = 0.5f / (96 * Columns);

        private enum Art { Shaft, Tip, Gap, Towards, Away, EngineShaft, EngineTip, EngineTowards, EngineAway, Idle }

        private readonly GameObject _item;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly List<Vector3> _points = new(ShipBlueprint.MaxParts * Corners * 2);
        private readonly List<Vector2> _uv = new(ShipBlueprint.MaxParts * Corners * 2);
        private readonly List<int> _indices = new(ShipBlueprint.MaxParts * Indices * 2);
        private readonly YardBalanceTrail.Picture _picture;
        private (int Version, Quaternion View, float Point) _shown = (-1, default, 0);
        private float _opacity;

        internal YardThrustMarks(Transform view, Shader shader, string name, YardBalanceTrail.Picture picture)
        {
            _picture = picture;
            _item = new GameObject(name);
            _item.transform.SetParent(view, false);
            _item.SetActive(false);
            _mesh = new Mesh { name = name };
            _mesh.MarkDynamic();
            _item.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _material = new Material(shader) { mainTexture = Resources.Load<Texture2D>(Artwork) };
            var renderer = _item.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_item);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_material);
        }

        internal void Show(float opacity, YardBalanceTrail trail, Quaternion view, float point)
        {
            Fade(opacity);
            if (!_item.activeSelf)
            {
                return;
            }
            var key = (trail.Version, view, point);
            if (!_shown.Equals(key))
            {
                _shown = key;
                Paint(trail, Quaternion.Inverse(view), point);
            }
        }

        internal void FadeOut(float opacity)
        {
            if (_item.activeSelf)
            {
                Fade(opacity);
            }
        }

        private void Fade(float opacity)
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

        private void Paint(YardBalanceTrail trail, Quaternion inverse, float point)
        {
            _points.Clear();
            _uv.Clear();
            _indices.Clear();
            if (_picture == YardBalanceTrail.Picture.Gap)
            {
                Vector2 line = inverse * trail.Miss / point;
                if (line.magnitude > BallRadius)
                {
                    Strip(Art.Gap, line.normalized * BallRadius, line, GapWidth);
                }
                Arrow(line, inverse * trail.Way, Tail, Reach, true);
            }
            else
            {
                PaintEngines(trail, inverse, point);
            }
            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetUVs(0, _uv);
            _mesh.SetTriangles(_indices, 0);
        }

        private void PaintEngines(YardBalanceTrail trail, Quaternion inverse, float point)
        {
            var repair = _picture == YardBalanceTrail.Picture.Opposed;
            foreach (var engine in trail.Engines)
            {
                var reach = repair ? engine.Presence : engine.Share;
                if (reach > 0)
                {
                    Arrow(inverse * (engine.Nose - trail.Centre) / point, inverse * engine.Way, 0, EngineReach * reach, repair);
                }
                if (!repair && engine.Idle > 0)
                {
                    var ring = QuietRing * engine.Idle;
                    Quad(Art.Idle, inverse * (engine.Place - trail.Centre) / point, Vector2.right * ring, Vector2.up * ring);
                }
            }
        }

        private void Arrow(Vector2 at, Vector3 way, float tail, float reach, bool repair)
        {
            if (Mathf.Abs(way.z) >= EndOn)
            {
                var tip = repair ? (way.z < 0 ? Art.Towards : Art.Away) : (way.z < 0 ? Art.EngineTowards : Art.EngineAway);
                var size = Mathf.Min(reach, TipSize);
                Quad(tip, at, Vector2.right * size, Vector2.up * size);
                return;
            }
            Vector2 flat = way;
            var end = at + flat * reach;
            var width = Mathf.Min((flat * reach).magnitude, TipSize);
            var head = flat.normalized * width;
            Strip(repair ? Art.Shaft : Art.EngineShaft, at - flat * tail, end - head / 2, Mathf.Min(ShaftWidth, width));
            Strip(repair ? Art.Tip : Art.EngineTip, end - head, end, width);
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
