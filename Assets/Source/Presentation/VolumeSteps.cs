using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // How loud a group of sounds is: less, a bar in steps, more. A volume between two steps, as older games saved it, stays until the
    // next press.
    internal sealed class VolumeSteps : IDisposable
    {
        internal const int Steps = 5;
        // So close to a step it is that step.
        private const float Near = 0.01f;

        private readonly string _group;
        private readonly Button _less;
        private readonly Button _more;
        private readonly VisualElement _loud;

        internal float Value
        {
            get => GameSound.Player.GetVolume(_group);
            set
            {
                GameSound.Player.SetVolume(_group, value);
                Show();
            }
        }

        internal VolumeSteps(VisualElement row, string group)
        {
            _group = group;
            (_less, _more) = (row.Q<Button>(className: "less"), row.Q<Button>(className: "more"));
            var bar = row.Q(className: "volume-bar");
            // What the last one left on the same row.
            bar.Clear();
            _loud = new VisualElement { pickingMode = PickingMode.Ignore };
            _loud.AddToClassList("loud");
            bar.Add(_loud);
            for (var i = 1; i < Steps; i++)
            {
                var notch = new VisualElement { pickingMode = PickingMode.Ignore };
                notch.AddToClassList("notch");
                notch.style.left = Length.Percent(100f * i / Steps);
                bar.Add(notch);
            }
            _less.clicked += Lower;
            _more.clicked += Raise;
            Show();
        }

        public void Dispose()
        {
            _less.clicked -= Lower;
            _more.clicked -= Raise;
        }

        private void Lower()
        {
            GameSound.Press(() => Go(Mathf.CeilToInt(Value * Steps - Near) - 1));
        }

        private void Raise()
        {
            GameSound.Press(() => Go(Mathf.FloorToInt(Value * Steps + Near) + 1));
        }

        // The tap that follows is as loud as chosen. At an end the bar beside the button says why nothing happens.
        private void Go(int step)
        {
            if (step is < 0 or > Steps)
            {
                GameSound.Act(GameSound.Book.Refuse);
                return;
            }
            Value = (float)step / Steps;
        }

        private void Show()
        {
            var value = Value;
            _loud.style.width = Length.Percent(100 * value);
            ButtonRole.Give(_less, value * Steps < Near ? ButtonRole.Refused : ButtonRole.Plain);
            ButtonRole.Give(_more, value * Steps > Steps - Near ? ButtonRole.Refused : ButtonRole.Plain);
        }
    }
}
