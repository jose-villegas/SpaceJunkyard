#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using Shared.Cheats;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;
#endif

namespace SpaceJunkyard.Presentation
{
    internal sealed partial class SalvageHud
    {
        partial void EnterCheats();
        partial void LeaveCheats();

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        private CheatScreen _cheats;

        private static EntityManager Manager => Unity.Entities.World.DefaultGameObjectInjectionWorld.EntityManager;

        partial void EnterCheats()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _cheats = new CheatScreen(root, _resources.rootVisualElement)
            {
                Remember = _zoom.Remember, ChipArea = () => ChipArea(root)
            };
            GameCheats.Enter("Flight", _cheats,
                new CheatRow("flight.fuel", "Ship", "Fuel", "ship")
                    .Slider("Fuel", 0, 100, () => _bridge.FuelPercent, n => FlightCheats.SetFuel(Manager, _bridge.Selected, n / 100)),
                new CheatRow("flight.energy", "Ship", "Energy", "ship")
                    .Slider("Energy", 0, 100, () => _bridge.EnergyPercent, n => FlightCheats.SetEnergy(Manager, _bridge.Selected, n / 100)),
                new CheatRow("flight.cargo", "Ship", "Cargo", "ship", "cargo")
                    .Buttons(new[] { "Empty", "Full" }, n => FlightCheats.SetCargo(Manager, _bridge.Selected, n == 1)),
                new CheatRow("flight.pocket", "World", "Fill pockets", "cargo")
                    .Buttons(new[] { "Nearest", "All" }, n => FlightCheats.FillPockets(Manager, _bridge.Selected, n == 1)),
                new CheatRow("flight.buyer", "World", "Go to the buyer's berth", "ship")
                    .Button(() => FlightCheats.GoToBuyer(Manager, _bridge.Selected)),
                Diagnostic.Reading("flight.phase", "Ship", "Doing", () => _bridge.Phase.ToString()),
                Diagnostic.Reading("flight.held", "Ship", "Cargo",
                    text => text.Append(_bridge.Cargo.Count).Append('/').Append(_bridge.Cargo.Capacity)));
        }

        partial void LeaveCheats()
        {
            _cheats?.Dispose();
        }

        // Right of the money, the ship and the offer of another one, and clear of the orbit map. Below the time controls
        // where they are up there, and below the offer where it is beside them.
        private Rect ChipArea(VisualElement root)
        {
            var size = root.worldBound.size;
            var speeds = root.Q("simulation-panel").worldBound;
            var map = _shownShip == Entity.Null ? size.x : _orbitPanel.worldBound.xMin;
            var left = Mathf.Max(_resources.rootVisualElement.Q("resources-panel").worldBound.xMax,
                _shownShip == Entity.Null ? 0 : _selection.worldBound.xMax);
            var top = speeds.center.y < size.y / 2 ? speeds.yMax : 0;
            var again = root.Q("again");
            if (again.resolvedStyle.display != DisplayStyle.None)
            {
                if (again.worldBound.yMin < top)
                {
                    top = Mathf.Max(top, again.worldBound.yMax);
                }
                else
                {
                    left = Mathf.Max(left, again.worldBound.xMax);
                }
            }
            return Rect.MinMaxRect(left / size.x, top / size.y, map / size.x, 1);
        }
#endif
    }
}
