using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace SpaceJunkyard.Tests.App
{
    internal class AppIconTests
    {
        [Test]
        public void DefaultIcon_UsesTheFullSquare()
        {
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            Assert.That(icons, Has.Length.EqualTo(1));
            AssertTexture(icons[0], "SpaceJunkyard");
        }

        [Test]
        public void Android_EveryAdaptiveSizeHasTheRocketOverTheBackground()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Assert.Ignore("Android Build Support is not installed.");
            }

            var target = NamedBuildTarget.Android;
            var slots = PlayerSettings.GetSupportedIconKinds(target)
                .SelectMany(kind => PlayerSettings.GetPlatformIcons(target, kind))
                .Where(slot => slot.maxLayerCount == 2).ToArray();
            Assert.That(slots.Select(slot => slot.width), Is.EquivalentTo(new[] { 81, 108, 162, 216, 324, 432 }));
            foreach (var slot in slots)
            {
                AssertTexture(slot.GetTexture(0), "Background");
                AssertTexture(slot.GetTexture(1), "Foreground");
            }
        }

        private static void AssertTexture(Texture2D icon, string name)
        {
            Assert.That(AssetDatabase.GetAssetPath(icon), Is.EqualTo($"Assets/Art/AppIcon/{name}.png"));
            Assert.That(icon.width, Is.EqualTo(1024));
            Assert.That(icon.height, Is.EqualTo(icon.width));
        }
    }
}
