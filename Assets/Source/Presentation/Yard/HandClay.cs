using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Yard
{
    // The clay of some parts off the ship, see-through. Built once where they stand, and then only moved.
    internal sealed class HandClay : IDisposable
    {
        private static readonly int Cover = Shader.PropertyToID("_Cover");
        private static readonly int From = Shader.PropertyToID("_SrcBlend");
        private static readonly int Onto = Shader.PropertyToID("_DstBlend");
        private static readonly int Depth = Shader.PropertyToID("_ZWrite");

        private readonly GameObject _wing;
        private readonly Material _depth;
        private readonly Material _clay;
        private readonly Material _panels;
        private readonly MeshRenderer _shell;
        private readonly Mesh _mesh = new() { name = "Clay in hand", indexFormat = IndexFormat.UInt32 };
        private readonly List<Transform> _wings = new();
        // Made for the first drag, as many visits to the yard have none.
        private ClaySurface _surface;
        private ClayField _field;
        private Pose _home;
        private bool _dirty;

        internal GameObject Root { get; }
        internal bool Shown => Root.activeSelf;
        // Its clay is built.
        internal bool Ready => _surface != null && !_dirty && _surface.Drawn;

        // The depth goes first, so that only the nearest clay of the part shows, and never its own far side through it.
        internal HandClay(Material depth, MeshRenderer ship, GameObject wing)
        {
            _wing = wing;
            _depth = depth;
            _clay = SeeThrough(ship.sharedMaterial);
            _panels = SeeThrough(wing.GetComponentInChildren<MeshRenderer>(true).sharedMaterial);
            Root = new GameObject("Part in hand");
            Root.transform.SetParent(ship.transform.parent, false);
            Root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _shell = Root.AddComponent<MeshRenderer>();
            Wear(_shell, _clay);
            Root.SetActive(false);
        }

        public void Dispose()
        {
            _surface?.Dispose();
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_clay);
            UnityEngine.Object.Destroy(_panels);
            UnityEngine.Object.Destroy(Root);
        }

        internal void Take(ShipBlueprint ship, IReadOnlyList<int> load)
        {
            Hide();
            _surface ??= new ClaySurface(_shell);
            var part = ship.Parts[load[0]];
            _home = new Pose(part.Position, part.Rotation.normalized);
            _field = ShipClay.Alone(part).Value;
            _field.Blend = ship.Blend;
            var count = 0;
            for (var i = 0; i < load.Count; i++)
            {
                part = ship.Parts[load[i]];
                if (i > 0)
                {
                    _field.Pieces.Add(ShipClay.Alone(part).Value.Pieces[0]);
                }
                if (ShipClay.TryMount(part, out var mast))
                {
                    ShipClay.Hang(Wing(count++), mast);
                }
            }
            for (var i = 0; i < _wings.Count; i++)
            {
                _wings[i].gameObject.SetActive(i < count);
            }
            _dirty = true;
        }

        // Takes what the workers have finished.
        internal void Update()
        {
            if (_surface != null)
            {
                _dirty = _surface.Update(_mesh, _field, _dirty, 0);
            }
        }

        // The part in hand is here, and hides this much of what is behind it.
        internal void Show(Pose place, float cover)
        {
            var swing = place.rotation * Quaternion.Inverse(_home.rotation);
            Root.transform.SetLocalPositionAndRotation(place.position - swing * _home.position, swing);
            _clay.SetFloat(Cover, cover);
            _panels.SetFloat(Cover, cover);
            Root.SetActive(true);
        }

        // The same where it was taken.
        internal void Show(float cover)
        {
            Show(_home, cover);
        }

        internal void Hide()
        {
            Root.SetActive(false);
        }

        private Transform Wing(int index)
        {
            while (_wings.Count <= index)
            {
                var wing = UnityEngine.Object.Instantiate(_wing, Root.transform).transform;
                foreach (var child in wing.GetComponentsInChildren<Transform>(true))
                {
                    // A refit draws only the yard's own layer.
                    child.gameObject.layer = Root.layer;
                }
                foreach (var renderer in wing.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Wear(renderer, _panels);
                }
                _wings.Add(wing);
            }
            return _wings[index];
        }

        private void Wear(MeshRenderer renderer, Material clay)
        {
            renderer.sharedMaterials = new[] { clay, _depth };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Material SeeThrough(Material clay)
        {
            var material = new Material(clay) { renderQueue = _depth.renderQueue + 1 };
            material.SetFloat(From, (float)BlendMode.SrcAlpha);
            material.SetFloat(Onto, (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat(Depth, 0);
            return material;
        }
    }
}
