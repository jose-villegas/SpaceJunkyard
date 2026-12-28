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
                var pictures = FacePictures.Count;
                try
                {
                    foreach (var step in new[] { 0.8f, 0.6f, 0.4f, 0.2f, 0 })
                    {
                        var (before, seen) = (Bar(menu, "effects"), 0);
                        SpaceJunkyardTests.Submit(less);
                        Assert.AreEqual(step, Loud("effects"), "Heard at once");
                        Assert.AreEqual(step == 0, less.ClassListContains("locking"), "It turns grey as softly as a lock");
                        for (var until = Time.realtimeSinceStartup + 0.6f; Time.realtimeSinceStartup < until || Bar(menu, "effects") != step && seen < 100;)
                        {
                            yield return null;
                            var bar = Bar(menu, "effects");
                            Assert.IsTrue(bar <= before && bar >= step, $"{bar} on the way from {before} to {step}");
                            seen += bar < before && bar > step ? 1 : 0;
                            before = bar;
                            Assert.AreEqual(pictures, FacePictures.Count, $"Pictures on the way to {step}");
                        }
                        Assert.Greater(seen, 0, $"It glides to {step}");
                        Assert.AreEqual(step, Bar(menu, "effects"));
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
                    Assert.AreEqual(0.2f, Bar(menu, "effects"));

                    UiMotion.Reduced = true;
                    SpaceJunkyardTests.Submit(more);
                    Assert.AreEqual((0.4f, 0.4f), (Loud("effects"), Bar(menu, "effects")), "At once");
                }
                finally
                {
                    UiMotion.Reduced = false;
                    GameSound.Player.SetVolume(GameSound.Effects, 1);
                }
            }

            void AssertSign(Button button, string role, string ink)
            {
                Assert.AreEqual(role, ButtonRole.All.Single(button.ClassListContains), button.name);
                AssertColour(PaletteTests.Named(ink), button.resolvedStyle.unityBackgroundImageTintColor, $"The sign of {button.name}");
            }
        }
    }
}
