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
            Dent = 0.9f, DentRadius = 21,
            // Stronger dark and weaker light than on paper, as the game blends in linear light.
            DentDark = new Color(0.055f, 0.047f, 0.157f, 0.62f), DentLight = new Color(1, 0.973f, 0.886f, 0.17f)
        };
        // A button that is switched off is dry clay.
        internal static readonly PressFeel Dry = new() { Depth = 1, Wide = 0, In = 0.04f, Out = 0.1f, Sink = 0, Dent = 0 };

        private static event Action Refused;

        private readonly VisualElement _root;
        private readonly Presses _presses;
        private readonly ButtonTaps _taps;
        // Whether the last thing the player did was with a finger, not with a mouse or keys.
        private static bool _byFinger;

        internal ClayTouch(VisualElement root)
        {
            _root = root;
            _byFinger = false;
            _root.RegisterCallback<PointerDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<KeyDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(Notice, TrickleDown.TrickleDown);
            _taps = new ButtonTaps(root, GameSound.Tap);
            _presses = new Presses(root, Soft, Dry);
            _presses.Pressed += Feel;
            _presses.Moved += ShadeLip;
            Refused += _presses.Refuse;
        }

        public void Dispose()
        {
            Refused -= _presses.Refuse;
            _presses.Dispose();
            _taps.Dispose();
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

        // The lower edge goes into the face as the clay is pressed flat. Its own colour is that of the upper edge, which has no
        // width and is left alone here, so it stays right when the button changes its colours during the press.
        private static void ShadeLip(VisualElement control, float level)
        {
            var clay = control.Q(className: Presses.FaceClass) ?? control;
            var style = clay.resolvedStyle;
            var face = style.backgroundColor;
            if (level <= 0 || style.borderBottomWidth <= 0 || face.a <= 0)
            {
                PaintLip(clay, StyleKeyword.Null);
                return;
            }
            var share = Mathf.Clamp01(level) * (control.enabledInHierarchy ? LipIn : DryLipIn);
            PaintLip(clay, Color.Lerp(style.borderTopColor, face, share));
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
