using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Tests.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.World.Ships;

namespace SpaceJunkyard.Tests.Yard.Checks
{
    // Designs saved before parts changed their looks still fit, cost and carry the same.
    public class SavedDesignTests
    {
        // What each design was worth and whether it could launch when the holds became crates.
        private static readonly Dictionary<string, string> Recorded = new()
        {
            { "Mochi", "ready True, loose 0, blocked False, $800, cargo 24, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "Mochi with a large hold", "ready True, loose 0, blocked False, $950, cargo 40, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "hard Mochi", "ready True, loose 0, blocked False, $800, cargo 24, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "Traveller", "ready True, loose 0, blocked False, $925, cargo 48, fuel 0.3, energy 180, 0.3 s a piece, burn 16 s" },
            { "collector beside the deck", "ready False, loose 1000000, blocked False, $800, cargo 24, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "wings along the ship", "ready False, loose 0, blocked True, $800, cargo 24, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "hard wings along the ship", "ready False, loose 0, blocked True, $800, cargo 24, fuel 0.15, energy 180, 0.3 s a piece, burn 8 s" },
            { "full", "ready False, loose 0, blocked False, $2150, cargo 64, fuel 0.75, energy 180, 0.3 s a piece, burn 2.6667 s" },
            { "many wings", "ready False, loose 0, blocked False, $1650, cargo 64, fuel 0.45, energy 180, 0.3 s a piece, burn 8 s" },
            { "mixed", "ready False, loose 0, blocked False, $2150, cargo 64, fuel 0.75, energy 180, 0.3 s a piece, burn 2.6667 s" },
            { "corners", "ready False, loose 1111111111111110, blocked False, $1875, cargo 0, fuel 0, energy 180, 0 s a piece, burn 1.0667 s" },
            { "chain", "ready False, loose 0, blocked False, $300, cargo 0, fuel 0.3, energy 180, 0 s a piece, burn 0 s" },
            { "seam beside a booster", "ready False, loose 100, blocked False, $275, cargo 0, fuel 0.15, energy 180, 0 s a piece, burn 16 s" }
        };

        [Test]
        public void OldDesignsStillPassTheSameChecks()
        {
            var changed = new List<string>();
            foreach (var (name, ship) in Designs())
            {
                var found = Describe(ship);
                if (!Recorded.TryGetValue(name, out var expected) || expected != found)
                {
                    changed.Add($"{{ \"{name}\", \"{found}\" }},");
                }
            }
            Assert.IsEmpty(changed, string.Join("\n", changed));
        }

        private static string Describe(ShipBlueprint ship)
        {
            var specs = ShipBlueprintTests.Derive(ship);
            var inspection = ShipLaunchTests.Inspect(ship);
            // The same text in every culture.
            return string.Join(", ", FormattableString.Invariant($"ready {inspection.Ready}"),
                $"loose {Convert.ToString(inspection.Loose.Mask, 2)}", FormattableString.Invariant($"blocked {inspection.WingsBlocked}"),
                FormattableString.Invariant($"${specs.Price}"), FormattableString.Invariant($"cargo {specs.CargoCapacity}"),
                FormattableString.Invariant($"fuel {specs.FuelCapacity:0.####}"),
                FormattableString.Invariant($"energy {specs.EnergyCapacity:0.####}"),
                FormattableString.Invariant($"{specs.SecondsPerPiece:0.####} s a piece"),
                FormattableString.Invariant($"burn {specs.BurnSeconds:0.####} s"));
        }

        private static IEnumerable<(string, ShipBlueprint)> Designs()
        {
            // The ship every new yard starts from.
            yield return ("Mochi", ShipBlueprintTests.Mochi());
            yield return ("Mochi with a large hold", ShipBlueprintTests.Mochi("hold.large"));
            yield return ("hard Mochi", ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()));
            yield return ("Traveller", ShipLaunchTests.Traveller());
            yield return ("collector beside the deck", ShipLaunchTests.CollectorBesideTheDeck());
            yield return ("wings along the ship", ShipLaunchTests.WingsAlongTheShip(false));
            yield return ("hard wings along the ship", ShipLaunchTests.WingsAlongTheShip(true));
            yield return ("full", BigShipTests.Full());
            yield return ("many wings", BigShipTests.ManyWings());
            yield return ("mixed", ClayMeshTests.Design("mixed"));
            yield return ("corners", ClayMeshTests.Corners());
            yield return ("chain", PartJoinTests.Chain(out _, out _));
            yield return ("seam beside a booster", PartJoinTests.SeamBesideBooster(out _));
        }
    }
}
