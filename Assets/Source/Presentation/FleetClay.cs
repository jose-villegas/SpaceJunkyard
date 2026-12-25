using System;
using System.Collections.Generic;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation
{
    // Makes the clay of a stored game's ships while another screen is still shown, one design after another on the workers, so
    // that the flight opens with its ships. The designs must be ones that this version can build.
    internal sealed class FleetClay : IDisposable
    {
        private readonly Dictionary<int, Mesh> _made = new();
        private ClaySurface _surface;
        private Mesh _mesh;

        internal GameSave Save { get; }
        internal bool Ready => _made.Count == Save.Designs.Length;

        internal FleetClay(GameSave save)
        {
            Save = save;
        }

        public void Dispose()
        {
            _surface?.Dispose();
            _surface = null;
            CoreUtils.Destroy(_mesh);
            _mesh = null;
            foreach (var mesh in _made.Values)
            {
                CoreUtils.Destroy(mesh);
            }
            _made.Clear();
        }

        // Every frame until it is ready.
        internal void Update()
        {
            if (Ready)
            {
                return;
            }
            var design = Save.Designs[_made.Count];
            if (_surface == null)
            {
                // No scene refers to it yet, so a scene change would unload it.
                _mesh = new Mesh { name = "Ship clay", hideFlags = HideFlags.DontUnloadUnusedAsset };
                _surface = new ClaySurface();
                _surface.Update(_mesh, ShipClay.Build(design.Blueprint), true);
                return;
            }
            _surface.Update(_mesh, default, false, 0);
            if (_surface.Light)
            {
                _surface.Dispose();
                _surface = null;
                _made.Add(design.Number, _mesh);
                _mesh = null;
            }
        }

        // A mesh of its own for each ship, which frees it with the ship.
        internal Mesh Copy(int design)
        {
            var mesh = UnityEngine.Object.Instantiate(_made[design]);
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return mesh;
        }
    }
}
