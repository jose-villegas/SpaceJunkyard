using System;
using Shared.Press;
using Shared.Sound;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Skin
{
    // Every button and slider of a screen feels like soft clay: it gives way, sounds and is felt. One for each screen, made
    // after everything else that listens on its root. Button.press-none is left out.
    internal sealed class ClayTouch : IDisposable
    {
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
        private readonly ClayFaces _faces;
        private readonly InputInUse _input;
        private readonly ListBrake _lists;
        // Whether the last thing the player did was with a finger, not with a mouse or keys.
        private static bool _byFinger;
        private static Color _dentDark;
        private static Color _dentLight;

        internal event Action<VisualElement, PressSource> Locked
        {
            add => _presses.Locked += value;
            remove => _presses.Locked -= value;
        }

        static ClayTouch()
        {
            GameSound.Refused += Refuse;
        }

        internal ClayTouch(VisualElement root, Scene scene)
        {
            _root = root;
            _byFinger = false;
            _root.RegisterCallback<PointerDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<KeyDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<NavigationSubmitEvent>(Notice, TrickleDown.TrickleDown);
            _root.RegisterCallback<CustomStyleResolvedEvent>(Paint);
            Paint(_root.customStyle);
            _faces = new ClayFaces(root, scene);
            _input = new InputInUse(root);
            _lists = new ListBrake(root);
            _taps = new ButtonTaps(root, GameSound.Tap);
            _presses = new Presses(root, Soft, Dry);
            _presses.Pressed += Feel;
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
            _faces.Dispose();
            _input.Dispose();
            _lists.Dispose();
            _root.UnregisterCallback<CustomStyleResolvedEvent>(Paint);
            _root.UnregisterCallback<PointerDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.UnregisterCallback<KeyDownEvent>(Notice, TrickleDown.TrickleDown);
            _root.UnregisterCallback<NavigationSubmitEvent>(Notice, TrickleDown.TrickleDown);
        }

        // The view owns the gesture. Only once it was a tap may its non-pickable sign give way.
        internal static void Tap(VisualElement control, bool touch)
        {
            if (!UiMotion.Reduced)
            {
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = control;
                control.SendEvent(submit);
            }
            Feel(control, touch ? PressSource.Touch : PressSource.Mouse);
            GameSound.Tap();
        }

        internal static bool FromPointer(EventBase evt) => evt is NavigationSubmitEvent &&
            evt.target is VisualElement { pickingMode: PickingMode.Ignore } control && control.ClassListContains(Presses.PressClass);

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

        private static void Paint(CustomStyleResolvedEvent evt)
        {
            Paint(evt.customStyle);
        }

        // The hollow has the colours of the palette, as everything on the screen.
        private static void Paint(ICustomStyle style)
        {
            if (style.TryGetValue(DentDark, out var dark) && style.TryGetValue(DentLight, out var light))
            {
                (_dentDark, _dentLight) = (dark, light);
                (Soft.DentDark, Soft.DentLight) = (dark, light);
            }
        }

        // Called right before the hollow of a control is drawn. One in the groove of a row has the groove's own colours, until the lump
        // lies there.
        internal static void Tint(VisualElement face)
        {
            var own = face.customStyle;
            (Soft.DentDark, Soft.DentLight) = !face.ClassListContains("under-lump") && own.TryGetValue(DentDark, out var dark) && own.TryGetValue(DentLight, out var light)
                ? (dark, light)
                : (_dentDark, _dentLight);
        }

        private static void Notice(EventBase evt)
        {
            if (!FromPointer(evt))
            {
                _byFinger = evt is PointerDownEvent down && down.pointerType == UnityEngine.UIElements.PointerType.touch;
            }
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
            ClayFaces.Press(control.Q(className: Presses.FaceClass) ?? control, level);
        }
    }
}
