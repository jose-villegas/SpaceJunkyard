using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Messages
{
    // One message: the icon of its level, then its words, and an amount if there is one. Signs.uss gives it its look and its
    // colours on every screen.
    internal sealed class MessageRow : VisualElement
    {
        // Words that are too long for one line wait, run past their end at this speed in points per second, wait and go back.
        private const float Waits = 2;
        private const float Speed = 30;
        private const float WaitsAtEnd = 1.5f;
        private const float GoesBack = 0.3f;
        // Between the last letter and the soft edge, in points.
        private const float Air = 4;
        private const float Slack = 0.5f;

        private readonly RoleText _words = new();
        private readonly RoleText _value = new();
        private readonly VisualElement _window;
        private readonly VisualElement _receipt;
        // Where the words go on out of sight.
        private readonly VisualElement _before;
        private readonly VisualElement _after;
        private float _ran;
        private Action _focus;
        private Clickable _click;
        private VisualElement _focusSign;

        private float Hidden => _words.layout.width - _window.layout.width;
        // So far that the last letter stands clear of the soft edge.
        private float Way => Hidden + _after.layout.width + Air;
        // When the words have rested at their end and go back.
        private float Rested => Waits + Way / Speed + WaitsAtEnd;
        // The seconds until all of its words have been in sight, the last ones for a moment.
        internal float Unseen => _window != null && Hidden > Slack ? Mathf.Max(0, Rested - _ran) : 0;
        internal bool SeenWhole => Unseen <= 0;
        // From its top to its first line, where it has room for more than one.
        internal float Lead => _words.layout.y;

        internal MessageRow(bool oneLine = false, bool receipt = false)
        {
            AddToClassList("message");
            var mark = new VisualElement();
            mark.AddToClassList("mark");
            Add(mark);
            _words.AddToClassList("words");
            if (oneLine)
            {
                _window = new VisualElement();
                _window.AddToClassList("window");
                _window.Add(_words);
                _before = EdgeFades.Add(_window, "fade-left", EdgeFades.Edge.Left);
                _after = EdgeFades.Add(_window, "fade-right", EdgeFades.Edge.Right);
                _words.usageHints = UsageHints.DynamicTransform;
                // The soft edges are there from the start, and also while somebody holds the message.
                _window.RegisterCallback<GeometryChangedEvent>(_ => Run(0));
                _words.RegisterCallback<GeometryChangedEvent>(_ => Run(0));
            }
            _value.AddToClassList("value");
            _value.style.display = DisplayStyle.None;
            if (receipt)
            {
                _receipt = new VisualElement();
                _receipt.AddToClassList("receipt-copy");
                _receipt.Add(_words);
                _receipt.Add(_value);
                Add(_receipt);
                _receipt.RegisterCallback<GeometryChangedEvent>(_ => FitReceipt());
                _words.RegisterCallback<GeometryChangedEvent>(_ => FitReceipt());
                _value.RegisterCallback<GeometryChangedEvent>(_ => FitReceipt());
            }
            else
            {
                Add(_window ?? _words);
                Add(_value);
            }
        }

        internal void FocusOnTap(Action focus)
        {
            var was = _focus != null;
            _focus = focus;
            if (was == (focus != null))
            {
                return;
            }
            focusable = focus != null;
            EnableInClassList("message-focus", focusable);
            if (focusable)
            {
                _click ??= new Clickable(Activate);
                _focusSign ??= new VisualElement { pickingMode = PickingMode.Ignore };
                _focusSign.AddToClassList("message-focus-sign");
                Add(_focusSign);
                this.AddManipulator(_click);
                RegisterCallback<NavigationSubmitEvent>(Submit);
            }
            else
            {
                _focusSign.RemoveFromHierarchy();
                this.RemoveManipulator(_click);
                UnregisterCallback<NavigationSubmitEvent>(Submit);
            }
        }

        private void Submit(NavigationSubmitEvent evt)
        {
            Activate();
            evt.StopPropagation();
        }

        private void Activate()
        {
            GameSound.Press(_focus);
        }

        // Nothing to say hides it.
        internal void Show(MessageLevel? level, string words = "", string value = "")
        {
            style.display = level.HasValue ? DisplayStyle.Flex : DisplayStyle.None;
            _words.Say(words);
            _value.Say(value);
            _value.style.display = value.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            foreach (var (each, look) in MessageLevels.Looks)
            {
                EnableInClassList(look, each == level);
            }
            _ran = 0;
            Run(0);
            FitReceipt();
        }

        private void FitReceipt()
        {
            if (_receipt == null || !(_receipt.layout.width > 0) || !(_value.layout.width > 0 && _value.layout.height > 0))
            {
                return;
            }
            var width = _receipt.layout.width - _value.layout.width - _value.resolvedStyle.marginLeft;
            var words = _words.Words;
            var line = RoleText.SizeOf(_words, words).y;
            var inline = RoleText.SizeOf(_words, words, Mathf.Max(1, width)).y;
            var below = width < RoleText.WidestWord(_words, words) + Slack ||
                inline > 2 * line + Slack;
            _receipt.EnableInClassList("stacked", below);

            // The words wrap after flex gives them a width. Reserve their wrapped height and the amount's line if it moved below.
            var height = below
                ? RoleText.SizeOf(_words, words, _receipt.layout.width).y + _value.layout.height
                : Mathf.Max(inline, _value.layout.height);
            _receipt.style.minHeight = Mathf.Ceil(height);
        }

        // Real seconds, for as long as nobody holds the message. If it leaves once they are read, they stay at their end.
        internal void Run(float seconds, bool leaves = false)
        {
            if (_window == null)
            {
                return;
            }
            _ran = leaves && !SeenWhole ? Mathf.Min(_ran + seconds, Rested) : _ran + seconds;
            var hidden = Hidden;
            var x = hidden > Slack ? -Along(_ran, Way) : 0;
            _before.EnableInClassList("shown", x < -Slack);
            _after.EnableInClassList("shown", hidden + x > Slack);
            if (_words.style.translate.value.x.value != x)
            {
                _words.style.translate = new Translate(x, 0);
            }
        }

        // How far the words have run after this time.
        private static float Along(float seconds, float way)
        {
            var runs = way / Speed;
            var at = Mathf.Repeat(seconds, Waits + runs + WaitsAtEnd + GoesBack);
            var back = (at - Waits - runs - WaitsAtEnd) / GoesBack;
            return way * Mathf.Min(Mathf.Clamp01((at - Waits) / runs), 1 - Mathf.Clamp01(back));
        }
    }
}
