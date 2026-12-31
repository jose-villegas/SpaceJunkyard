using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;
using Direction = UnityEngine.UIElements.NavigationMoveEvent.Direction;

namespace SpaceJunkyard.Presentation.Yard
{
    // The kinds of parts to choose from. The chosen kind chosen again shows everything. The cards stay in catalogue order. The
    // filter lives exactly as long as this visit to the yard.
    internal sealed class PartsFilter
    {
        private readonly TrayChoice _choice;
        private readonly VisualElement _tray;
        private readonly VisualElement _included;
        private readonly VisualElement _count;
        private readonly IReadOnlyList<(ShipModule Module, Button Card)> _cards;
        // How far the cards of a new choice are there.
        private readonly Glide _fresh;
        private readonly Action _chosen;
        private ILocalizer _text;
        private Button _first;

        internal PartsFilter(VisualElement root, IReadOnlyList<(ShipModule Module, Button Card)> cards, TrayChoice choice, Action chosen)
        {
            _choice = choice;
            _tray = root.Q("tray");
            _included = root.Q("included");
            _count = root.Q("parts-count");
            _cards = cards;
            _chosen = chosen;
            var panel = root.Q("parts");
            var stock = root.Q("stock");
            _fresh = new Glide(panel, share => stock.style.opacity = share);
            AddChoices();
            choice.Choose(null, true, SignOf(PartKind.None));
            panel.RegisterCallback<NavigationMoveEvent>(Move, TrickleDown.TrickleDown);
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            foreach (var button in _choice.Buttons)
            {
                var caption = text.Get("filter." + button.name.Substring("filter-".Length));
                TrayChoice.Name(button, caption);
            }
            NameHandle();
        }

        private void AddChoices()
        {
            var seen = new HashSet<PartKind> { PartKind.None };
            foreach (var (module, card) in _cards)
            {
                _first ??= card;
                if (seen.Add(module.Kind))
                {
                    AddChoice(module.Kind);
                }
            }
        }

        private void AddChoice(PartKind kind)
        {
            _choice.Add("filter-" + kind.ToString().ToLowerInvariant(), SignOf(kind), button => Select(button, kind));
        }

        private static string SignOf(PartKind kind)
        {
            return kind switch
            {
                PartKind.Drive => "filter-rocket",
                PartKind.Tanks => "tank",
                PartKind.Solar => "sun",
                PartKind.Scoop => "magnet",
                PartKind.Holds => "package",
                PartKind.Beam => "beam",
                _ => "filter-funnel"
            };
        }

        private void Select(Button choice, PartKind kind)
        {
            var all = choice == _choice.Current;
            _choice.Choose(all ? null : choice, all, SignOf(all ? PartKind.None : kind));
            NameHandle();
            _included.style.display = all ? DisplayStyle.Flex : DisplayStyle.None;
            _first = null;
            foreach (var (module, card) in _cards)
            {
                var show = all || module.Kind == kind;
                card.focusable = show;
                card.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (show)
                {
                    _first ??= card;
                }
            }
            _chosen();
            _fresh.Restart(UiMotion.Short);
            _choice.Close(true);
        }

        private void NameHandle()
        {
            if (_text != null)
            {
                _choice.Handle.tooltip = _text.Format("yard.filter", "kind", _choice.Current == null ? _text.Get("filter.all") : _choice.Current.tooltip);
            }
        }

        private void Move(NavigationMoveEvent evt)
        {
            if (!_choice.IsOpen && evt.target is Button button && NextCard(button, evt.direction) is { } target)
            {
                evt.StopPropagation();
                _tray.focusController.IgnoreEvent(evt);
                target.Focus();
            }
        }

        private Button NextCard(Button from, Direction direction)
        {
            // The count is the last button above the cards.
            var above = from == _choice.Handle || (from == _count && !from.ClassListContains("open"));
            if (above && (direction == Direction.Down || (direction == Direction.Next && from == _count)))
            {
                return _first;
            }
            if (direction == Direction.Up && _first != null && _tray.Contains(from) && Mathf.Abs(from.layout.y - _first.layout.y) < 1)
            {
                return _choice.Handle;
            }
            return null;
        }
    }
}
