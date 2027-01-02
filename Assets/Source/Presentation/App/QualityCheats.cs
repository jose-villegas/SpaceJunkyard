#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Cheats;

namespace SpaceJunkyard.Presentation.App
{
    // A row for the level and one for each dial. The first choice of each leaves it to the device or the level.
    internal static class QualityCheats
    {
        private const string LevelKey = "quality.level";
        private const string QualityIcon = "speed";

        internal static IEnumerable<MenuEntry> Rows()
        {
            var levels = Enum.GetNames(typeof(PictureLevel)).Take((int)Quality.Highest + 1).Prepend("Device").ToArray();
            yield return new CheatRow(LevelKey, "Quality", "Quality level", QualityIcon)
                .Dropdown("Quality level", levels, () => Math.Max(0, Array.IndexOf(levels, Quality.Chosen?.ToString())),
                    step => Quality.Use(step == 0 ? null : (PictureLevel)(step - 1)));
            foreach (var dial in Quality.Dials)
            {
                var steps = dial.Steps.Prepend("Level").ToArray();
                yield return new CheatRow(dial.Key, "Quality", dial.Name, QualityIcon)
                    .Dropdown(dial.Name, steps, () => Math.Max(0, Array.IndexOf(steps, dial.Picked)),
                        step => Pick(dial, step == 0 ? null : steps[step]));
            }
        }

        private static void Pick(Dial dial, string step)
        {
            if (step != null)
            {
                dial.Pick(step);
                return;
            }
            dial.Clear();
            Quality.Apply();
        }
    }
}
#endif
