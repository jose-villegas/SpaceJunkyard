using System;
using System.Collections.Generic;
using Shared.Localization;
using Shared.Press;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The four orders of a ship: two by two with their words in the open panel, or in one row with only their signs. They are the same
    // buttons, so what is locked in one is locked in the other. None of them sends the ship.
    internal sealed class ShipCommands
    {
        private readonly Dictionary<OrderAction, Button> _buttons = new();
        private readonly Dictionary<OrderAction, Label> _words = new();

        internal VisualElement Panel { get; } = Part("ship-commands");

        internal event Action<OrderAction> Chosen;

        internal ShipCommands(VisualElement host)
        {
            // In the order that they are read.
            Pair(OrderAction.Refuel, OrderAction.Refit);
            Pair(OrderAction.Collect, OrderAction.Sell);
            var low = Part("command-low");
            low.AddToClassList("badge");
            low.AddToClassList("warning");
            low.Add(Part("badge-sign"));
            _buttons[OrderAction.Refuel].Add(low);
            _buttons[OrderAction.Sell].AddToClassList("last-command");
            host.Add(Panel);
        }

        internal Button Button(OrderAction action)
        {
            return _buttons[action];
        }

        // The order of a button, or none if it is another one. On their way out they say nothing any more.
        internal OrderAction OrderOf(VisualElement control)
        {
            foreach (var (action, button) in _buttons)
            {
                if (button == control && Panel.enabledSelf)
                {
                    return action;
                }
            }
            return OrderAction.None;
        }

        internal void Translate(ILocalizer text)
        {
            foreach (var (action, words) in _words)
            {
                words.text = _buttons[action].tooltip = text.Get(Key(action));
            }
        }

        internal void Allow(OrderAction action, bool allowed)
        {
            ButtonLock.Set(_buttons[action], allowed);
        }

        internal void ShowLowFuel(bool low)
        {
            _buttons[OrderAction.Refuel].EnableInClassList("low", low);
        }

        private void Pair(OrderAction first, OrderAction second)
        {
            var pair = Part("command-pair");
            pair.Add(Command(first));
            pair.Add(Command(second));
            Panel.Add(pair);
        }

        // The face is smaller than what a finger may hit.
        private Button Command(OrderAction action)
        {
            var button = new Button(() => Chosen?.Invoke(action));
            button.name = action.ToString().ToLowerInvariant();
            button.AddToClassList("ship-command");
            // Each only opens something.
            button.AddToClassList(ButtonRole.Plain);
            var face = Part("command-face");
            face.AddToClassList(Presses.FaceClass);
            face.AddToClassList(ButtonRole.Plain);
            var sign = Part("sign");
            sign.AddToClassList($"for-{action.ToString().ToLowerInvariant()}");
            var words = new Label { pickingMode = PickingMode.Ignore };
            face.Add(sign);
            face.Add(words);
            button.Add(face);
            _buttons.Add(action, button);
            _words.Add(action, words);
            return button;
        }

        private static string Key(OrderAction action)
        {
            return action switch
            {
                OrderAction.Refuel => "hud.refuel",
                OrderAction.Refit => "hud.rebuild",
                OrderAction.Collect => "hud.collect",
                _ => "hud.sell"
            };
        }

        private static VisualElement Part(string name)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(name);
            return part;
        }
    }
}
