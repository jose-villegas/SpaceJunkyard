using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests.Screens
{
    // For walks that open and close panels hundreds of times and only look at where things lie at rest. A press lasts half a
    // second. Nothing that checks a press or a motion may use this.
    public partial class ShipyardTests
    {
        // What a style sheet moves or fades at the moment.
        private static readonly HashSet<(VisualElement Of, StylePropertyName What)> Changing = new();
        private Action _pressesTakeTime;

        // Once the screen is there, and until the test ends.
        private void PressesTakeNoTime()
        {
            PressesTakeTime();
            var (soft, dry) = (ClayTouch.Soft, ClayTouch.Dry);
            var before = (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut);
            (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut) = (0, 0, 0, 0, 0, 0);
            // These events only go up, so nothing hears them on the way down.
            EventCallback<TransitionRunEvent> began = evt => Changing.UnionWith(Changes(evt));
            EventCallback<TransitionEndEvent> ended = evt => Changing.ExceptWith(Changes(evt));
            EventCallback<TransitionCancelEvent> cancelled = evt => Changing.ExceptWith(Changes(evt));
            var roots = Object.FindObjectsByType<UIDocument>().Select(document => document.rootVisualElement).Where(root => root != null).ToList();
            foreach (var root in roots)
            {
                root.RegisterCallback(began);
                root.RegisterCallback(ended);
                root.RegisterCallback(cancelled);
            }
            _pressesTakeTime = () =>
            {
                (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut) = before;
                foreach (var root in roots)
                {
                    root.UnregisterCallback(began);
                    root.UnregisterCallback(ended);
                    root.UnregisterCallback(cancelled);
                }
            };
        }

        private void PressesTakeTime()
        {
            _pressesTakeTime?.Invoke();
            _pressesTakeTime = null;
            Changing.Clear();
        }

        // The icon of a panel. Without time for a press its faces do not roll either, and nothing else is told to move less.
        private void Toggle(Button icon)
        {
            var reduced = UiMotion.Reduced;
            UiMotion.Reduced |= _pressesTakeTime != null;
            try
            {
                SpaceJunkyardTests.Submit(icon);
            }
            finally
            {
                UiMotion.Reduced = reduced;
            }
        }

        private static IEnumerable<(VisualElement, StylePropertyName)> Changes<T>(TransitionEventBase<T> evt) where T : TransitionEventBase<T>, new()
        {
            return evt.stylePropertyNames.Select(name => ((VisualElement)evt.target, name));
        }
    }
}
