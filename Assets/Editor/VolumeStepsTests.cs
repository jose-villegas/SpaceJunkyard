using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        [TestCase(0, 0.2f, null)]
        [TestCase(0.001f, 0.2f, 0f)]
        [TestCase(0.199f, 0.2f, 0f)]
        [TestCase(0.2f, 0.4f, 0f)]
        [TestCase(0.201f, 0.4f, 0.2f)]
        [TestCase(0.3f, 0.4f, 0.2f)]
        [TestCase(0.599f, 0.6f, 0.4f)]
        [TestCase(0.6f, 0.8f, 0.4f)]
        [TestCase(0.601f, 0.8f, 0.6f)]
        [TestCase(0.999f, 1f, 0.8f)]
        [TestCase(1, null, 0.8f)]
        public void APressGoesToTheFirstStepOnItsSide(float volume, float? louder, float? quieter)
        {
            Assert.AreEqual((louder, quieter), (VolumeSteps.Next(volume, 1), VolumeSteps.Next(volume, -1)));
        }

        // How much of the bar is full, from 0 to 1.
        internal static float Bar(VisualElement menu, string volume)
        {
            var loud = menu.Q(volume).Q(className: "loud");
            return loud.style.visibility == Visibility.Hidden ? 0 : loud.style.scale.value.value.x;
        }

        // Heard at once, seen on its way, and with the one picture that it has had from the start.
        [UnityTest]
        public IEnumerator TheBarOfAVolumeGlidesWithoutANewPicture()
        {
            // Unity leaves out the last step of a scale that is only a hundred thousandth away.
            const float Near = 0.0001f;
            yield return new EnterPlayMode();
            GameSound.Player.SetVolume(GameSound.Effects, 1);
            yield return InLauncher(Steps);

            IEnumerator Steps(VisualElement menu, PanelSettings settings)
            {
                var (less, more) = (menu.Q<Button>("effects-less"), menu.Q<Button>("effects-more"));
                Assert.AreEqual(1, Bar(menu, "effects"), "There as Settings open");
                yield return Seconds(1);
                AssertSign(more, ButtonRole.Refused, "locked-ink");
                AssertSign(less, ButtonRole.Plain, "button-ink");
                // To the nearest pixel, plus may be one wider than any minus. Then it needs a face of its own once it is raised.
                var raised = new[] { less, menu.Q<Button>("ambience-less") }.Any(each => Pixels(each) == Pixels(more)) ? 0 : 1;
                var (pictures, bars) = (FacePictures.Count + raised, FacePictures.CountOf(PaletteTests.Named("sign")));
                Assert.Greater(bars, 0);
                try
                {
                    foreach (var step in new[] { 0.8f, 0.6f, 0.4f, 0.2f, 0 })
                    {
                        var (before, seen) = (Bar(menu, "effects"), 0);
                        SpaceJunkyardTests.Submit(less);
                        Assert.AreEqual(step, Loud("effects"), "Heard at once");
                        Assert.AreEqual(step == 0, less.ClassListContains("locking"), "It turns grey as softly as a lock");
                        // Longer on a slow machine, but not for ever.
                        for (var began = Time.realtimeSinceStartup; Time.realtimeSinceStartup < began + (Mathf.Abs(Bar(menu, "effects") - step) < Near ? 0.6f : 5);)
                        {
                            yield return null;
                            var bar = Bar(menu, "effects");
                            Assert.IsTrue(bar <= before && bar >= step, $"{bar} on the way from {before} to {step}");
                            seen += bar < before && bar > step + Near ? 1 : 0;
                            before = bar;
                            Assert.AreEqual(bars, FacePictures.CountOf(PaletteTests.Named("sign")), $"Pictures of the bar on the way to {step}");
                            Assert.LessOrEqual(FacePictures.Count, pictures, $"Pictures on the way to {step}");
                        }
                        Assert.Greater(seen, 0, $"It glides to {step}");
                        Assert.AreEqual(step, Bar(menu, "effects"), Near);
                        Assert.AreEqual(pictures, FacePictures.Count, $"Pictures at {step}, plus is {Pixels(more)} and minus {Pixels(less)}");
                    }
                    AssertSign(less, ButtonRole.Refused, "locked-ink");
                    AssertSign(more, ButtonRole.Plain, "button-ink");

                    // Back and forth before the bar arrives.
                    foreach (var button in new[] { more, more, less, more, less })
                    {
                        SpaceJunkyardTests.Submit(button);
                        yield return null;
                    }
                    Assert.AreEqual(0.2f, Loud("effects"));
                    yield return Seconds(0.6f);
                    Assert.AreEqual(0.2f, Bar(menu, "effects"), Near);

                    UiMotion.Reduced = true;
                    SpaceJunkyardTests.Submit(more);
                    Assert.AreEqual((0.4f, 0.4f), (Loud("effects"), Bar(menu, "effects")), "At once");

                    // Without its launcher nothing moves the bar any more.
                    UiMotion.Reduced = false;
                    SpaceJunkyardTests.Submit(more);
                    GameObject.Find("Launcher").GetComponent<Launcher>().enabled = false;
                    yield return Seconds(0.6f);
                    Assert.AreEqual((0.6f, 0.4f), (Loud("effects"), Bar(menu, "effects")), "Left where it was");
                }
                finally
                {
                    UiMotion.Reduced = false;
                    GameSound.Player.SetVolume(GameSound.Effects, 1);
                }
            }

            Vector2Int Pixels(Button button)
            {
                return Vector2Int.RoundToInt(button.scaledPixelsPerPoint * button.layout.size);
            }

            void AssertSign(Button button, string role, string ink)
            {
                Assert.AreEqual(role, ButtonRole.All.Single(button.ClassListContains), button.name);
                AssertColour(PaletteTests.Named(ink), button.resolvedStyle.unityBackgroundImageTintColor, $"The sign of {button.name}");
            }
        }
    }
}
