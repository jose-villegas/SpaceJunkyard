using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // How loud a group of sounds is: less, a bar in steps, more. A press goes to the first step on its side of the volume. One between
    // two steps, as older games saved it, stays until then.
    internal sealed class VolumeSteps : IDisposable
    {
        internal const int Steps = 5;
        // Less of the bar has no room for two round ends.
        private const float Least = 0.02f;

        private readonly string _group;
        private readonly Button _less;
        private readonly Button _more;
        private readonly VisualElement _bar;
        private readonly VisualElement _loud;
        private readonly Glide _glide;

        internal float Value
        {
            get => GameSound.Player.GetVolume(_group);
            set => Change(value, false);
        }

        internal VolumeSteps(VisualElement row, string group)
        {
            _group = group;
            (_less, _more) = (row.Q<Button>(className: "less"), row.Q<Button>(className: "more"));
            _bar = row.Q(className: "volume-bar");
            // What the last one left on the same row.
            _bar.Clear();
            _loud = new VisualElement { pickingMode = PickingMode.Ignore };
            _loud.AddToClassList("loud");
            _bar.Add(_loud);
            for (var i = 1; i < Steps; i++)
            {
                var notch = new VisualElement { pickingMode = PickingMode.Ignore };
                notch.AddToClassList("notch");
                notch.style.left = Length.Percent(100f * i / Steps);
                _bar.Add(notch);
            }
            _glide = new Glide(_bar, Fill);
            _less.clicked += Lower;
            _more.clicked += Raise;
            _bar.RegisterCallback<GeometryChangedEvent>(Fit);
            Show(false);
        }

        public void Dispose()
        {
            _less.clicked -= Lower;
            _more.clicked -= Raise;
            _bar.UnregisterCallback<GeometryChangedEvent>(Fit);
            _glide.Stop();
        }

        // The first step above or below a volume, or null at its end.
        internal static float? Next(float volume, int way)
        {
            for (var i = way > 0 ? 0 : Steps; i is >= 0 and <= Steps; i += way)
            {
                var step = (float)i / Steps;
                if (way > 0 ? step > volume : step < volume)
                {
                    return step;
                }
            }
            return null;
        }

        private void Lower()
        {
            GameSound.Press(() => Go(-1));
        }

        private void Raise()
        {
            GameSound.Press(() => Go(1));
        }

        // The tap that follows is as loud as chosen. At an end the bar beside the button says why nothing happens.
        private void Go(int way)
        {
            if (Next(Value, way) is { } step)
            {
                Change(step, true);
            }
            else
            {
                GameSound.Act(GameSound.Book.Refuse);
            }
        }

        private void Change(float value, bool moves)
        {
            GameSound.Player.SetVolume(_group, value);
            Show(moves);
        }

        private void Show(bool moves)
        {
            if (moves && !UiMotion.Reduced)
            {
                _glide.Go(Value, UiMotion.Long);
            }
            else
            {
                _glide.Stay(Value);
            }
            Give(_less, -1, moves);
            Give(_more, 1, moves);
        }

        private void Give(Button button, int way, bool moves)
        {
            var role = Next(Value, way) == null ? ButtonRole.Refused : ButtonRole.Plain;
            if (moves && !button.ClassListContains(role))
            {
                ButtonLock.Soften(button);
            }
            ButtonRole.Give(button, role);
        }

        // Its clay comes after it, and has not heard yet how full the bar is.
        private void Fit(GeometryChangedEvent evt)
        {
            Fill(_glide.At);
        }

        // Always as wide as the bar and only stretched, so one picture is enough for every volume.
        private void Fill(float share)
        {
            var stretch = new Vector2(Mathf.Max(Least, share), 1);
            _loud.style.visibility = share > 0 ? StyleKeyword.Null : Visibility.Hidden;
            _loud.style.scale = new Scale(stretch);
            ClayFaces.Stretch(_loud, stretch);
        }
    }
}
