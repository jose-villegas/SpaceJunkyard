using System;
using Shared.Localization;
using Shared.Odometer;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // Fuel, energy and cargo of a ship, one below the other. The words begin on one line, the bars on a second, and the numbers end on
    // a third. A long number takes its room from its own bar, so none of the three lines moves.
    internal sealed class ShipReadings : IDisposable
    {
        // A bar and the number after it, in points: on a small phone, and everywhere else.
        private const float SlimBar = 43;
        private const float SlimValue = 35;
        private const float UsualBar = 50;
        private const float UsualValue = 42;
        // A shorter bar no longer shows how full the hold is.
        private const float LeastBar = 16;
        private const float LeastSize = 11;

        private readonly VisualElement _panel;
        private readonly Reading _fuel;
        private readonly Reading _energy;
        private readonly Reading _cargo;
        private readonly IconDrum _exposure;
        private int _fuelShown;
        private int _energyShown;
        private ShipCargo _cargoShown;

        internal VisualElement Panel => _panel;
        internal Reading Fuel => _fuel;
        internal Reading Energy => _energy;
        internal Reading Cargo => _cargo;

        internal ShipReadings(VisualElement host)
        {
            _panel = new VisualElement { pickingMode = PickingMode.Ignore };
            _panel.AddToClassList("readings");
            host.Add(_panel);
            _fuel = new Reading(_panel, "fuel");
            _energy = new Reading(_panel, "energy");
            _cargo = new Reading(_panel, "cargo");
            _energy.Sign.AddToClassList("drum");
            var shadow = Face("reading-shadow");
            var sun = Face("reading-sun");
            _exposure = new IconDrum(_energy.Sign, shadow, sun);
            _fuel.Beat = Beat(_fuel, _fuel.Sign);
            // The sun only grows: a lighter yellow would come close to white.
            _energy.Beat = Beat(_energy, shadow);
            _cargo.Beat = Beat(_cargo, null);
            _panel.RegisterCallback<GeometryChangedEvent>(Fit);
        }

        public void Dispose()
        {
            _panel.UnregisterCallback<GeometryChangedEvent>(Fit);
            _exposure.Dispose();
            _fuel.Dispose();
            _energy.Dispose();
            _cargo.Dispose();
            _panel.RemoveFromHierarchy();
        }

        internal void Translate(ILocalizer text)
        {
            _fuel.Label.text = text.Get("hud.fuel");
            _energy.Label.text = text.Get("hud.energy");
            _cargo.Label.text = text.Get("hud.cargo");
        }

        // Numbers roll, but not from one ship to the next.
        internal void ShowFuel(int percent, bool low, bool roll = true)
        {
            _fuel.Show($"{percent}%", percent, roll ? percent.CompareTo(_fuelShown) : 0);
            _fuelShown = percent;
            _fuel.Panel.EnableInClassList("low", low);
            _fuel.Beat.Show(low);
        }

        internal void ShowEnergy(int percent, bool sunlit, bool low, bool roll = true)
        {
            _energy.Show($"{percent}%", percent, roll && percent > 0 ? percent.CompareTo(_energyShown) : 0);
            _energyShown = percent;
            _exposure.Show(sunlit, roll);
            _energy.Beat.Show(low);
        }

        internal void ShowCargo(ShipCargo cargo, bool roll = true)
        {
            roll &= cargo.Capacity == _cargoShown.Capacity;
            var turn = roll ? cargo.Count.CompareTo(_cargoShown.Count) : 0;
            _cargoShown = cargo;
            _cargo.Panel.tooltip = $"{cargo.Count}/{cargo.Capacity}";
            _cargo.Show(Fit(), 100f * cargo.Count / Mathf.Max(1, cargo.Capacity), turn);
        }

        // Another ship: what was low before is no news.
        internal void Meet()
        {
            _fuel.Beat.Meet();
            _energy.Beat.Meet();
            _cargo.Beat.Meet();
        }

        private void Fit(GeometryChangedEvent evt)
        {
            _cargo.Show(Fit(), null, 0);
        }

        // Gives all three bars and numbers their widths, and returns what the hold can say in its own.
        private string Fit()
        {
            var slim = _panel.GetFirstAncestorOfType<SafeArea>()?.ClassListContains("slim") == true;
            var room = slim ? (Bar: SlimBar, Value: SlimValue) : (Bar: UsualBar, Value: UsualValue);
            _fuel.Divide(room.Bar, room.Value);
            _energy.Divide(room.Bar, room.Value);
            var (all, alone) = ($"{_cargoShown.Count}/{_cargoShown.Capacity}", $"{_cargoShown.Count}");
            var usual = _panel.resolvedStyle.fontSize;
            var fit = Number(_cargo.Measure(all), _cargo.Measure(alone), usual, room.Value, room.Bar + room.Value);
            _cargo.Value.style.fontSize = fit.Size < usual ? fit.Size : StyleKeyword.Null;
            _cargo.Divide(room.Bar + room.Value - fit.Width, fit.Width);
            return fit.Alone ? alone : all;
        }

        // First the bar gives way, then the letters get smaller, and at last the bar alone tells how full the hold is. The count is always
        // whole. The widths of the words are those at a size of one point.
        internal static (float Size, bool Alone, float Width) Number(float all, float alone, float usual, float value, float both)
        {
            var room = both - LeastBar;
            var size = all * usual <= room ? usual : Mathf.Min(LeastSize, usual);
            var tooLong = all * size > room;
            return (size, tooLong, Mathf.Clamp(Mathf.Ceil((tooLong ? alone : all) * size), value, both));
        }

        private VisualElement Face(string name)
        {
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.AddToClassList("face");
            face.AddToClassList(name);
            _energy.Sign.Add(face);
            return face;
        }

        private static Pulse Beat(Reading reading, VisualElement tint)
        {
            return new Pulse(reading.Panel).AddCaption(reading.Caption, reading.Label, reading.Bar, tint)
                .Add(reading.Bar, 0.16f, 0.26f, tint != null ? reading.Fill : null, bar: true, forced: 0.4f);
        }

        // Its sign and word, its bar and its number.
        internal sealed class Reading : IDisposable
        {
            private readonly NumberDrum _drum;

            internal VisualElement Panel { get; }
            internal VisualElement Caption { get; }
            internal VisualElement Sign { get; }
            internal Label Label { get; } = new() { pickingMode = PickingMode.Ignore };
            internal VisualElement Bar { get; }
            internal VisualElement Fill { get; }
            internal Label Value { get; } = new() { pickingMode = PickingMode.Ignore };
            internal Pulse Beat { get; set; }

            internal Reading(VisualElement host, string kind)
            {
                Panel = Part(host, "reading");
                Panel.AddToClassList($"kind-{kind}");
                Caption = Part(Panel, "reading-caption");
                Caption.usageHints = UsageHints.DynamicTransform;
                Sign = Part(Caption, "icon");
                Sign.AddToClassList($"reading-{kind}");
                Caption.Add(Label);
                // After the word, where nothing else lies.
                var mark = Part(Panel, "reading-low");
                mark.AddToClassList("badge");
                mark.AddToClassList("warning");
                Part(mark, "badge-sign");
                Bar = Part(Panel, "reading-bar");
                Bar.usageHints = UsageHints.DynamicTransform;
                Fill = Part(Bar, "reading-fill");
                Fill.AddToClassList($"fill-{kind}");
                Value.AddToClassList("reading-value");
                Panel.Add(Value);
                _drum = new NumberDrum(Value);
            }

            public void Dispose()
            {
                _drum.Dispose();
                Beat.Dispose();
            }

            internal void Show(string words, float? percent, int turn)
            {
                _drum.Show(words, turn);
                if (percent is { } filled)
                {
                    Fill.style.width = Length.Percent(filled);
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
}