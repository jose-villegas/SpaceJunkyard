using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Tests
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
            var (soft, dry) = (ClayTouch.Soft, ClayTouch.Dry);
            var before = (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut);
            _pressesTakeTime = () => (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut) = before;
            (soft.In, soft.Out, soft.RefusedOut, dry.In, dry.Out, dry.RefusedOut) = (0, 0, 0, 0, 0, 0);
            foreach (var root in Object.FindObjectsByType<UIDocument>().Select(document => document.rootVisualElement).Where(root => root != null))
            {
                root.RegisterCallback<TransitionRunEvent>(evt => Changing.UnionWith(Changes(evt)), TrickleDown.TrickleDown);
                root.RegisterCallback<TransitionEndEvent>(evt => Changing.ExceptWith(Changes(evt)), TrickleDown.TrickleDown);
                root.RegisterCallback<TransitionCancelEvent>(evt => Changing.ExceptWith(Changes(evt)), TrickleDown.TrickleDown);
            }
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
