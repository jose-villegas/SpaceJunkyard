using System;
using Shared.Press;
using Shared.Sound;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Every button and slider of a screen feels like soft clay: it gives way, sounds and is felt. One for each screen, made
    // after everything else that listens on its root. Button.press-none is left out.
    internal sealed class ClayTouch : IDisposable
    {
        // How much of its lower edge goes into the face.
        private const float LipIn = 1;
        private const float DryLipIn = 0.25f;
        // The one table of the feel, in points and seconds.
        internal static readonly PressFeel Soft = new()
        {
            Depth = 4, Wide = 2.5f, In = 0.08f, Out = 0.38f, RefusedOut = 0.14f, Sink = 0.15f, SinkSeconds = 0.4f, Rest = 0.08f,
            Dent = 0.9f, DentRadius = 21
        };
        // A button that is switched off is dry clay.
        internal static readonly PressFeel Dry = new() { Depth = 1, Wide = 0, In = 0.04f, Out = 0.1f, Sink = 0, Dent = 0 };

        private static readonly CustomStyleProperty<Color> DentDark = new("--dent-dark");
        private static readonly CustomStyleProperty<Color> DentLight = new("--dent-light");

        // How far in a control is, for what lies under it and gives way with it: 0 once it rests.
        internal static event Action<VisualElement, float> Gave;
        private static event Action Refused;
        private static event Action<VisualElement> Closed;

        private readonly VisualElement _root;
        private readonly Presses _presses;
        private readonly ButtonTaps _taps;
        // Whether the last thing the player did was with a finger, not with a mouse or keys.
        private static bool _byFinger;

        internal event Action<VisualElement, PressSource> Locked
        {
            add => _presses.Locked += value;
            remove => _presses.Locked -= value;
        }

        internal ClayTouch(VisualElement root)
        {
            _root = root;
            _byFinger = false;
            _root.RegisterCallback<PointerDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<KeyDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<CustomStyleResolvedEvent>(Paint);
            Paint(_root.customStyle);
            _taps = new ButtonTaps(root, GameSound.Tap);
            _presses = new Presses(root, Soft, Dry);
            _presses.Pressed += Feel;
            _presses.Moved += ShadeLip;
            _presses.Moved += Tell;
            Refused += _presses.Refuse;
            Closed += _presses.Refuse;
        }

        public void Dispose()
        {
            Refused -= _presses.Refuse;
            Closed -= _presses.Refuse;
            _presses.Dispose();
            _taps.Dispose();
            _root.UnregisterCallback<CustomStyleResolvedEvent>(Paint);
            _root.UnregisterCallback<PointerDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.UnregisterCallback<KeyDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.UnregisterCallback<NavigationSubmitEvent>(Notice, TrickleDown.TrickleDown);
        }

        // What the player asked for did not happen. Only a finger feels it.
        internal static void Refuse()
        {
            if (_byFinger)
            {
                GameHaptics.Refuse();
            }
            Refused?.Invoke();
        }

        // Something else comes to lie where this one was pressed, so its hollow closes as fast as after a refusal.
        internal static void CloseQuickly(VisualElement control)
        {
            Closed?.Invoke(control);
        }

        // The lower edge goes into the face as the clay is pressed flat. Its own colour is that of the upper edge, which has no
        // width and is left alone here, so it stays right when the button changes its colours during the press.
        internal static void ShadeLip(VisualElement clay, float level, bool enabled)
        {
            var style = clay.resolvedStyle;
            var face = style.backgroundColor;
            if (level <= 0 || style.borderBottomWidth <= 0 || face.a <= 0)
            {
                PaintLip(clay, StyleKeyword.Null);
                return;
            }
            var share = Mathf.Clamp01(level) * (enabled ? LipIn : DryLipIn);
            PaintLip(clay, Color.Lerp(style.borderTopColor, face, share));
        }

        private static void Paint(CustomStyleResolvedEvent evt)
        {
            Paint(evt.customStyle);
        }

        // The hollow has the colours of the palette, as everything on the screen.
        private static void Paint(ICustomStyle style)
        {
            if (style.TryGetValue(DentDark, out var dark) && style.TryGetValue(DentLight, out var light))
            {
                (Soft.DentDark, Soft.DentLight) = (dark, light);
            }
        }

        private static void Notice(EventBase evt)
        {
            _byFinger = evt is PointerDownEvent down && down.pointerType == UnityEngine.UIElements.PointerType.touch;
        }

        private static void Feel(VisualElement control, PressSource source)
        {
            if (source == PressSource.Touch)
            {
                GameHaptics.Press();
            }
        }

        private static void Tell(VisualElement control, float level)
        {
            Gave?.Invoke(control, level);
        }

        private static void ShadeLip(VisualElement control, float level)
        {
            ShadeLip(control.Q(className: Presses.FaceClass) ?? control, level, control.enabledInHierarchy);
        }

        // Its round corners take the colours of the sides, even of sides without a width. A focus frame keeps its own.
        private static void PaintLip(VisualElement control, StyleColor color)
        {
            control.style.borderBottomColor = color;
            var framed = color.keyword != StyleKeyword.Null && control.resolvedStyle.borderLeftWidth > 0;
            control.style.borderLeftColor = control.style.borderRightColor = framed ? StyleKeyword.Null : color;
        }
    }
}
