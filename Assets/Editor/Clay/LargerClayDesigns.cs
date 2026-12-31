using System.Collections.Generic;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Tests.Clay
{
    // Designs that need the larger area or beams: their golden clay was recorded with the mesher of PR #34 (624be42),
    // before bricks replaced it. Only uses what that revision had, so the same file can record them there.
    internal static class LargerClayDesigns
    {
        private const float Band = 0.55f;
        // The top of a beam's raised band, from the beam's middle, and a tank's radius across.
        private const float BandTop = 0.2f;
        private const float TankRadius = 0.55f;

        internal static IEnumerable<(string Name, ShipBlueprint Ship)> All()
        {
            yield return ("outrigger", LargerAreaTests.Outrigger());
            foreach (var (yaw, roll) in new[] { (0, 0), (90, 0), (37, 52) })
            {
                yield return ($"far limits {yaw} {roll}", FarLimits(yaw, roll));
            }
            yield return ("long ship", LongShip());
            yield return ("rotated beams soft", RotatedBeams(ClayJoin.Soft));
            yield return ("rotated beams hard", RotatedBeams(ClayJoin.Hard));
            yield return ("band contact soft beam", BandContact(ClayJoin.Soft));
            yield return ("band contact hard beam", BandContact(ClayJoin.Hard));
            yield return ("wings on beams", WingsOnBeams());
        }

        // Boosters in all eight corners of the larger build area.
        private static ShipBlueprint FarLimits(float yaw, float roll)
        {
            var ship = Bare("Far limits");
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", Vector3.Scale(side, ShipBlueprint.Reach), Quaternion.Euler(0, yaw, roll)));
            }
            return ship;
        }

        // Beams end to end out to the front of the area, with a tank and a booster at the far end.
        internal static ShipBlueprint LongShip()
        {
            var ship = Bare("Long ship");
            for (var i = 0; i < 2; i++)
            {
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(2.4f + 2.3f * i, -0.15f, 0)));
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(-2.4f - 2.3f * i, -0.15f, 0)));
            }
            ship.Parts.Add(ShipLaunchTests.Part("tank.standard", new Vector3(5.2f, -0.15f, 0.55f)));
            ship.Parts.Add(ShipLaunchTests.Part("drive.booster", new Vector3(-5.1f, -0.15f, 0)));
            return ship;
        }

        // Beams turned every way around the hull, two of them crossing.
        private static ShipBlueprint RotatedBeams(ClayJoin join)
        {
            var ship = Bare("Rotated beams");
            foreach (var (place, turn) in new[]
                     {
                         (new Vector3(1.6f, -0.15f, 1.6f), Quaternion.Euler(0, 30, 0)),
                         (new Vector3(-1.8f, 0.6f, 1.2f), Quaternion.Euler(0, 0, 90)),
                         (new Vector3(0.5f, -1.3f, -1.8f), Quaternion.Euler(20, 45, 70)),
                         (new Vector3(-0.9f, -0.9f, -2.4f), new Quaternion(0.2f, 0.7f, -0.3f, 0.6f).normalized),
                         (new Vector3(-0.9f, -0.9f, -2.4f), Quaternion.Euler(0, 90, 15))
                     })
            {
                var beam = ShipLaunchTests.Part("frame.beam", place, turn);
                beam.Join = join;
                ship.Parts.Add(beam);
            }
            return ship;
        }

        // A beam out to the side with tanks resting on its raised bands, one a hair short of touching.
        private static ShipBlueprint BandContact(ClayJoin beamJoin)
        {
            var ship = Bare("Band contact");
            var beam = ShipLaunchTests.Part("frame.beam", new Vector3(0, -0.15f, 2.3f), Quaternion.Euler(0, 90, 0));
            beam.Join = beamJoin;
            ship.Parts.Add(beam);
            foreach (var (band, gap, join) in new[] { (-1, 0f, ClayJoin.Soft), (0, 0f, ClayJoin.Hard), (2, 0.004f, ClayJoin.Soft) })
            {
                var tank = ShipLaunchTests.Part("tank.standard", new Vector3(0, -0.15f + BandTop + TankRadius + gap, 2.3f + Band * band));
                tank.Join = join;
                ship.Parts.Add(tank);
            }
            return ship;
        }

        // A wing at the far end of a beam to each side.
        private static ShipBlueprint WingsOnBeams()
        {
            var ship = Bare("Wings on beams");
            foreach (var z in new[] { 2.3f, -2.3f })
            {
                ship.Parts.Add(ShipLaunchTests.Part("frame.beam", new Vector3(-0.14f, -0.15f, z), Quaternion.Euler(0, 90, 0)));
            }
            ship.Parts.AddRange(ShipLaunchTests.Wings(new Vector3(-0.14f, -0.15f, 0), reach: 3.6f));
            return ship;
        }

        private static ShipBlueprint Bare(string name)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Name = name;
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            return ship;
        }
    }
}
