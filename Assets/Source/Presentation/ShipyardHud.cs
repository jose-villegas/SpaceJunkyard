using System;
using System.Collections.Generic;
using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    internal sealed class ShipyardHud : IDisposable
    {
        private const int MaxProblems = 2;
        private static readonly Dictionary<ShipNeeds, string> Essentials = new()
        {
            [ShipNeeds.Drive] = "drive.booster", [ShipNeeds.Fuel] = "tank.standard", [ShipNeeds.Power] = ShipClay.Wings,
            [ShipNeeds.Collector] = "collector.scoop", [ShipNeeds.Hold] = "hold.standard"
        };
        private static readonly string[] Buttons =
        {
            "remove", "blend", "undo", "reset", "example", "save", "open", "launch", "cancel"
        };
        private static readonly string[] Tools = { "place", "offset", "turn" };

        private readonly VisualElement _root;
        private readonly VisualElement _tray;
        private readonly VisualElement _design;
        private readonly VisualElement _edits;
        private readonly VisualElement _tools;
        private readonly TextField _name;
        private readonly Label _status;
        private readonly Label _tag;
        private readonly Label _tip;
        private readonly IVisualElementScheduledItem _tipEnd;
        private readonly NumberDrum _cost;
        private readonly NumberDrum _left;
        private readonly NumberDrum _cargo;
        private readonly NumberDrum _flights;
        private readonly List<(ShipModule Module, Button Card)> _cards = new();
        private readonly List<string> _looseParts = new();
        private readonly YardBudget _budget;
        private readonly IDisposable _language;
        private ILocalizer _text;
        private ShipSpecs _specs;
        private ShipInspection _inspection;
        private bool _bare = true;
        // The capabilities of the ship as it arrived, if it is here for a refit.
        private ShipSpecs? _aboard;
        private bool _changed;
        private string _notice;
        private string _tagged;

        internal VisualElement Space { get; }
        internal string DefaultName => _text.Get("yard.name");
        // What the panels leave free, in points.
        internal Rect Bench => Rect.MinMaxRect(_tray.worldBound.xMax, _edits.worldBound.yMax, _design.worldBound.xMin,
            _tools.worldBound.yMin);

        internal event Action<string> Tapped;
        internal event Action<string, int, Vector2> DraggedOut;
        internal event Action<string> Renamed;

        internal ShipyardHud(VisualElement root, ShipCatalog catalog, in YardBudget budget)
        {
            _root = root;
            _budget = budget;
            Space = root.Q("space");
            _tray = root.Q("tray");
            _design = root.Q("design");
            _edits = root.Q("edits");
            _tools = root.Q("tools");
            _name = root.Q<TextField>("ship-name");
            _status = root.Q<Label>("status");
            _tag = root.Q<Label>("tag");
            _tip = root.Q<Label>("tool-tip");
            _tipEnd = _tip.schedule.Execute(() => _tip.RemoveFromClassList("shown"));
            _tipEnd.Pause();
            foreach (var name in Tools)
            {
                var tool = root.Q(name);
                tool.RegisterCallback<PointerEnterEvent>(_ => ShowTip(tool));
                tool.RegisterCallback<FocusEvent>(_ => ShowTip(tool));
            }
            _cost = new NumberDrum(root.Q<Label>("cost"));
            _left = new NumberDrum(root.Q<Label>("left"));
            _cargo = new NumberDrum(root.Q<Label>("cargo"));
            _flights = new NumberDrum(root.Q<Label>("flights"));
            _name.RegisterValueChangedCallback(ReadName);
            foreach (var module in catalog.Modules)
            {
                if (!module.Root)
                {
                    AddCard(module);
                }
            }
            _language = GameLanguage.Watch(Translate);
        }

        public void Dispose()
        {
            _language.Dispose();
            _name.UnregisterValueChangedCallback(ReadName);
            _cost.Dispose();
            _left.Dispose();
            _cargo.Dispose();
            _flights.Dispose();
        }

        // The bench now holds a ship in service. Compare every change with it.
        internal void ShowRefit(in ShipSpecs aboard)
        {
            _aboard = _specs = aboard;
            _root.Q("yard").AddToClassList("refit");
            Translate(_text);
        }

        internal void On(string button, Action pressed)
        {
            _root.Q<Button>(button).clicked += () => GameSound.Press(pressed);
        }

        internal bool OverTray(Vector2 position)
        {
            return _tray.worldBound.Contains(position);
        }

        // What the controls leave of the screen, measured from its middle in halves of its height, with up as positive.
        internal Rect FreeSpace()
        {
            var screen = Space.worldBound;
            var half = screen.height / 2;
            var bench = Bench;
            return Rect.MinMaxRect((bench.xMin - screen.center.x) / half, (screen.center.y - bench.yMax) / half,
                (bench.xMax - screen.center.x) / half, (screen.center.y - bench.yMin) / half);
        }

        internal void MarkTool(string tool)
        {
            foreach (var name in Tools)
            {
                _root.Q(name).EnableInClassList("active", name == tool);
            }
        }

        // The field reports a name only once it loses focus.
        internal void CommitName()
        {
            if (_name.text != _name.value)
            {
                Renamed?.Invoke(_name.text);
            }
        }

        internal void Show(ShipDraft draft, in ShipInspection inspection, int selected)
        {
            _notice = null;
            var last = _specs;
            _specs = draft.Specs;
            _bare = draft.Blueprint.Parts.Count == 1;
            _changed = _aboard != null && draft.Changed;
            _cost.Show(Dollars(_budget.Cost(_specs.Price)), _specs.Price.CompareTo(last.Price));
            _left.Show(Dollars(_budget.Left(_specs.Price)), last.Price.CompareTo(_specs.Price));
            _cargo.Show($"{_specs.CargoCapacity}", _specs.CargoCapacity.CompareTo(last.CargoCapacity));
            _flights.Show($"{_specs.FlightsPerRefuel}", _specs.FlightsPerRefuel.CompareTo(last.FlightsPerRefuel));
            if (_aboard is { } aboard)
            {
                Compare("cargo-was", aboard.CargoCapacity, _specs.CargoCapacity);
                Compare("flights-was", aboard.FlightsPerRefuel, _specs.FlightsPerRefuel);
            }
            _root.Q("left").EnableInClassList("over", _budget.Over(_specs.Price) > 0);
            foreach (var (module, card) in _cards)
            {
                card.Q("price").EnableInClassList("over", _budget.Over(_specs.Price + module.Price) > 0);
            }
            _name.SetValueWithoutNotify(draft.Blueprint.Name);
            _root.Q("undo").SetEnabled(draft.CanUndo);
            _root.Q("remove").SetEnabled(selected >= 0);
            var soft = draft.IsSoft(selected);
            _root.Q("blend").SetEnabled(soft != null);
            _root.Q("blend").EnableInClassList("active", soft == true);
            Judge(draft.Blueprint, inspection);
        }

        // Updates the verdict on the design. A notice stays until the next edit.
        internal void Judge(ShipBlueprint blueprint, in ShipInspection inspection)
        {
            _inspection = inspection;
            _looseParts.Clear();
            for (var i = 0; i < blueprint.Parts.Count; i++)
            {
                var id = blueprint.Parts[i].Id;
                if ((inspection.Loose >> i & 1) != 0 && !_looseParts.Contains(id))
                {
                    _looseParts.Add(id);
                }
            }
            _root.Q("launch").EnableInClassList("ready", inspection.Ready);
            ShowDetails();
        }

        // Nothing may change once the ship is paid for, or while the habitat decides.
        internal void Lock(bool locked)
        {
            _root.SetEnabled(!locked);
        }

        internal void Notify(string key, bool problem)
        {
            _notice = key;
            ShowStatus(_text.Get(key), problem ? "warning" : "done");
            if (problem)
            {
                GameSound.Act(GameSound.Book.Refuse);
            }
        }

        internal void NotifyFull()
        {
            Notify("yard.full", true);
        }

        internal void ShowTag(string id, Vector2 position)
        {
            if (_tagged != id)
            {
                _tagged = id;
                _tag.text = ModuleName(id);
                _tag.style.display = DisplayStyle.Flex;
            }
            _tag.style.left = position.x;
            _tag.style.top = position.y;
        }

        internal void HideTag()
        {
            if (_tagged != null)
            {
                _tagged = null;
                _tag.style.display = DisplayStyle.None;
            }
        }

        private void AddCard(ShipModule module)
        {
            var card = new Button(() => GameSound.Press(() => Tapped?.Invoke(module.Id))) { name = module.Id };
            card.AddToClassList("card");
            card.Add(new Label { name = "title", pickingMode = PickingMode.Ignore });
            var line = new VisualElement { pickingMode = PickingMode.Ignore };
            line.AddToClassList("row");
            line.Add(new Label { name = "effect", pickingMode = PickingMode.Ignore });
            line.Add(new Label(Dollars(module.Price)) { name = "price", pickingMode = PickingMode.Ignore });
            card.Add(line);
            card.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (card.HasPointerCapture(evt.pointerId) && !OverTray(evt.position))
                {
                    // Losing the pointer also cancels the button's tap.
                    card.ReleasePointer(evt.pointerId);
                    DraggedOut?.Invoke(module.Id, evt.pointerId, evt.position);
                }
            });
            _root.Q("modules").Add(card);
            _cards.Add((module, card));
        }

        private void Compare(string label, int before, int after)
        {
            _root.Q<Label>(label).text = before == after ? "" : $"{before} >";
        }

        private void ReadName(ChangeEvent<string> evt)
        {
            Renamed?.Invoke(evt.newValue);
        }

        private void Translate(ILocalizer text)
        {
            _text = text;
            GameLanguage.ApplyFont(_root, text.Language);
            foreach (var name in Buttons)
            {
                _root.Q<Button>(name).text = text.Get("yard." + name);
            }
            foreach (var name in Tools)
            {
                // An icon has no words of its own.
                _root.Q(name).tooltip = text.Get("yard." + name);
            }
            _tip.RemoveFromClassList("shown");
            _root.Q<Label>("parts-label").text = text.Get("yard.parts");
            _root.Q<Label>("included").text = text.Get("yard.included");
            _root.Q<Label>("cost-label").text = text.Get(_aboard == null ? "yard.cost" : "yard.refitCost");
            _root.Q<Label>("left-label").text = text.Get("yard.left");
            _root.Q<Label>("cargo-label").text = text.Get("hud.cargo");
            _root.Q<Label>("flights-label").text = text.Get("yard.flights");
            _root.Q<Label>("energy-label").text = text.Get("hud.energy");
            _root.Q<Label>("burn-label").text = text.Get("yard.burn");
            foreach (var (module, card) in _cards)
            {
                card.Q<Label>("title").text = ModuleName(module.Id);
                card.Q<Label>("effect").text = Effect(module);
            }
            _tagged = null;
            ShowDetails();
        }

        // Names an icon for a moment when a finger, the mouse or the focus gets there.
        private void ShowTip(VisualElement tool)
        {
            _tip.text = tool.tooltip;
            _tip.AddToClassList("shown");
            _tipEnd.ExecuteLater(1600);
        }

        private void ShowDetails()
        {
            var energy = $"{_specs.EnergyCapacity:0}";
            if (_specs.SolarChargePerSecond > 0)
            {
                energy += "  " + _text.Format("yard.charge", "n", _specs.SolarChargePerSecond);
            }
            _root.Q<Label>("energy").text = energy;
            _root.Q<Label>("burn").text = _specs.BurnSeconds > 0 ? Seconds(_specs.BurnSeconds) : "-";
            if (_notice != null)
            {
                _status.text = _text.Get(_notice);
                return;
            }
            var lines = new List<string>();
            if (_inspection.Over > 0)
            {
                lines.Add(_text.Format("yard.over", "amount", Dollars(_inspection.Over)));
            }
            if (_bare)
            {
                lines.Add(_text.Get("yard.hint"));
            }
            if (!_specs.Flightworthy)
            {
                lines.Add(_text.Format("yard.missing", "parts", Missing()));
            }
            if (_looseParts.Count > 0)
            {
                lines.Add(_text.Format("yard.loose", "parts", string.Join(", ", _looseParts.ConvertAll(ModuleName))));
            }
            if (_inspection.WingsBlocked)
            {
                lines.Add(_text.Get("yard.blocked"));
            }
            if (_inspection.Stranded)
            {
                lines.Add(_text.Get("yard.stranded"));
            }
            if (_inspection.Dry)
            {
                lines.Add(_text.Get("yard.reserve"));
            }
            if (lines.Count == 0 && _aboard != null && !_changed)
            {
                ShowStatus(_text.Get("yard.refitHint"), "");
                return;
            }
            if (lines.Count == 0 && _inspection.Checking)
            {
                ShowStatus(_text.Get("yard.checking"), "");
                return;
            }
            var ready = lines.Count == 0;
            if (lines.Count > MaxProblems)
            {
                // The rest show up as these are fixed.
                lines.RemoveRange(MaxProblems, lines.Count - MaxProblems);
            }
            ShowStatus(ready ? _text.Get("yard.complete") : string.Join("\n", lines), ready ? "done" : "warning");
        }

        private void ShowStatus(string message, string mood)
        {
            _status.text = message;
            _status.EnableInClassList("done", mood == "done");
            _status.EnableInClassList("warning", mood == "warning");
        }

        private string Missing()
        {
            var names = new List<string>();
            foreach (var (need, module) in Essentials)
            {
                if ((_specs.Missing & need) != 0)
                {
                    names.Add(ModuleName(module));
                }
            }
            return string.Join(", ", names);
        }

        private string Effect(in ShipModule module)
        {
            var specs = new ShipSpecs();
            specs.Add(module);
            return specs switch
            {
                { CargoCapacity: > 0 } => $"{_text.Get("hud.cargo")} +{specs.CargoCapacity}",
                { FuelCapacity: > 0 } => _text.Get("hud.fuel"),
                { SolarChargePerSecond: > 0 } => _text.Get("hud.energy"),
                { BurnSeconds: > 0 } => _text.Get("yard.burn"),
                _ => _text.Get("hud.collect")
            };
        }

        private string ModuleName(string id)
        {
            return _text.Get("module." + id);
        }

        private string Seconds(float seconds)
        {
            return _text.Format("yard.seconds", "n", Mathf.Round(seconds * 100) / 100);
        }

        private static string Dollars(long amount)
        {
            return amount < 0 ? $"-${-amount}" : $"${amount}";
        }
    }
}
