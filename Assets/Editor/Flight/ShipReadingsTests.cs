using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.World.Garbage;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Flight
{
    // The three readings on a panel of their own, in both widths and every language.
    public class ShipReadingsTests
    {
        private static readonly (int Count, int Capacity)[] Loads = { (8, 24), (24, 24), (100, 360), (360, 360), (1234, 9999), (9999, 9999) };

        // Widths at one point: nine and four digits of Nunito, then a font that is twice and three times as wide.
        [TestCase(5.1f, 2.4f, 13, 42, 92, 13, false, 67)]
        [TestCase(5.1f, 2.4f, 11, 35, 78, 11, false, 57)]
        [TestCase(1.5f, 0.6f, 13, 42, 92, 13, false, 42)]
        [TestCase(6.5f, 3, 13, 42, 92, 11, false, 72)]
        [TestCase(10, 4.8f, 13, 42, 92, 11, true, 53)]
        public void ALongNumberTakesTheRoomOfItsBar(float all, float alone, float usual, float value, float both, float size, bool cut, float width)
        {
            Assert.AreEqual((size, cut, width), ShipReadings.Number(all, alone, usual, value, both));
        }

        [UnityTest]
        public IEnumerator TheThreeLineUpInEveryLanguage([Values(236, 206, 224, 276)] int wide)
        {
            yield return new EnterPlayMode();
            // It knows the fonts from the first screen on that asks for its words.
            using var words = GameLanguage.Watch(_ => { });
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(
                AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:ThemeStyleSheet", new[] { "Assets" }).First()));
            var holder = new GameObject("Readings");
            var document = holder.AddComponent<UIDocument>();
            document.panelSettings = settings;
            var root = document.rootVisualElement;
            foreach (var sheet in new[] { "Palette", "Signs", "Bars", "Readings" })
            {
                root.styleSheets.Add(AssetDatabase.LoadAssetAtPath<StyleSheet>($"Assets/UI/{sheet}.uss"));
            }
            // Its size alone says which phone it is.
            var area = new SafeArea();
            var screen = wide switch { 206 => new Vector2(451, 254), 224 => new Vector2(586, 330), 236 => new Vector2(845, 391), _ => new Vector2(1013, 635) };
            area.style.right = area.style.bottom = StyleKeyword.Auto;
            area.style.width = screen.x;
            area.style.height = screen.y;
            root.Add(area);
            var panel = new VisualElement();
            panel.style.width = wide;
            area.Add(panel);
            var readings = new ShipReadings(panel);
            readings.ShowFuel(100, true, false);
            readings.ShowEnergy(100, true, false, false);
            yield return null;
            yield return null;
            Assert.AreEqual((wide < 276, wide <= 224), (area.ClassListContains("compact"), area.ClassListContains("slim")));
            var languages = LanguageSet.Load(Resources.Load<LocalizationSettings>("GameLanguages"));
            foreach (var language in languages.All)
            {
                GameLanguage.ApplyFont(root, language);
                foreach (var (label, key) in new[] { (readings.Fuel.Label, "hud.fuel"), (readings.Energy.Label, "hud.energy"), (readings.Cargo.Label, "hud.cargo") })
                {
                    Assert.IsTrue(language.Table.TryGet(key, out var said), $"{language.Code}: {key}");
                    label.text = said;
                }
                foreach (var (count, capacity) in Loads)
                {
                    readings.ShowCargo(new ShipCargo { Count = count, Capacity = capacity }, false);
                    yield return null;
                    yield return null;
                    Check(readings, panel, $"{language.Code}, {wide}, {count}/{capacity}");
                }
            }
            readings.Dispose();
            Object.Destroy(holder);
            Object.Destroy(settings);
        }

        private static void Check(ShipReadings readings, VisualElement panel, string where)
        {
            var rows = new[] { readings.Fuel, readings.Energy, readings.Cargo };
            foreach (var row in rows)
            {
                Assert.AreEqual(rows[0].Bar.worldBound.xMin, row.Bar.worldBound.xMin, 0.6f, $"{where}: the bars begin on one line");
                Assert.AreEqual(rows[0].Value.worldBound.xMax, row.Value.worldBound.xMax, 0.6f, $"{where}: the numbers end on one line");
                Assert.AreEqual(panel.worldBound.xMax - 12, row.Value.worldBound.xMax, 0.6f, $"{where}: clear of the edge");
                var said = RoleText.SizeOf(row.Value, row.Value.text).x;
                Assert.LessOrEqual(said, row.Value.contentRect.width + 0.6f, $"{where}: {row.Value.text} is whole");
                Assert.GreaterOrEqual(row.Value.resolvedStyle.fontSize, 11, where);
                Assert.GreaterOrEqual(row.Bar.layout.width, 16, where);
                var mark = row.Panel.Q(className: "reading-low");
                var end = mark.resolvedStyle.display == DisplayStyle.None ? row.Caption : mark;
                Assert.LessOrEqual(end.worldBound.xMax, row.Bar.worldBound.xMin, $"{where}: {row.Label.text} ends before its bar");
            }
        }
    }
}
