using System;
using Shared.Odometer;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // One value of a panel: its sign and word, its bar and its number. Rows below each other line up, as they get the same widths.
    internal sealed class ReadingRow : IDisposable
    {
        private readonly NumberDrum _drum;

        internal VisualElement Panel { get; }
        internal VisualElement Caption { get; }
        internal VisualElement Sign { get; }
        internal Label Label { get; } = new() { pickingMode = PickingMode.Ignore };
        internal ClayBar Bar { get; }
        internal Label Value { get; } = new() { pickingMode = PickingMode.Ignore };
        // Only for one that can run low.
        internal Pulse Beat { get; set; }

        internal ReadingRow(VisualElement host, string kind)
        {
            Panel = Part(host, "reading");
            Panel.AddToClassList($"kind-{kind}");
            (Panel.name, Label.name, Value.name) = (kind, $"{kind}-label", $"{kind}-value");
            Caption = Part(Panel, "reading-caption");
            Caption.usageHints = UsageHints.DynamicTransform;
            Sign = Part(Caption, "icon");
            Sign.AddToClassList($"reading-{kind}");
            Caption.Add(Label);
            // Part of what grows, so the word never slides under it.
            var mark = Part(Caption, "reading-low");
            mark.AddToClassList("badge");
            mark.AddToClassList("warning");
            Part(mark, "badge-sign");
            Bar = new ClayBar(kind);
            Bar.Fill.name = $"{kind}-fill";
            Bar.AddToClassList("reading-bar");
            Panel.Add(Bar);
            Bar.usageHints = UsageHints.DynamicTransform;
            Value.AddToClassList("reading-value");
            Panel.Add(Value);
            _drum = new NumberDrum(Value);
        }

        public void Dispose()
        {
            _drum.Dispose();
            Beat?.Dispose();
        }

        internal void Show(string words, float? percent, int turn)
        {
            _drum.Show(words, turn);
            if (percent is { } filled)
            {
                Bar.Show(filled);
            }
        }

        internal void Divide(float bar, float value)
        {
            Bar.style.width = bar;
            Value.style.width = value;
        }

        // At a size of one point. Before the panel knows its font there is no width to tell.
        internal float Measure(string words)
        {
            var size = Value.resolvedStyle.fontSize;
            return size > 0 && Value.panel != null ? RoleText.SizeOf(Value, words).x / size : 0;
        }

        private static VisualElement Part(VisualElement host, string name)
        {
            var part = new VisualElement { pickingMode = PickingMode.Ignore };
            part.AddToClassList(name);
            host.Add(part);
            return part;
        }
    }
}
