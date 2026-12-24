#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using Shared.Cheats;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;
#endif

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class Shipyard
    {
        partial void EnterCheats();
        partial void LeaveCheats();
        // Keeps a ship that cheats made from quietly taking the place of the player's own.
        partial void AskBeforeSaving(ref bool ask);

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        private static readonly int[] Sizes = { 16, 64, 128 };
        private CheatScreen _cheats;
        // Stays through Reset and Open, as Undo can bring the cheated ship back.
        private bool _cheated;
        // The revision the player was asked about.
        private int _asked = -1;
        // How long the clay of the last edit took to show, and since when the next one is awaited.
        private (int Revision, float Since, float Took) _lag = (-1, -1, 0);

        partial void EnterCheats()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _cheats = new CheatScreen(root)
            {
                LetGo = LetGo, Remember = RememberHands, ChipArea = ChipArea, MoneyChanged = ChangeMoney,
                Funds = Refitting ? null : () => GameCheats.Rich ? GameCheats.Plenty : _funds
            };
            root.schedule.Execute(MeasureClay).Every(0);
            GameCheats.Enter("Yard", _cheats,
                new CheatRow("yard.load", "Ship", "Test ship", "ship", "parts").Buttons(new[] { "Mochi", "Bare" }, LoadForCheats),
                new CheatRow("yard.fill", "Ship", "Fill up to", "parts")
                    .Buttons(Array.ConvertAll(Sizes, size => size.ToString()), FillForCheats),
                Diagnostic.Reading("yard.parts", "Clay", "Parts", text => text.Append(_draft.Blueprint.Parts.Count)),
                Diagnostic.Reading("yard.lag", "Clay", "Clay delay", text => text.Append(Mathf.RoundToInt(1000 * _lag.Took)).Append(" ms")),
                Diagnostic.Reading("yard.bricks", "Clay", "Bricks", text => text.Append(_surface.Drawn ? _surface.ActiveBricks : 0)),
                Diagnostic.Reading("yard.vertices", "Clay", "Vertices", text => text.Append(_mesh.vertexCount)));
        }

        partial void LeaveCheats()
        {
            _cheats?.Dispose();
        }

        partial void AskBeforeSaving(ref bool ask)
        {
            ask = _cheated && _asked != _draft.Revision;
            if (ask)
            {
                _asked = _draft.Revision;
                _hud.Caution("Cheats were used here. Press Save again to save this ship over your own.");
                return;
            }
            _cheated = false;
        }

        // Parts of every kind in turn, on the hull while it has room.
        internal static void Fill(ShipBlueprint ship, ShipBlueprint example, ShipCatalog catalog, int size)
        {
            var kinds = new List<string>();
            foreach (var module in catalog.Modules)
            {
                if (module.HasJoin)
                {
                    kinds.Add(module.Id);
                }
            }
            for (var i = ship.Parts.Count - 1; ship.Parts.Count > size; i--)
            {
                if (ship.Parts[i].Id != ShipClay.Hull)
                {
                    ship.Parts.RemoveAt(i);
                }
            }
            while (ship.Parts.Count < size)
            {
                var id = kinds[ship.Parts.Count % kinds.Count];
                ship.Parts.Add(new ShipPart
                {
                    Id = id, Position = FreeSpot(id, ship, example, out _), Rotation = Quaternion.identity, Join = ship.Join
                });
            }
        }

        private void LoadForCheats(int index)
        {
            if (Closed)
            {
                return;
            }
            if (index == 0)
            {
                LoadExample();
            }
            else
            {
                ResetDraft();
            }
            _cheated = true;
        }

        private void FillForCheats(int index)
        {
            if (Closed)
            {
                return;
            }
            LetGo();
            var ship = JsonUtility.FromJson<ShipBlueprint>(JsonUtility.ToJson(_draft.Blueprint));
            Fill(ship, _example, _catalog, Sizes[index]);
            Replace(ship);
            _cheated = true;
        }

        private void ChangeMoney()
        {
            if (Closed)
            {
                return;
            }
            _budget = Refitting ? ReadBudget() : new YardBudget(GameCheats.Rich ? GameCheats.Plenty : _funds);
            _hud.ChangeBudget(_budget);
            _inspected = -1;
            Refresh();
        }

        // The view, the choice and the ship as they are before fingers land.
        private Action RememberHands()
        {
            var (yaw, pitch, zoom, pivot, selected, tap) = (_yaw, _pitch, _zoom, _pivot, _selected, _emptyTap);
            var ship = JsonUtility.ToJson(_draft.Blueprint);
            return () =>
            {
                if (Closed)
                {
                    return;
                }
                (_yaw, _pitch, _zoom, _pivot, _emptyTap) = (yaw, pitch, zoom, pivot, tap);
                if (JsonUtility.ToJson(_draft.Blueprint) != ship)
                {
                    _draft.Undo();
                }
                _selected = selected;
                Refresh();
            };
        }

        private Rect ChipArea()
        {
            var area = _hud.Bench;
            var size = _space.worldBound.size;
            return new Rect(area.position / size, area.size / size);
        }

        private void MeasureClay()
        {
            var now = Time.unscaledTime;
            if (_lag.Revision != _draft.Revision)
            {
                _lag.Revision = _draft.Revision;
                _lag.Since = now;
            }
            else if (_lag.Since >= 0 && !_dirty && _surface.Drawn)
            {
                _lag.Took = now - _lag.Since;
                _lag.Since = -1;
            }
        }
#endif
    }
}
