using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests.Yard
{
    public class YardBalanceTests
    {
        [Test]
        public void BalanceJobKeepsSharesByPartForThePairAndIdleBooster()
        {
            var design = ShipBlueprintTests.Mochi();
            design.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(-1.35f, -1.9f, 0), Quaternion.Euler(0, 0, -90)));
            var job = new ShipBalanceJob(design, ShipBlueprintTests.Catalog());
            try
            {
                job.Schedule().Complete();
                Assert.IsTrue(job.Result.Flies);
                var shares = job.ThrottlesByPart();
                Assert.AreEqual(design.Parts.Count, shares.Length);
                Assert.AreEqual(1, shares[1], 0.001);
                Assert.AreEqual(1, shares[2], 0.001);
                Assert.AreEqual(0, shares[^1], 0.001);
            }
            finally
            {
                job.Dispose(default);
            }
        }

        [Test]
        public void MissLinksTheMassToTheLineAtRightAngles()
        {
            var engines = new[]
            {
                new Engine { Place = new double3(2, 0, 3), Push = new double3(-1, 0, 0) },
                new Engine { Place = new double3(4, 0, 1), Push = new double3(-3, 0, 0) }
            };
            var fault = YardThrustFault.Of(new double3(3, 0, -0.5), engines);
            Assert.IsFalse(fault.Individual);
            Assert.AreEqual(YardThrustFault.Reason.Miss, fault.Diagnosis);
            Assert.AreEqual(Vector3.left, fault.Way);
            Assert.AreEqual(new Vector3(0, 0, 2), fault.Miss);
            Assert.AreEqual(0, Vector3.Dot(fault.Way, fault.Miss));
        }

        [Test]
        public void OpposingEnginesUseTheirOwnArrows()
        {
            var engines = new[]
            {
                new Engine { Place = new double3(0, 0, 2), Push = new double3(-1, 0, 0) },
                new Engine { Place = new double3(0, 0, -2), Push = new double3(1, 0, 0) }
            };
            var fault = YardThrustFault.Of(double3.zero, engines);
            Assert.IsTrue(fault.Individual);
            Assert.AreEqual(YardThrustFault.Reason.Opposed, fault.Diagnosis);
            Assert.AreEqual(Vector3.zero, fault.Miss);
        }

        [Test]
        public void PreviewFollowsTankButSkipsSmallShifts()
        {
            var catalog = ShipBlueprintTests.Catalog();
            var blueprint = ShipBlueprintTests.Mochi();
            var draft = new ShipDraft(catalog, blueprint);
            using var preview = new YardBalancePreview(catalog);
            preview.Show(draft, default, false, false, default(ShipBalance));
            var before = preview.Mass;

            var tank = blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            var part = blueprint.Parts[tank];
            draft.Begin();
            draft.Place(tank, part.Position + Vector3.up * 0.01f, part.Rotation);
            preview.Show(draft, default, true, true, null);
            Assert.Greater(preview.Mass.Filled(1, 1).y, before.Filled(1, 1).y);
            Assert.IsFalse(preview.Mass.ShiftedFrom(before, 0.02));

            var outOfHand = new PartSet();
            outOfHand.Add(tank);
            preview.Show(draft, outOfHand, true, false, null);
            Assert.True(preview.Mass.ShiftedFrom(before, 0.02));
            Assert.IsTrue(math.all(math.isfinite(preview.Mass.Filled(1, 1))));
        }

        [Test]
        public void VisibilityDefaultsToToolsAndCyclesThroughSavedValues()
        {
            var store = Preferences.Store;
            var saved = store.GetInt(YardBalanceMode.Key, -1);
            store.Delete(YardBalanceMode.Key);
            try
            {
                var mode = YardBalanceMode.Read();
                Assert.AreEqual(YardBalanceMode.Visibility.Tools, mode);
                Assert.IsFalse(YardBalanceMode.Shows(mode, false));
                Assert.IsTrue(YardBalanceMode.Shows(mode, true));

                mode = YardBalanceMode.Next(mode);
                YardBalanceMode.Store(mode);
                Assert.IsTrue(YardBalanceMode.Shows(YardBalanceMode.Read(), false));
                mode = YardBalanceMode.Next(mode);
                YardBalanceMode.Store(mode);
                Assert.IsFalse(YardBalanceMode.Shows(YardBalanceMode.Read(), true));
                Assert.AreEqual(YardBalanceMode.Visibility.Tools, YardBalanceMode.Next(mode));

                store.SetInt(YardBalanceMode.Key, 123);
                Assert.AreEqual(YardBalanceMode.Visibility.Tools, YardBalanceMode.Read());
            }
            finally
            {
                if (saved == -1)
                {
                    store.Delete(YardBalanceMode.Key);
                }
                else
                {
                    store.SetInt(YardBalanceMode.Key, saved);
                }
            }
        }
    }
}
