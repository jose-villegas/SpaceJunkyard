using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // One more like the ship in view, with its picture and price, and then the player's ships, always in the order they were
    // bought. A tap on one shows it. The first tile stays in its place when nothing can be bought, and asks before it buys. Why
    // a purchase came to nothing shows on top of the list.
    internal sealed class FleetControls : IDisposable
    {
        // From here on a price is written short, as the tile keeps its size. The question says all of it.
        private const int LongPrice = 10000;

        private readonly SalvageHudSystem _bridge;
        // It is where a long list or a refusal wants to be on a small screen.
        private readonly IconToggle _map;
        private readonly VisualElement _mapPanel;
        private readonly PopUp _refusal = new() { name = "refusal", Edge = Vector2.right, Closable = PopUp.UnderAMouse };
        private readonly VisualElement _panel;
        private readonly IconToggle _toggle;
        private readonly PanelBadge _state;
        private readonly VisualElement _row;
        private readonly FleetList _list;
        private readonly BuyQuestion _question;
        private readonly List<Tile> _tiles = new();
        private readonly List<VisualElement> _coming = new();
        private readonly Button _again;
        private readonly Label _price;
        private readonly VisualElement _picture;
        private readonly PanelBadge _offer;
        private readonly WaitingDots _buying;
        private readonly IVisualElementScheduledItem _measure;
        private ILocalizer _text;
        private Refusal _reason;
        private bool _pictured;
        private bool _pushed;
        // How far down the map went before it made room.
        private float _mapBottom;
        // The refusal has its own words and size, not those of the one before it.
        private bool _came;
        // The player opened the map after the refusal came or the list was opened.
        private bool _mapLast;
        private int _count;
        private Entity _inView;
        // The list has been at the ship in view, or was closed when the flight began.
        private bool _found;

        // As long as the question before buying covers the flight.
        internal event Action<bool> Covers
        {
            add => _question.Covers += value;
            remove => _question.Covers -= value;
        }

        // The tile that buys.
        internal Button Offer => _again;
        private Button InView => _tiles.Find(tile => tile.Button.ClassListContains("chosen"))?.Button;

        // The question lies in the document on top, or the money would stay bright.
        internal FleetControls(VisualElement root, VisualElement top, SalvageHudSystem bridge, IconToggle map)
        {
            _bridge = bridge;
            _map = map;
            _mapPanel = root.Q("orbit-panel");
            _panel = root.Q("fleet-panel");
            _panel.Add(_refusal);
            _toggle = new IconToggle(_panel, "Fleet", PanelSize.Open);
            _state = _panel.Q<PanelBadge>("fleet-state");
            _row = _panel.Q("fleet-row");
            _list = new FleetList(_panel);
            _again = _row.Q<Button>("again");
            _price = _again.Q<Label>("again-price");
            _picture = _again.Q("again-picture");
            _offer = _again.Q<PanelBadge>("again-state");
            _buying = _again.Q<WaitingDots>("again-buying");
            _list.Watch(_again);
            // Out of sight in every look that a tile first comes with, so that its face is worked out in a quiet frame before.
            foreach (var looks in new[] { new[] { ButtonRole.Trade }, new[] { ButtonRole.Choice }, new[] { ButtonRole.Choice, "chosen" } })
            {
                var coming = new VisualElement { name = "coming-tile" };
                coming.style.display = DisplayStyle.None;
                coming.AddToClassList("tile");
                Array.ForEach(looks, coming.AddToClassList);
                _panel.Add(coming);
                _coming.Add(coming);
            }
            _again.clicked += Buy;
            _toggle.Tapped += PreferList;
            _list.Changed += MakeRoom;
            _list.Moved += Reveal;
            _bridge.FleetChanged += Refresh;
            _bridge.Bought += Answer;
            _refusal.RegisterCallback<GeometryChangedEvent>(Measure);
            _mapPanel.RegisterCallback<GeometryChangedEvent>(Measure);
            _panel.RegisterCallback<GeometryChangedEvent>(Measure);
            _measure = _refusal.schedule.Execute(() =>
            {
                _came = true;
                MakeRoom();
            });
            _measure.Pause();
            _refusal.Comes += PreferRefusal;
            _refusal.Left += GiveBack;
            _map.Tapped += PreferMap;
            Refresh();
            _question = new BuyQuestion(top, bridge);
        }

        public void Dispose()
        {
            _question.Dispose();
            _list.Changed -= MakeRoom;
            _list.Moved -= Reveal;
            _list.Dispose();
            _toggle.Tapped -= PreferList;
            _again.clicked -= Buy;
            _bridge.FleetChanged -= Refresh;
            _bridge.Bought -= Answer;
            _mapPanel.UnregisterCallback<GeometryChangedEvent>(Measure);
            _panel.UnregisterCallback<GeometryChangedEvent>(Measure);
            _refusal.Comes -= PreferRefusal;
            _refusal.Left -= GiveBack;
            _refusal.RemoveFromHierarchy();
            _map.Tapped -= PreferMap;
            foreach (var tile in _tiles)
            {
                tile.Button.RemoveFromHierarchy();
            }
            _coming.ForEach(tile => tile.RemoveFromHierarchy());
            _toggle.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _again.tooltip = text.Get("hud.again");
            _question.Translate(text);
            _refusal.Reword(Why());
        }

        private void Refresh()
        {
            var ships = _bridge.Fleet;
            if (_inView != _bridge.Selected)
            {
                // The icon tells of other ships from now on.
                _inView = _bridge.Selected;
                _state.Meet();
            }
            _panel.style.display = _bridge.FleetKnown ? DisplayStyle.Flex : DisplayStyle.None;
            _toggle.Roll($"{ships.Count}", _count > 0 ? ships.Count.CompareTo(_count) : 0);
            _count = ships.Count;
            _list.Fit(ships.Count + 1);
            while (_tiles.Count < ships.Count)
            {
                var tile = new Tile(ShowShip);
                _list.Watch(tile.Button);
                _tiles.Add(tile);
                _row.Insert(_tiles.Count, tile.Button);
                ClayFaces.Dress(tile.Button);
            }
            for (var i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].Button.style.display = i < ships.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (i < ships.Count)
                {
                    var chosen = ships[i].Ship == _bridge.Selected;
                    _tiles[i].Show(ships[i], _bridge.NameOf(ships[i].Ship), chosen);
                    // What is being built stays in the picture, whichever ship is in view meanwhile.
                    if (chosen && !(_bridge.Buying && _pictured))
                    {
                        _pictured = true;
                        ShowPicture(_again, _picture, ships[i].Picture);
                    }
                }
            }
            ShowState(ships);
            ShowOffer();
            if (!_found && _bridge.FleetKnown && InView != null)
            {
                _found = true;
                Reveal();
            }
        }

        // The worst of the ships out of view. The one in view tells its own on its icon. A single ship has nothing to report
        // until a second one can be bought.
        private void ShowState(IReadOnlyList<FleetShip> ships)
        {
            if (ships.Count < 2)
            {
                _state.Show(_bridge.CanBuyAgain ? MessageLevel.Info : null, BadgeSign.More);
                return;
            }
            var (level, sign) = Worst(ships, _bridge.Selected);
            _state.Show(level, sign);
        }

        // Of the ships out of view, in whatever order they come.
        internal static (MessageLevel Level, BadgeSign Sign) Worst(IReadOnlyList<FleetShip> ships, Entity inView)
        {
            var (worst, sign) = (MessageLevel.Info, BadgeSign.Well);
            foreach (var ship in ships)
            {
                // Of what runs low, energy comes first, and work that waits for it before a ship at rest.
                if (ship.Ship != inView && (ship.Level > worst || ship.Level == worst &&
                    (ship.Doing == BadgeSign.Energy || ship.Doing == BadgeSign.Empty && sign == BadgeSign.Fuel)))
                {
                    (worst, sign) = (ship.Level, ship.Doing);
                }
            }
            return (worst, sign);
        }

        private void ShowOffer()
        {
            var dear = _bridge.AgainTooDear && !_bridge.Buying;
            ButtonLock.Set(_again, _bridge.CanBuyAgain && !_bridge.Buying);
            _price.text = PriceOnTile(_bridge.AgainPrice);
            _again.EnableInClassList("buying", _bridge.Buying);
            ButtonRole.Give(_again, dear ? ButtonRole.Refused : ButtonRole.Trade);
            _buying.Waiting = _bridge.Buying;
            if (dear)
            {
                _offer.Show(MessageLevel.Error, BadgeSign.Money);
            }
            else
            {
                // Without a free berth or with a full fleet there is none to be had either.
                _offer.Show(_again.enabledSelf ? MessageLevel.Info : null, BadgeSign.More);
            }
        }

        // A tap on the tile that buys while it is grey, and not to stop the list.
        internal bool Refuses(VisualElement control)
        {
            return control == _again && _list.Meant;
        }

        // A ship without a design has none.
        internal static string PriceOnTile(int price)
        {
            return price <= 0 ? "" : price < LongPrice ? $"${price}" : SalvageHud.Short(price);
        }

        // The photo of a design, or a rocket if it has none.
        private static void ShowPicture(Button tile, VisualElement picture, Texture2D photo)
        {
            var known = photo != null;
            tile.EnableInClassList("unknown", !known);
            picture.style.backgroundImage = known ? Background.FromTexture2D(photo) : StyleKeyword.Null;
        }

        private void Buy()
        {
            if (_list.Meant)
            {
                _question.Ask(_again);
            }
        }

        private void ShowShip(Entity ship)
        {
            if (_list.Meant)
            {
                _bridge.ShowShip(ship);
            }
        }

        private void Answer(Refusal reason)
        {
            if (reason == Refusal.None)
            {
                GameSound.Play(GameSound.Book.Launch);
            }
            else
            {
                GameSound.Act(GameSound.Book.Refuse);
                _reason = reason;
                _refusal.Show(MessageLevel.Error, Why());
            }
            Refresh();
        }

        private string Why()
        {
            return _text.Get(_reason switch
            {
                Refusal.Money => "tip.refusedMoney",
                Refusal.FleetFull => "tip.refusedFull",
                Refusal.NoYard => "tip.refusedYard",
                _ => "tip.refused"
            });
        }

        // The player turned to the other page of the map, which may be longer or shorter.
        internal void TurnMap()
        {
            if (_map.Size == PanelSize.Open)
            {
                PreferMap();
                _toggle.GiveWay(false);
            }
        }

        // Whichever came last has the column, if there is no room for all.
        private void MakeRoom()
        {
            // Another layout opened it again, and there it may reach further down.
            _pushed &= _map.Size != PanelSize.Open;
            var list = _panel.worldBound.yMax - (_toggle.Size == PanelSize.Open ? _list.Height : _panel.layout.height);
            var top = _came ? list - _refusal.resolvedStyle.marginBottom - _refusal.layout.height : list;
            var bottom = _pushed ? _mapBottom : _mapPanel.worldBound.yMax;
            var beside = !_came && _toggle.Size != PanelSize.Open && _mapPanel.ClassListContains(MapFrame.BesideFleet);
            if (_pushed || beside || !(top < bottom))
            {
                // A shorter one took the place of what needed the room, or nothing did.
                if (_pushed && top >= bottom)
                {
                    _pushed = false;
                    _map.GiveWay(false);
                }
                return;
            }
            if (_mapLast)
            {
                _refusal.Leave(MessageEnd.Aside);
                _toggle.GiveWay(list < bottom);
                return;
            }
            _pushed = true;
            _mapBottom = bottom;
            _map.GiveWay(true);
        }

        private void Measure(GeometryChangedEvent evt)
        {
            MakeRoom();
        }

        // One as large as the last comes without any change of its size, so it is measured once its words are laid out.
        private void PreferRefusal()
        {
            _mapLast = false;
            _measure.ExecuteLater(0);
        }

        private void GiveBack(MessageEnd why)
        {
            _came = false;
            _measure.Pause();
            if (_pushed && why != MessageEnd.Replaced && !_refusal.OffScreen)
            {
                MakeRoom();
            }
        }

        private void PreferMap()
        {
            _mapLast = _map.Size == PanelSize.Open;
            if (!_mapLast)
            {
                _toggle.GiveWay(false);
            }
            if (_pushed)
            {
                _refusal.Leave(MessageEnd.Aside);
            }
        }

        private void PreferList()
        {
            if (_toggle.Size == PanelSize.Open)
            {
                _mapLast = false;
                Reveal();
            }
            MakeRoom();
        }

        // It opens at the ship in view, also when the flight begins with it open. On a phone it only opens once the first layout has
        // told that it is one.
        private void Reveal()
        {
            if (_toggle.Size == PanelSize.Open)
            {
                _list.Reveal(InView);
            }
        }

        // A ship's picture with its sign. Without a picture, a rocket and the ship's number.
        private sealed class Tile
        {
            private readonly VisualElement _picture = new() { pickingMode = PickingMode.Ignore };
            private readonly Label _number = new() { pickingMode = PickingMode.Ignore };
            private readonly PanelBadge _state = new();
            private Entity _ship;

            internal Button Button { get; }

            internal Tile(Action<Entity> choose)
            {
                Button = new Button(() => choose(_ship));
                Button.AddToClassList("tile");
                Button.AddToClassList(ButtonRole.Choice);
                _picture.AddToClassList("tile-picture");
                _number.AddToClassList("tile-number");
                Button.Add(_picture);
                Button.Add(_number);
                Button.Add(_state);
            }

            internal void Show(in FleetShip ship, string name, bool chosen)
            {
                _ship = ship.Ship;
                Button.tooltip = name;
                ButtonRole.Mark(Button, "chosen", chosen);
                ShowPicture(Button, _picture, ship.Picture);
                _number.text = ship.Picture != null ? "" : $"{ship.Number}";
                _state.Show(ship.Level, ship.Doing);
            }
        }
    }
}
