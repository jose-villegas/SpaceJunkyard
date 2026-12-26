#if UNITY_ENABLE_CHECKS || CHEATS_IN_RELEASE
using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Cheats;

namespace SpaceJunkyard.Presentation
{
    // A row for the level and one for each dial. The first choice of each leaves it to the device or the level.
    internal static class QualityCheats
    {
        internal static IEnumerable<MenuEntry> Rows()
        {
            var levels = Enum.GetNames(typeof(PictureLevel)).Take((int)Quality.Highest + 1).Prepend("Device").ToArray();
            yield return new CheatRow("quality.level", "Quality", "Quality level", "speed")
                .Dropdown("Quality level", levels, () => Quality.Chosen is { } level ? (int)level + 1 : 0,
                    step => Quality.Use(step == 0 ? null : (PictureLevel)(step - 1)));
            foreach (var dial in Quality.Dials)
            {
                var name = dial.When == Changes.Live ? dial.Name : $"{dial.Name} (next screen)";
                yield return new CheatRow(dial.Key, "Quality", name, "speed")
                    .Dropdown(name, dial.Steps.Prepend("Level").ToArray(), () => dial.Picked + 1, step => Pick(dial, step - 1));
            }
        }

        private static void Pick(Dial dial, int step)
        {
            if (step >= 0)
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
