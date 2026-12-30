using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    internal sealed class YardBalanceMarks : IDisposable
    {
        internal const float BallSize = 24;
        private const float TipSize = 18;
        private const float ShaftWidth = 6;
        private const float OneEngine = 23;
        private const float MaxReach = 100;
        private const float EndOn = 0.939693f; // cos(20 degrees)
        private const float RingSize = 29;
        private const float RingGrowth = 2;
        private const float LoadLineWidth = 3;
        private const string Art = "YardBalance/";
        private const string MarkerShader = Art + "Marks";
        internal static readonly int Opacity = Shader.PropertyToID("_Opacity");

        private readonly GameObject _root;
        private readonly Mesh _quad;
        private readonly Shader _shader;
        private readonly List<Material> _materials = new();
        private readonly MeshRenderer _ball;
        private readonly MeshRenderer _load;
        private readonly MeshRenderer _shaft;
        private readonly MeshRenderer _tip;
        private readonly MeshRenderer _toward;
        private readonly MeshRenderer _away;
        private readonly YardThrustMarks _repair;
        private readonly YardThrustMarks _engines;
        private readonly MaterialPropertyBlock _properties = new();
        private GlideValue _visibility;
        private GlideValue _thrust;
        private GlideValue _faultBlend;
        private Vector3 _from;
        private Vector3 _force;
        private (Vector3 Centre, Vector3 Empty, Quaternion View, float Point, Vector3 Push, float Opacity, float Fault) _shown;
        private bool _seen;

        internal GameObject Root => _root;

        internal YardBalanceMarks(Transform ship)
        {
            _root = new GameObject(name: "Balance marks");
            _root.transform.SetParent(ship, false);
            _root.SetActive(false);
            _shader = Resources.Load<Shader>(MarkerShader);
            _quad = new Mesh
            {
                name = "Balance mark quad",
                vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                triangles = new[] { 0, 1, 2, 0, 2, 3 }
            };
            _shaft = Make(image: "shaft", order: 0);
            _load = Make(image: "load", order: 0);
            _tip = Make(image: "tip", order: 0);
            _ball = Make(image: "ball", order: 1);
            _toward = Make(image: "toward", order: 2);
            _away = Make(image: "away", order: 2);
            _repair = new YardThrustMarks(_root.transform, _shader, name: "Unbalanced thrust");
            _engines = new YardThrustMarks(_root.transform, _shader, name: "Engine shares");
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_root);
            UnityEngine.Object.Destroy(_quad);
            _repair.Dispose();
            _engines.Dispose();
            foreach (var material in _materials)
            {
                UnityEngine.Object.Destroy(material);
            }
        }

        internal void Hide(float seconds)
        {
            if (!_root.activeSelf)
            {
                return;
            }
            var (centre, empty, view, point, push, _, _) = _shown;
            Paint(false, centre, empty, view, point, push, seconds);
            _repair.FadeOut(_visibility.At * _faultBlend.At);
            _engines.FadeOut(_visibility.At * (1 - _faultBlend.At));
        }

        internal void Show(YardBalancePreview preview, Quaternion view, float point, float seconds)
        {
            var change = preview.HasAnswer && _seen && !UiMotion.Reduced;
            var balance = preview.Balance;
            var report = preview.HasAnswer && !balance.Flies && !preview.Engines.IsEmpty;
            _faultBlend.Go(report ? 1 : 0, change && _root.activeSelf ? UiMotion.Short : 0);
            _faultBlend.Pass(seconds);
            var force = preview.HasAnswer
                ? Vector3.ClampMagnitude((Vector3)(float3)(balance.Forward * balance.Push) * OneEngine, MaxReach)
                : Vector3.zero;
            if (!_force.Equals(force) || !_root.activeSelf || !change)
            {
                _from = Vector3.Lerp(_from, _force, _thrust.At);
                _force = force;
                _thrust = default;
                _thrust.Go(1, change && _root.activeSelf ? UiMotion.Middle : 0);
            }
            _thrust.Pass(seconds);
            Paint(true, preview.Fault.Centre, (Vector3)(float3)preview.Mass.Filled(0, 0), view, point,
                Vector3.Lerp(_from, _force, _thrust.At), seconds);
            _repair.Show(_visibility.At * _faultBlend.At, preview, view, point, repair: true);
            var engineOpacity = balance.Flies ? _visibility.At * (1 - _faultBlend.At) : 0;
            _engines.Show(engineOpacity, preview, view, point, repair: false);
        }

        private void Paint(bool visible, Vector3 centre, Vector3 empty, Quaternion view, float point, Vector3 push, float seconds)
        {
            _visibility.Go(visible ? 1 : 0, _seen && !UiMotion.Reduced ? UiMotion.Short : 0);
            _visibility.Pass(seconds);
            var opacity = _visibility.At;
            if (opacity <= 0)
            {
                if (_root.activeSelf)
                {
                    _root.SetActive(false);
                }
                return;
            }
            var key = (centre, empty, view, point, push, opacity, _faultBlend.At);
            if (_root.activeSelf && _shown.Equals(key))
            {
                return;
            }
            _shown = key;
            _seen = true;
            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }
            _root.transform.SetLocalPositionAndRotation(centre, view);
            _root.transform.localScale = Vector3.one * point;
            var inverse = Quaternion.Inverse(view);
            Vector2 shift = inverse * (empty - centre) / point;
            Place(_load, shift.sqrMagnitude > BallSize * BallSize / (2 * 2), shift / 2,
                new Vector2(shift.magnitude, LoadLineWidth), Vector2.SignedAngle(Vector2.right, shift), opacity);
            Place(_ball, true, Vector2.zero, Vector2.one * BallSize, 0, opacity);
            Draw(inverse * push, opacity * (1 - _faultBlend.At));
        }

        private void Draw(Vector3 push, float opacity)
        {
            var strength = push.magnitude;
            var powered = strength > 0 && opacity > 0;
            var toward = powered && push.z <= -EndOn * strength;
            var away = powered && push.z >= EndOn * strength;
            var ring = RingSize + RingGrowth * strength / OneEngine;
            Place(_toward, toward, Vector2.zero, Vector2.one * ring, 0, opacity);
            Place(_away, away, Vector2.zero, Vector2.one * ring, 0, opacity);
            var flat = (Vector2)push;
            var reach = BallSize / 2 + flat.magnitude;
            var angle = Vector2.SignedAngle(Vector2.right, flat);
            var arrow = powered && !toward && !away;
            var head = Mathf.Min(TipSize, flat.magnitude);
            var stem = reach - head * 0.5f;
            Place(_shaft, arrow, flat.normalized * (stem / 2), new Vector2(stem, ShaftWidth), angle, opacity);
            Place(_tip, arrow, flat.normalized * (reach - head / 2), new Vector2(head, TipSize), angle, opacity);
        }

        private MeshRenderer Make(string image, int order)
        {
            var item = new GameObject(image) { layer = _root.layer };
            item.transform.SetParent(_root.transform, false);
            item.AddComponent<MeshFilter>().sharedMesh = _quad;
            var renderer = item.AddComponent<MeshRenderer>();
            // A texture in a property block alone does not survive the unused-asset sweep after a single-scene load.
            var material = new Material(_shader)
            {
                renderQueue = _shader.renderQueue + order,
                mainTexture = Resources.Load<Texture2D>(Art + image)
            };
            _materials.Add(material);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.allowOcclusionWhenDynamic = false;
            return renderer;
        }

        private void Place(MeshRenderer mark, bool shown, Vector2 where, Vector2 size, float angle, float opacity)
        {
            mark.enabled = shown;
            if (shown)
            {
                mark.transform.SetLocalPositionAndRotation(where, Quaternion.Euler(0, 0, angle));
                mark.transform.localScale = new Vector3(size.x, size.y, 1);
                _properties.SetFloat(Opacity, opacity);
                mark.SetPropertyBlock(_properties);
            }
        }
    }
}
