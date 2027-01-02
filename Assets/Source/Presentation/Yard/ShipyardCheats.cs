#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using Shared.Cheats;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;
#endif

namespace SpaceJunkyard.Presentation.Yard
{
    internal sealed partial class Shipyard
    {
        partial void EnterCheats();
        partial void LeaveCheats();
        // Keeps a ship that cheats made from quietly taking the place of the player's own.
        partial void AskBeforeSaving(ref bool ask);
        // A drag has ended, as a step of its own if it changed anything.
        partial void NoteDrag(bool changed);

#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
        private const string ReplaceTrial = "Replace the saved design?";
        private const string TrialReason = "This ship came from a cheat.";
        private const string ReplaceAnswer = "Replace";
        private static readonly int[] Sizes = { 16, 64, 128 };
        private CheatScreen _cheats;
        // The revision that the last drag left.
        private int _dragged = -1;
        // The ledger may not have settled the last loan yet.
        private bool _awaiting;
        // How long the clay of the last edit took to show, and since when the next one is awaited.
        private (int Revision, float Since, float Took) _lag = (-1, -1, 0);

        partial void EnterCheats()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _cheats = new CheatScreen(root)
            {
                LetGo = LetGo, Remember = RememberHands, ChipArea = ChipArea, MoneyChanged = Refitting ? AwaitMoney : ChangeMoney,
                Funds = Refitting ? null : () => _economy.Funds
            };
            root.schedule.Execute(MeasureClay).Every(0);
            if (Refitting)
            {
                root.schedule.Execute(FollowMoney).Every(0);
            }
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
            ask = _draft.Trial;
            if (ask)
            {
                var revision = _draft.Revision;
                var path = DraftPath;
                var personal = _draft.Home.Path != null;
                var target = personal ? ShipFile.Find(path, _catalog) : null;
                Ask(opener: "save", _ => new QuestionText
                {
                    Level = MessageLevel.Warning, Title = _ => ReplaceTrial, Reason = TrialReason,
                    Do = ReplaceAnswer, Role = ButtonRole.Take, Sign = Question.Disk
                }, () =>
                {
                    if (!Closed && _draft.Revision == revision && DraftPath == path)
                    {
                        if (personal && target == null)
                        {
                            _hud.Notify("yard.saveFailed", MessageLevel.Error);
                            return;
                        }
                        SaveDesign(target);
                    }
                });
            }
        }

        partial void NoteDrag(bool changed)
        {
            if (changed)
            {
                _dragged = _draft.Revision;
            }
        }

        // Takes the last parts off, or adds one of each kind of part in turn, until there are this many. Wings are never added,
        // as so many would stand in each other's way. Once no place is left the parts overlap.
        internal static void Fill(ShipBlueprint ship, ShipBlueprint example, ShipCatalog catalog, int size)
        {
            var kinds = new List<string>();
            foreach (var module in catalog.Modules)
            {
                if (module.HasJoin && module.Id != ShipClay.Wing)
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
            var room = true;
            while (ship.Parts.Count < size)
            {
                var id = kinds[ship.Parts.Count % kinds.Count];
                var pose = Pose.identity;
                room = room && SpotSearch.TryFind(catalog, id, ship, example, out pose);
                pose = room ? pose : new Pose(Crowded(ship), Quaternion.identity);
                ship.Parts.Add(new ShipPart { Id = id, Position = pose.position, Rotation = pose.rotation, Join = ship.Join });
            }
        }

        // The spot on the hull that is the farthest from the middles of all other parts.
        private static Vector3 Crowded(ShipBlueprint ship)
        {
            var (best, most) = (Vector3.zero, 0f);
            for (var cell = 0; SpotSearch.OnHull(ref cell, out var place);)
            {
                var (spot, nearest) = ((Vector3)place, float.MaxValue);
                foreach (var part in ship.Parts)
                {
                    nearest = part.Id == ShipClay.Hull ? nearest : Mathf.Min(nearest, Vector3.Distance(part.Position, spot));
                }
                (best, most) = nearest > most ? (spot, nearest) : (best, most);
            }
            return best;
        }

        private void LoadForCheats(int index)
        {
            if (Closed)
            {
                return;
            }
            if (index == 0)
            {
                LoadExample(true);
            }
            else
            {
                ResetDraft();
            }
            _draft.Trial = true;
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
            _draft.Trial = true;
        }

        private void ChangeMoney()
        {
            if (Closed)
            {
                return;
            }
            _budget = Refitting ? ReadBudget() : new YardBudget(_economy.Funds + GameCheats.Credit);
            _hud.ChangeBudget(_budget);
            _inspected = -1;
            Refresh();
        }

        // A refit is paid from the flight's money, where the ledger puts the loan a little later. Any other change of that
        // money is not for the yard, which keeps the budget it opened with.
        private void AwaitMoney()
        {
            _awaiting = true;
        }

        private void FollowMoney()
        {
            if (_awaiting && !CashCredit.Pending(Manager))
            {
                _awaiting = false;
                ChangeMoney();
            }
        }

        // The view and the choice as they are before fingers land. Of what happens to the ship only a drag is undone, not
        // a name typed before or a button pressed.
        private Action RememberHands()
        {
            var (yaw, pitch, zoom, pivot, returning, chosen, tap) = (_yaw, _pitch, _zoom, _pivot, _returning, Chosen, _emptyTap);
            var revision = _draft.Revision;
            return () =>
            {
                if (Closed)
                {
                    return;
                }
                (_yaw, _pitch, _zoom, _pivot, _returning, _emptyTap) = (yaw, pitch, zoom, pivot, returning, tap);
                var dragged = _draft.Revision != revision && _draft.Revision == _dragged;
                if (dragged)
                {
                    _draft.Undo();
                }
                if (dragged || _draft.Revision == revision)
                {
                    Chosen = chosen;
                }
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
