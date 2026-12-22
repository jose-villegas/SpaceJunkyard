using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.Tools.Camera;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class FrameRateTests
    {
        private const int Untouched = 47;
        private int _rate;

        [SetUp]
        public void Remember()
        {
            _rate = Application.targetFrameRate;
            Application.targetFrameRate = Untouched;
        }

        [TearDown]
        public void PutBack()
        {
            PhoneFrameRate.Platform = null;
            Application.targetFrameRate = _rate;
        }

        [TestCase(RuntimePlatform.Android, 60)]
        [TestCase(RuntimePlatform.IPhonePlayer, 60)]
        [TestCase(RuntimePlatform.WindowsPlayer, Untouched)]
        [TestCase(RuntimePlatform.OSXPlayer, Untouched)]
        [TestCase(RuntimePlatform.LinuxPlayer, Untouched)]
        [TestCase(null, Untouched)]
        public void OnlyPhonesStartAtSixtyFrames(RuntimePlatform? platform, int expected)
        {
            PhoneFrameRate.Platform = platform;
            Start();
            Assert.AreEqual(expected, Application.targetFrameRate);
        }

        // A second place would quietly win over the first.
        [Test]
        public void NothingElseSetsTheRate()
        {
            var setting = Directory.GetFiles("Assets/Source", "*.cs", SearchOption.AllDirectories)
                .Where(path => Regex.IsMatch(File.ReadAllText(path), @"\b(targetFrameRate|OnDemandRendering)\b"))
                .Select(Path.GetFileName);
            CollectionAssert.AreEqual(new[] { "PhoneFrameRate.cs" }, setting);
        }

        [TestCase(30)]
        [TestCase(120)]
        [TestCase(144)]
        public void TheCameraReachesAnotherShipAsFastAtAnyRate(int rate)
        {
            for (var tenths = 1; tenths <= 10; tenths++)
            {
                Assert.AreEqual(Left(60, tenths), Left(rate, tenths), 0.05f, $"Way left after 0.{tenths} s");
            }
        }

        [TestCase(0.1f)]
        [TestCase(0.5f)]
        [TestCase(1)]
        public void AtSixtyFramesTheCameraMovesAsItAlwaysHas(float ease)
        {
            Assert.AreEqual(ease, CameraTracker.Share(ease, 1f / 60), 1e-4f);
        }

        // Share of the way to a ship that is left after so many tenths of a second.
        private static float Left(int rate, int tenths)
        {
            var left = 1f;
            for (var frame = 1; frame <= rate * tenths / 10; frame++)
            {
                left *= 1 - CameraTracker.Share((float)frame / rate, 1f / rate);
            }
            return left;
        }

        // Whatever Unity itself would call before the first scene.
        private static void Start()
        {
            var starts = typeof(PhoneFrameRate).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
                .Where(method => method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>()?.loadType ==
                    RuntimeInitializeLoadType.BeforeSceneLoad)
                .ToList();
            Assert.AreEqual(1, starts.Count, "Unity has to start it before the first scene");
            starts[0].Invoke(null, null);
        }
    }
}