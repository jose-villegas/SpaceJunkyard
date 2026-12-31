using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.Yard
{
    // The yard on top of a paused flight, where a docked ship can be changed.
    internal sealed partial class Shipyard
    {
        // Null when the yard builds a new ship.
        private Entity _docked;
        private ShipFuel _tank;
        private int _cells;
        private Entity _request;
        private Scene _flight;
        private int _layer;

        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;
        private bool Refitting => _docked != Entity.Null;

        private void FindDock()
        {
            using var bays = Manager.CreateEntityQuery(typeof(RefitBay));
            if (bays.IsEmpty)
            {
                return;
            }
            _docked = bays.GetSingleton<RefitBay>().Ship;
            _tank = Manager.GetComponentData<ShipFuel>(_docked);
            _cells = Manager.GetComponentData<ShipCargo>(_docked).Count;
            // Both scenes are modelled around the origin, so the yard draws only its own layer.
            _layer = LayerMask.NameToLayer("Yard");
            _camera.cullingMask = 1 << _layer;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                MoveToYard(root);
            }
            // The active scene provides the ambient light.
            _flight = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(gameObject.scene);
        }

        private void MoveToYard(GameObject part)
        {
            if (Refitting)
            {
                foreach (var child in part.GetComponentsInChildren<Transform>(true))
                {
                    child.gameObject.layer = _layer;
                }
            }
        }

        private ShipDraft StartDraft()
        {
            if (!Refitting)
            {
                return new ShipDraft(_catalog, _hud.DefaultName);
            }
            var name = Manager.GetComponentData<ShipName>(_docked).Value.ToString();
            return new ShipDraft(_catalog, ShipDesign.Read(Manager, _docked, name),
                Manager.GetComponentData<ShipDesign>(_docked).BurnSeconds);
        }

        private YardBudget ReadBudget()
        {
            if (!Refitting)
            {
                return new YardBudget(_economy.Funds);
            }
            using var resources = Manager.CreateEntityQuery(typeof(GameResources));
            return new YardBudget(resources.GetSingleton<GameResources>().Cash,
                Manager.GetComponentData<ShipDesign>(_docked).Price);
        }

        private void SendRefit()
        {
            if (!_draft.Changed)
            {
                // The press may have waited for the check.
                GameSound.Act(GameSound.Book.Tap);
                Leave();
                return;
            }
            GameSound.Await();
            _hud.Lock(true);
            _request = ClayShipSystem.Send(Manager, new ShipRefit
            {
                Ship = _docked, Name = ShipName.From(_draft.Blueprint.Name), Specs = _draft.Specs
            }, _draft.Blueprint, _mesh, Photograph(), _inspection.Drive);
        }

        private void AwaitRefit()
        {
            if (_request == Entity.Null)
            {
                return;
            }
            if (!Manager.Exists(_request))
            {
                // The request is gone once the ship wears its new clay.
                _request = Entity.Null;
                GameSound.Act(GameSound.Book.Refit);
                Leave();
            }
            else if (Manager.GetComponentData<ShipRefit>(_request).Refused)
            {
                Destroy(Manager.GetComponentData<YardClay>(_request).Picture.Value);
                Manager.DestroyEntity(_request);
                _request = Entity.Null;
                _mesh.hideFlags = HideFlags.None;
                _hud.Lock(false);
                _hud.Notify("yard.refused", MessageLevel.Error);
            }
        }

        private void Leave()
        {
            if (Closed)
            {
                return;
            }
            _leaving = true;
            LetGo();
            DropTaps();
            // The check may still finish before the scene unloads.
            _launching = false;
            _hud.Lock(true);
            SceneManager.SetActiveScene(_flight);
            SceneManager.UnloadSceneAsync(gameObject.scene);
        }

        // Returns true if the clay was paid for, so it is no longer the yard's to free.
        private bool Undock()
        {
            // Play Mode can end with the yard open, after the ECS world is gone along with all the clay it owned.
            if (Unity.Entities.World.DefaultGameObjectInjectionWorld is not { IsCreated: true })
            {
                return false;
            }
            var sold = ClayShipSystem.Owns(Manager, _mesh);
            if (Refitting)
            {
                if (Manager.Exists(_request) && !Manager.GetComponentData<ShipRefit>(_request).Accepted)
                {
                    // It closes with the bay, and its picture belongs to nobody else.
                    Destroy(Manager.GetComponentData<YardClay>(_request).Picture.Value);
                }
                RefitBay.Close(Manager);
            }
            return sold;
        }
    }
}
