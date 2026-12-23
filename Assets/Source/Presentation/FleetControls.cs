using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.World.Dynamics.Orbiting;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Steps through the player's ships and buys one more like the one in view.
    internal sealed class FleetControls : IDisposable
    {
        private readonly SalvageHudSystem _bridge;
        private readonly VisualElement _panel;
        private readonly Button _previous;
        private readonly Button _next;
        private readonly VisualElement _help;
        private readonly Button _again;
        private readonly Label _words;
        private readonly Label _price;
        private readonly SalvageGuide _guide;

        internal FleetControls(VisualElement root, SalvageHudSystem bridge, SalvageGuide guide)
        {
            _bridge = bridge;
            _guide = guide;
            _panel = root.Q("selection-panel");
            _previous = _panel.Q<Button>("previous-ship");
            _next = _panel.Q<Button>("next-ship");
            _help = _next.Q("help");
            _again = root.Q<Button>("again");
            _words = _again.Q<Label>("again-words");
            _price = _again.Q<Label>("again-price");
            _previous.clicked += ShowPrevious;
            _next.clicked += ShowNext;
            _again.clicked += Buy;
            _bridge.FleetChanged += Refresh;
            _bridge.Bought += Answer;
            Refresh();
        }

        public void Dispose()
        {
            _previous.clicked -= ShowPrevious;
            _next.clicked -= ShowNext;
            _again.clicked -= Buy;
            _bridge.FleetChanged -= Refresh;
            _bridge.Bought -= Answer;
        }

        internal void Translate(ILocalizer text)
        {
            _again.tooltip = _words.text = text.Get("hud.again");
        }

        private void Refresh()
        {
            _panel.EnableInClassList("fleet", _bridge.Ships > 1);
            _help.style.display = _bridge.HelpElsewhere ? DisplayStyle.Flex : DisplayStyle.None;
            var offered = _bridge.AgainPrice > 0;
            _again.style.display = offered ? DisplayStyle.Flex : DisplayStyle.None;
            _again.SetEnabled(offered && !_bridge.Buying);
            _price.text = _bridge.Buying ? "..." : $"${_bridge.AgainPrice}";
        }

        private void ShowPrevious()
        {
            _bridge.ShowShip(-1);
        }

        private void ShowNext()
        {
            _bridge.ShowShip(1);
        }

        private void Buy()
        {
            _bridge.BuyAgain();
        }

        private void Answer(bool accepted)
        {
            GameSound.Play(accepted ? GameSound.Book.Launch : GameSound.Book.Refuse);
            if (!accepted)
            {
                _guide.Refuse();
            }
            Refresh();
        }
    }

    // What the player's other ships are up to, and the purchase under way.
    internal partial class SalvageHudSystem
    {
        internal event Action FleetChanged;
        internal event Action<bool> Bought;
        private Entity _purchase;

        internal int Ships { get; private set; }
        // Another ship than the one in view has run out of power or cannot carry out its order.
        internal bool HelpElsewhere { get; private set; }
        // Their charge in percent.
        internal List<(Entity Ship, int Charge)> Others { get; } = new();
        // For one more ship like the one in view, or 0 if there is no way to get it now.
        internal int AgainPrice { get; private set; }
        internal bool Buying => _purchase != Entity.Null;

        // Later ships in the order they were bought, or earlier ones, and round again. Their orders go on as they are.
        internal void ShowShip(int step)
        {
            using var query = EntityManager.CreateEntityQuery(typeof(ShipNumber), typeof(Collector));
            using var ships = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            var chosen = Entity.Null;
            var least = int.MaxValue;
            var here = EntityManager.HasComponent<ShipNumber>(Selected) ? Number(Selected) : 0;
            var last = 0;
            foreach (var ship in ships)
            {
                last = Math.Max(last, Number(ship));
            }
            foreach (var ship in ships)
            {
                var distance = step * (Number(ship) - here);
                distance += distance <= 0 ? last + 1 : 0;
                if (ship != Selected && distance < least)
                {
                    least = distance;
                    chosen = ship;
                }
            }
            if (chosen != Entity.Null)
            {
                SystemAPI.SetSingleton(new ShipSelection { Ship = chosen });
            }
        }

        internal void BuyAgain()
        {
            if (AgainPrice > 0 && !Buying && BuildingBerth.TryNearest(EntityManager, Selected, out var berth))
            {
                _purchase = ClayShipSystem.SendTwin(EntityManager, Selected, berth.Station);
                FleetChanged?.Invoke();
            }
        }

        private int Number(Entity ship)
        {
            return EntityManager.GetComponentData<ShipNumber>(ship).Value;
        }

        private void UpdateFleet(Entity selected)
        {
            FollowPurchase();
            Others.Clear();
            var ships = 0;
            var help = false;
            foreach (var (order, energy, ship) in SystemAPI.Query<RefRO<Collector>, RefRO<ShipEnergy>>().WithAll<ShipNumber>()
                         .WithEntityAccess())
            {
                ships++;
                if (ship == selected)
                {
                    continue;
                }
                var charge = Percent(energy.ValueRO);
                Others.Add((ship, charge));
                help |= charge == 0 || order.ValueRO.Phase is CollectionPhase.NoFuelRoute or CollectionPhase.NoBuyer;
            }
            var price = Buying ? AgainPrice : PriceAgain(selected, ships);
            if (ships != Ships || help != HelpElsewhere || price != AgainPrice)
            {
                Ships = ships;
                HelpElsewhere = help;
                AgainPrice = price;
                FleetChanged?.Invoke();
            }
        }

        private int PriceAgain(Entity selected, int ships)
        {
            if (!SystemAPI.HasComponent<ShipDesign>(selected) || !SystemAPI.TryGetSingleton<ShipSlip>(out var slip) ||
                ships >= slip.MostShips)
            {
                return 0;
            }
            var price = SystemAPI.GetComponent<ShipDesign>(selected).Price;
            if (Cash < price || !BuildingBerth.TryNearest(EntityManager, selected, out var berth))
            {
                return 0;
            }
            price += berth.Fee;
            return Cash < price ? 0 : price;
        }

        // The answer may take a while. A ship that arrived has used up its request.
        private void FollowPurchase()
        {
            if (!Buying)
            {
                return;
            }
            var accepted = !EntityManager.Exists(_purchase);
            if (!accepted)
            {
                var launch = EntityManager.GetComponentData<ShipLaunch>(_purchase);
                accepted = launch.Ship != Entity.Null;
                if (!accepted && !launch.Deal.Refused)
                {
                    return;
                }
                if (!accepted)
                {
                    ClayShipSystem.Drop(EntityManager, _purchase);
                }
            }
            _purchase = Entity.Null;
            Bought?.Invoke(accepted);
        }

        // Reserve 0% for the exact point where the command receiver shuts down.
        private static int Percent(in ShipEnergy battery)
        {
            return battery.Powered ? Math.Max(1, (int)(100 * battery.Remaining / battery.Capacity)) : 0;
        }
    }
}
