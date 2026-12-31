using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace SpaceJunkyard.Presentation.Models
{
    // Makes the clay of a stored game's ships while another screen is still shown, one design after another on the workers, so
    // that the flight opens with its ships, and then a picture of each. The designs must be ones that this version can build.
    internal sealed class FleetClay : IDisposable
    {
        private readonly Dictionary<int, Mesh> _made = new();
        private readonly Dictionary<int, Texture2D> _pictures = new();
        private readonly Dictionary<int, DriveSetup> _drives = new();
        private readonly Func<ShipBlueprint, Mesh, Texture2D> _photograph;
        private readonly ShipCatalog _catalog;
        private ShipBalanceJob _balance;
        private JobHandle _balanceWork;
        private ClaySurface _surface;
        private Mesh _mesh;

        internal GameSave Save { get; }
        // Which state of the store it is, if it comes from there.
        internal string Revision { get; set; }
        internal bool Ready => _made.Count == Save.Designs.Length && !Unseen;
        private bool Unseen => _photograph != null && _pictures.Count < _made.Count;

        // Without someone to photograph them the ships have no pictures.
        internal FleetClay(GameSave save, Func<ShipBlueprint, Mesh, Texture2D> photograph = null, ShipCatalog catalog = null)
        {
            Save = save;
            _photograph = photograph;
            _catalog = catalog != null ? catalog : Resources.Load<ShipCatalog>(PartLibrary.CatalogResource);
        }

        public void Dispose()
        {
            if (_surface != null)
            {
                _balance.Stop();
                _balance.Dispose(_balanceWork);
            }
            _surface?.Dispose();
            _surface = null;
            CoreUtils.Destroy(_mesh);
            _mesh = null;
            foreach (var mesh in _made.Values)
            {
                CoreUtils.Destroy(mesh);
            }
            _made.Clear();
            foreach (var picture in _pictures.Values)
            {
                CoreUtils.Destroy(picture);
            }
            _pictures.Clear();
            _drives.Clear();
        }

        // Every frame until it is ready. A frame takes one picture at most.
        internal void Update()
        {
            if (Ready)
            {
                return;
            }
            if (Unseen)
            {
                var seen = Save.Designs[_pictures.Count];
                _pictures.Add(seen.Number, _photograph(seen.Blueprint, _made[seen.Number]));
                return;
            }
            var design = Save.Designs[_made.Count];
            if (_surface == null)
            {
                // No scene refers to it yet, so a scene change would unload it.
                _mesh = new Mesh { name = "Ship clay", hideFlags = HideFlags.DontUnloadUnusedAsset };
                _surface = new ClaySurface();
                _balance = new ShipBalanceJob(design.Blueprint, _catalog);
                _balanceWork = _balance.Schedule();
                JobHandle.ScheduleBatchedJobs();
                _surface.Update(_mesh, ShipClay.Build(design.Blueprint), true);
                return;
            }
            _surface.Update(_mesh, default, false, 0);
            if (_surface.Light && _balanceWork.IsCompleted)
            {
                _balanceWork.Complete();
                _drives.Add(design.Number, _balance.Drive());
                _balance.Dispose(_balanceWork);
                _surface.Dispose();
                _surface = null;
                _made.Add(design.Number, _mesh);
                _mesh = null;
            }
        }

        internal DriveSetup Drive(int design)
        {
            return _drives[design];
        }

        // It belongs to whoever takes it. The next ship of the design finds none here.
        internal Texture2D TakePicture(int design)
        {
            if (_pictures.TryGetValue(design, out var picture))
            {
                _pictures[design] = null;
            }
            return picture;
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
