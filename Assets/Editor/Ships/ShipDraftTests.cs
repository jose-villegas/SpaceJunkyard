using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Tests.Ships
{
    public class ShipDraftTests
    {
        private const ShipNeeds Everything =
            ShipNeeds.Drive | ShipNeeds.Fuel | ShipNeeds.Power | ShipNeeds.Collector | ShipNeeds.Hold;

        internal static ShipDraft Draft(bool mochi = false)
        {
            var draft = new ShipDraft(ShipBlueprintTests.Catalog(), "Test ship");
            if (mochi)
            {
                draft.Load(ShipBlueprintTests.Mochi());
            }
            return draft;
        }

        private static string Json(ShipDraft draft)
        {
            return JsonUtility.ToJson(draft.Blueprint);
        }

        [Test]
        public void NewDraftIsAFreeHullWithItsOwnBattery()
        {
            var draft = Draft();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count);
            Assert.AreEqual(0, draft.Specs.Price);
            Assert.AreEqual(180, draft.Specs.EnergyCapacity);
            Assert.AreEqual(Everything, draft.Specs.Missing);
            Assert.IsFalse(draft.CanUndo);
        }

        [Test]
        public void EitherUpgradeFitsTheGrantButBothDoNot()
        {
            var fuel = Draft(true);
            Assert.AreEqual(800, fuel.Specs.Price);
            Assert.AreEqual(3, fuel.Specs.FlightsPerRefuel);
            Assert.IsTrue(fuel.TryAdd("tank.standard", Vector3.zero));
            Assert.AreEqual(950, fuel.Specs.Price);
            Assert.AreEqual(6, fuel.Specs.FlightsPerRefuel, "Less than twice as many");
            Assert.AreEqual(24, fuel.Specs.CargoCapacity);
            Assert.IsTrue(fuel.Specs.Flightworthy);

            var hold = Draft(true);
            SwapHold(hold);
            Assert.AreEqual(950, hold.Specs.Price);
            Assert.AreEqual(2, hold.Specs.FlightsPerRefuel);
            Assert.AreEqual(40, hold.Specs.CargoCapacity);
            Assert.IsTrue(hold.Specs.Flightworthy);

            SwapHold(fuel);
            Assert.AreEqual(1100, fuel.Specs.Price);
        }

        [TestCase("drive.booster", ShipNeeds.Drive)]
        [TestCase("tank.standard", ShipNeeds.Fuel)]
        [TestCase("solar.wing", ShipNeeds.Power)]
        [TestCase("collector.scoop", ShipNeeds.Collector)]
        [TestCase("hold.standard", ShipNeeds.Hold)]
        [TestCase("hold.large", ShipNeeds.Hold)]
        public void EachModuleFillsExactlyOneNeed(string id, object need)
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd(id, Vector3.zero));
            Assert.AreEqual(Everything & ~(ShipNeeds)need, draft.Specs.Missing);
            draft.Remove(1);
            Assert.AreEqual(Everything, draft.Specs.Missing);
            Assert.AreEqual(0, draft.Specs.Price);
        }

        [Test]
        public void TheLastBalanceStaysUntilTheNextAndAnotherDesignStartsAfresh()
        {
            var draft = new ShipDraft(ShipBlueprintTests.Catalog(), ShipBlueprintTests.Mochi());
            Assert.AreEqual(8, draft.Specs.BurnSeconds, "Every engine at full until the first balance");
            Assert.IsFalse(draft.Balanced);
            var known = new ShipDraft(ShipBlueprintTests.Catalog(), ShipBlueprintTests.Mochi(), 9);
            Assert.AreEqual((9f, true), (known.Specs.BurnSeconds, known.Balanced), "Worked out before");
            draft.Balance(new ShipBalance { BurnSeconds = 10 });
            Assert.AreEqual(10, draft.Specs.BurnSeconds);
            Assert.IsTrue(draft.TryAdd("drive.booster", Vector3.up));
            Assert.AreEqual(10, draft.Specs.BurnSeconds);
            draft.Balance(default);
            Assert.AreEqual(ShipNeeds.Balance, draft.Specs.Missing);
            Assert.IsFalse(draft.Specs.Flightworthy);
            draft.Undo();
            Assert.AreEqual(ShipNeeds.Balance, draft.Specs.Missing);
            draft.Load(ShipBlueprintTests.Mochi("hold.large"));
            Assert.AreEqual(8, draft.Specs.BurnSeconds);
            draft.Balance(default);
            draft.Undo();
            Assert.AreEqual(8, draft.Specs.BurnSeconds, "Another design came back");

            // Without an engine it is the engine that is missing.
            for (var i = draft.Blueprint.Parts.Count - 1; i > 0; i--)
            {
                draft.Remove(i);
            }
            draft.Balance(default);
            Assert.AreEqual(ShipNeeds.Drive, draft.Specs.Missing & (ShipNeeds.Drive | ShipNeeds.Balance));
        }

        [Test]
        public void TheFirstPartThatMeetsANeedStandsForIt()
        {
            var catalog = ShipBlueprintTests.Catalog();
            CollectionAssert.AreEqual(new[] { "drive.booster", "tank.standard", "solar.wing", "collector.scoop", "hold.standard" },
                catalog.Fillers(Everything));
            CollectionAssert.AreEqual(new[] { "solar.wing", "hold.standard" }, catalog.Fillers(ShipNeeds.Power | ShipNeeds.Hold));
            CollectionAssert.IsEmpty(catalog.Fillers(ShipNeeds.None));
        }

        [Test]
        public void AWholeDragIsOneUndoStep()
        {
            var draft = Draft(true);
            var before = Json(draft);
            draft.Begin();
            for (var i = 1; i <= 20; i++)
            {
                draft.Place(1, new Vector3(0.1f * i, 0, 0), Quaternion.Euler(0, i, 0));
            }
            draft.End();
            Assert.AreNotEqual(before, Json(draft));
            draft.Undo();
            Assert.AreEqual(before, Json(draft));
            Assert.AreEqual(800, draft.Specs.Price);
            draft.Undo();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count);
            Assert.AreEqual("Test ship", draft.Blueprint.Name);
            Assert.IsFalse(draft.CanUndo);
            draft.Undo();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count);
        }

        // As if it had never been picked up, but for the balance, which knows no steps.
        [Test]
        public void ACancelledDragLeavesNothingBehind()
        {
            var draft = Draft(true);
            draft.Balance(new ShipBalance { BurnSeconds = 10 });
            draft.Trial = true;
            var (before, revision) = (Json(draft), draft.Revision);
            draft.Begin();
            draft.Cancel();
            Assert.AreEqual(revision, draft.Revision, "Nothing moved");
            foreach (var fresh in new[] { false, true })
            {
                draft.Begin();
                Assert.IsTrue(fresh ? draft.TryAdd("hold.large", Vector3.one) : draft.Place(1, Vector3.one, Quaternion.identity));
                draft.Cancel();
                Assert.AreEqual(before, Json(draft));
                Assert.Greater(draft.Revision, revision, "Work on the cancelled ship is out of date");
                Assert.AreEqual((800, 10f, true), (draft.Specs.Price, draft.Specs.BurnSeconds, draft.Trial));
            }
            Assert.IsFalse(draft.End(), "It is over");
            draft.Undo();
            Assert.AreEqual(1, draft.Blueprint.Parts.Count, "The step before the drag");
        }

        // Only a step that is kept takes the place of the oldest one.
        [Test]
        public void ADragThatComesToNothingCostsNoUndoStep()
        {
            var draft = Draft();
            var steps = new List<string>();
            for (var i = 0; i < ShipDraft.MaxSteps; i++)
            {
                steps.Add(Json(draft));
                draft.Rename($"Ship {i}");
            }
            foreach (var cancelled in new[] { true, false })
            {
                draft.Begin();
                Assert.IsTrue(draft.TryAdd("hold.large", Vector3.one));
                if (cancelled)
                {
                    draft.Cancel();
                    continue;
                }
                draft.Remove(1);
                Assert.IsFalse(draft.End());
            }
            for (var i = steps.Count - 1; i >= 0; i--)
            {
                Assert.IsTrue(draft.CanUndo, $"{i}");
                draft.Undo();
                Assert.AreEqual(steps[i], Json(draft), $"{i}");
            }
            Assert.IsFalse(draft.CanUndo);
        }

        [Test]
        public void PuttingANewPartStraightBackLeavesNoUndoStep()
        {
            var draft = Draft();
            draft.Begin();
            Assert.IsTrue(draft.TryAdd("hold.large", Vector3.one));
            draft.Remove(1);
            draft.End();
            Assert.IsFalse(draft.CanUndo);
        }

        [Test]
        public void ResetIsFreeAndCanBeUndone()
        {
            var draft = Draft(true);
            var before = Json(draft);
            draft.Reset();
            Assert.AreEqual(0, draft.Specs.Price);
            Assert.AreEqual("Mochi", draft.Blueprint.Name);
            draft.Undo();
            Assert.AreEqual(before, Json(draft));
            Assert.AreEqual(800, draft.Specs.Price);
        }

        [Test]
        public void HistoryForgetsOnlyTheOldestSteps()
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            for (var i = 1; i <= ShipDraft.MaxSteps + 5; i++)
            {
                draft.Place(1, new Vector3(0.01f * i, 0, 0), Quaternion.identity);
            }
            var steps = 0;
            while (draft.CanUndo)
            {
                draft.Undo();
                steps++;
            }
            Assert.AreEqual(ShipDraft.MaxSteps, steps);
            Assert.AreEqual(0.05f, draft.Blueprint.Parts[1].Position.x, 1e-6f);
        }

        [Test]
        public void RefusedPartsLeaveTheDraftAlone()
        {
            var draft = Draft(true);
            Assert.IsFalse(draft.TryAdd("hull.command", Vector3.zero));
            Assert.IsFalse(draft.TryAdd("hold.gone", Vector3.zero));
            for (var count = draft.Blueprint.Parts.Count; count < ShipBlueprint.MaxParts; count++)
            {
                Assert.IsFalse(draft.Full);
                Assert.IsTrue(draft.TryAdd("tank.standard", Vector3.zero));
            }
            Assert.IsTrue(draft.Full);
            var before = Json(draft);
            Assert.IsFalse(draft.TryAdd("tank.standard", Vector3.zero));
            Assert.AreEqual(before, Json(draft));
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.Remove(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.Place(0, Vector3.one, Quaternion.identity));
            Assert.AreEqual(before, Json(draft));
        }

        [Test]
        public void NamesAlwaysFitTheSave()
        {
            var draft = Draft();
            draft.Rename("   ");
            Assert.AreEqual("Test ship", draft.Blueprint.Name);
            Assert.IsFalse(draft.CanUndo);
            draft.Rename("  Comet \U0001F680 ");
            Assert.AreEqual("Comet \U0001F680", draft.Blueprint.Name);
            draft.Rename("a" + string.Concat(System.Linq.Enumerable.Repeat("\U0001F680", 40)));
            Assert.AreEqual("a" + string.Concat(System.Linq.Enumerable.Repeat("\U0001F680", 15)), draft.Blueprint.Name);
            Assert.IsTrue(draft.Blueprint.TryDerive(ShipBlueprintTests.Catalog(), out _, out var error), error);
            draft.Undo();
            draft.Undo();
            Assert.AreEqual("Test ship", draft.Blueprint.Name);
        }

        [Test]
        public void ManySmallTurnsAndFarDragsStayValid()
        {
            var draft = Draft();
            Assert.IsTrue(draft.TryAdd("drive.booster", Vector3.zero));
            draft.Begin();
            for (var i = 0; i < 20000; i++)
            {
                var turn = Quaternion.AngleAxis(0.37f, new Vector3(1, 2, 3).normalized);
                draft.Place(1, Vector3.one * i, turn * draft.Blueprint.Parts[1].Rotation);
            }
            draft.End();
            Assert.IsTrue(draft.Blueprint.TryDerive(ShipBlueprintTests.Catalog(), out _, out var error), error);
            Assert.AreEqual((Vector3)ShipBlueprint.Reach, draft.Blueprint.Parts[1].Position);
        }

        [Test]
        public void UnaffordableHardEdgedDraftSurvivesSaveAndReopen()
        {
            var folder = Path.Combine(Path.GetTempPath(), "sj-draft-" + Guid.NewGuid().ToString("N"));
            try
            {
                var draft = Draft(true);
                Assert.IsTrue(draft.TryAdd("hold.large", new Vector3(0.3f, 0.6f, -1.1f)));
                draft.Place(8, new Vector3(0.3f, 0.6f, -1.1f), Quaternion.Euler(12, 34, 56));
                for (var i = 1; i < 9; i++)
                {
                    draft.ToggleJoin(i);
                }
                draft.Rename("Comète");
                Assert.AreEqual(1050, draft.Specs.Price);
                var path = Path.Combine(folder, "draft.json");
                var catalog = ShipBlueprintTests.Catalog();
                Assert.IsTrue(ShipBlueprintFile.TrySave(path, draft.Blueprint, catalog, out var error), error);
                Assert.IsTrue(ShipBlueprintFile.TryLoad(path, catalog, out var loaded, out error), error);
                var reopened = Draft();
                reopened.Load(loaded);
                Assert.AreEqual(Json(draft), Json(reopened));
                Assert.AreEqual(0, ShipClay.Build(reopened.Blueprint).Blend);
                Assert.AreEqual(draft.Specs, reopened.Specs);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Test]
        public void OlderSavesKeepSoftJoinsAndBadBlendsAreRefused()
        {
            var old = File.ReadAllText("Assets/Ships/Mochi.json");
            StringAssert.DoesNotContain("Blend", old);
            Assert.AreEqual(ShipBlueprint.SoftBlend, ShipClay.Build(ShipBlueprintTests.Mochi()).Blend);
            foreach (var blend in new[] { -0.01f, 0, 0.51f, float.NaN, float.PositiveInfinity })
            {
                var blueprint = ShipBlueprintTests.Mochi();
                blueprint.Blend = blend;
                Assert.IsFalse(blueprint.TryDerive(ShipBlueprintTests.Catalog(), out _, out var error));
                Assert.IsNotEmpty(error);
            }
        }

        [Test]
        public void EveryMovableModuleCanBePickedAndTheHullCannot()
        {
            foreach (var module in ShipBlueprintTests.Catalog().Modules)
            {
                var part = new ShipPart { Id = module.Id, Position = new Vector3(1, 0, 0), Rotation = Quaternion.Euler(0, 90, 0) };
                var ray = new Ray(part.Position + Vector3.up * 10, Vector3.down);
                Assert.AreEqual(!module.Root, ShipClay.Hit(ray, part, 40) < 40, module.Id);
                ray.origin += Vector3.forward * 4;
                Assert.AreEqual(40, ShipClay.Hit(ray, part, 40), module.Id);
            }
        }

        [Test]
        public void OnlyEditsChangeTheRevision()
        {
            var draft = Draft(true);
            var last = draft.Revision;
            draft.Begin();
            draft.End();
            draft.Rename(draft.Blueprint.Name);
            Assert.AreEqual(last, draft.Revision);
            var part = draft.Blueprint.Parts.FindIndex(item => item.Id == "hold.standard");
            var edits = new System.Action[]
            {
                () => draft.Begin(),
                () => draft.Place(part, Vector3.one, Quaternion.identity),
                () => draft.Place(part, Vector3.up, Quaternion.identity),
                () => draft.Place(part, Vector3.up, Quaternion.identity),
                () => draft.End(),
                () => draft.ToggleJoin(part),
                () => draft.ToggleJoin(-1),
                () => draft.ToggleJoin(draft.Blueprint.Parts.FindIndex(item => item.Id == ShipClay.Wing)),
                () => draft.Rename("Comet"),
                () => draft.Remove(part),
                () => Assert.IsTrue(draft.TryAdd("hold.standard", Vector3.one)),
                () => draft.Undo(),
                () => draft.Reset()
            };
            foreach (var change in edits)
            {
                var before = Json(draft);
                last = draft.Revision;
                change();
                Assert.AreEqual(before != Json(draft), last != draft.Revision);
            }
        }

        private static void SwapHold(ShipDraft draft)
        {
            var index = draft.Blueprint.Parts.FindIndex(part => part.Id == "hold.standard");
            var position = draft.Blueprint.Parts[index].Position;
            draft.Remove(index);
            Assert.IsTrue(draft.TryAdd("hold.large", position));
        }
    }
}
