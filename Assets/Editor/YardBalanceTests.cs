using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class YardBalanceTests
    {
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
