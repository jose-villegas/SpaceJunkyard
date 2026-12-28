using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Collections;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Every design that existed before ships grew past sixteen parts keeps the very same clay: the whole surface shown
    // while a part is held and the lighter mesh shown at rest and in flight, byte for byte. The hashes were taken
    // again when the shapes of parts changed, last for the dips in the holds. These are equality tests: they pass before
    // and after a change to the mesher, and fail on any difference.
    public class ClayGoldenTests
    {
        private const string GoldenPath = "Assets/Editor/ClayGolden.txt";
        // Set to record the hashes again. Only for a deliberate change of how clay looks.
        private const string RecordVariable = "SJ_RECORD_CLAY_GOLDEN";

        private static Dictionary<string, Entry> _golden;

        private static IEnumerable<string> Names => Designs().Select(design => design.Name);

        [TestCaseSource(nameof(Names))]
        public void OldDesignsKeepTheirClayByteForByte(string name)
        {
            var golden = Golden();
            Assert.IsTrue(golden.TryGetValue(name, out var entry), $"No hash recorded for {name}");
            var field = Field(Designs().Single(design => design.Name == name), entry.Json);
            var (whole, light) = Hashes(field);
            Assert.AreEqual(entry.Whole, whole, "The whole surface changed");
            Assert.AreEqual(entry.Light, light, "The lighter mesh changed");
        }

        // Not a test, so ordinary runs never skip anything. Unity.exe -batchmode -quit -projectPath . -executeMethod
        // SpaceJunkyard.Tests.ClayGoldenTests.RecordTheHashes, with the variable set to the file to write.
        public static void RecordTheHashes()
        {
            var path = Environment.GetEnvironmentVariable(RecordVariable);
            if (string.IsNullOrEmpty(path))
            {
                throw new InvalidOperationException($"Set {RecordVariable} to a file to record the hashes.");
            }
            var text = new StringBuilder();
            foreach (var design in Designs())
            {
                // Through the save format first, so the hashes belong to the design exactly as stored.
                var json = design.Ship == null ? "-" : JsonUtility.ToJson(design.Ship);
                var field = Field(design, json);
                var (whole, light) = Hashes(field);
                text.Append(design.Name).Append('\t').Append(whole).Append('\t').Append(light).Append('\t').Append(json).Append('\n');
            }
            File.WriteAllText(path, text.ToString());
        }

        // The whole surface, then the lighter one, each as one hash of the drawn buffers and bounds.
        internal static (string Whole, string Light) Hashes(in ClayField field)
        {
            string light = null;
            ClayMeshTests.WithLight(field, mesh => light = Hash(mesh));
            return (Whole(field), light);
        }

        internal static string Whole(in ClayField field)
        {
            string whole = null;
            ClayMeshTests.WithWhole(field, mesh => whole = Hash(mesh));
            return whole;
        }

        internal static string Hash(Mesh mesh)
        {
            using var bytes = new MemoryStream();
            using var writer = new BinaryWriter(bytes);
            using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                writer.Write(data[0].vertexCount);
                writer.Write((int)data[0].indexFormat);
                writer.Write(data[0].GetVertexData<byte>().ToArray());
                writer.Write(data[0].GetIndexData<byte>().ToArray());
            }
            foreach (var bounds in new[] { mesh.bounds, mesh.GetSubMesh(0).bounds })
            {
                writer.Write(bounds.min.x);
                writer.Write(bounds.min.y);
                writer.Write(bounds.min.z);
                writer.Write(bounds.max.x);
                writer.Write(bounds.max.y);
                writer.Write(bounds.max.z);
            }
            writer.Flush();
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-", "");
        }

        private static ClayField Field(Design design, string json)
        {
            if (design.Ship == null)
            {
                return design.Make();
            }
            Assert.IsTrue(ShipBlueprintFile.TryParse(json, ShipBlueprintTests.Catalog(), out var ship, out var error), error);
            return ShipClay.Build(ship);
        }

        private static Dictionary<string, Entry> Golden()
        {
            if (_golden != null)
            {
                return _golden;
            }
            _golden = new Dictionary<string, Entry>();
            foreach (var line in File.ReadAllLines(GoldenPath))
            {
                var parts = line.Split('\t');
                if (parts.Length == 4)
                {
                    _golden[parts[0]] = new Entry { Whole = parts[1], Light = parts[2], Json = parts[3] };
                }
            }
            return _golden;
        }

        // Fixtures of the other tests, saved files, single parts as the tray shows them, and scattered designs with
        // every kind of join and blend. Designs that depend on how many parts a ship may hold are stored as they were.
        private static IEnumerable<Design> Designs()
        {
            yield return Ship("mochi", ShipBlueprintTests.Mochi());
            yield return Ship("mochi large hold", ShipBlueprintTests.Mochi("hold.large"));
            yield return Ship("mochi hard", ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()));
            yield return Ship("mochi seven", Seven(ShipBlueprintTests.Mochi(), ClayJoin.Soft));
            yield return Ship("mochi hard seven", Seven(ShipBlueprintTests.Harden(ShipBlueprintTests.Mochi()), ClayJoin.Hard));
            yield return Ship("mochi blend 0.2", LessSoft());
            yield return Ship("mochi blend 0.2 seven", Seven(LessSoft(), ClayJoin.Soft));
            yield return Ship("tall mochi", BigShipTests.Full());
            yield return Ship("many wings", BigShipTests.ManyWings());
            yield return Ship("mixed", ClayMeshTests.Design("mixed"));
            yield return Ship("corners", ClayMeshTests.Corners());
            foreach (var (yaw, roll) in new[] { (0, 0), (0, 90), (90, 0), (37, 52) })
            {
                yield return Ship($"limits {yaw} {roll}", Limits(yaw, roll));
            }
            yield return Code("two hard tanks", ClayMeshTests.TwoTanks);
            yield return Code("far booster", () => ClayMeshTests.FarBooster(false));
            yield return Code("far upright booster", () => ClayMeshTests.FarBooster(true));
            yield return Code("narrow melt", ClayMeshTests.NarrowMelt);
            yield return Code("booster and soft tank", () => ClayMeshTests.BoosterAndTank(ClayJoin.Soft));
            yield return Code("booster and hard tank", () => ClayMeshTests.BoosterAndTank(ClayJoin.Hard));
            foreach (var id in new[] { "drive.booster", "tank.standard", "solar.wing", "collector.scoop", "hold.standard", "hold.large" })
            {
                yield return Code($"alone {id}", () => ShipClay.Alone(ShipLaunchTests.Part(id, Vector3.zero)).Value);
            }
            var blends = new[] { ShipBlueprint.SoftBlend, ShipBlueprint.MaxBlend, 0.2f, 0.05f };
            for (var seed = 1u; seed <= 32; seed++)
            {
                yield return Ship($"scattered {seed}", BigShipTests.Scattered(seed, blends[seed % blends.Length]));
            }
            // Recorded with the mesher of PR #34, which brought the larger area and beams.
            foreach (var (name, ship) in LargerClayDesigns.All())
            {
                yield return Ship(name, ship);
            }
        }

        private static ShipBlueprint LessSoft()
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Blend = 0.2f;
            return ship;
        }

        // One more tank and hold instead of the wings, which makes seven parts of clay beside the hull.
        private static ShipBlueprint Seven(ShipBlueprint ship, ClayJoin join)
        {
            ship.Join = join;
            ship.Parts.RemoveAll(part => part.Id == ShipClay.Wing);
            ship.Parts.Insert(4, ShipLaunchTests.Part("tank.standard", new Vector3(-1.25f, -0.2f, 1.55f)));
            ship.Parts.Add(ShipLaunchTests.Part("hold.standard", new Vector3(-1.25f, -0.2f, -1.55f), new Quaternion(0, 0.3826834f, 0, 0.9238795f)));
            ship.Parts[4].Join = ship.Parts[^1].Join = join;
            return ship;
        }

        // Boosters in all eight corners of the build area as it was before ships grew.
        private static ShipBlueprint Limits(float yaw, float roll)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != "hull.command");
            var reach = new Vector3(2.8f, 2, 2.75f);
            for (var corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                ship.Parts.Add(ShipLaunchTests.Part("drive.booster", Vector3.Scale(side, reach), Quaternion.Euler(0, yaw, roll)));
            }
            return ship;
        }

        private static Design Ship(string name, ShipBlueprint ship)
        {
            return new Design { Name = name, Ship = ship };
        }

        private static Design Code(string name, Func<ClayField> make)
        {
            return new Design { Name = name, Make = make };
        }

        private struct Design
        {
            internal string Name;
            internal ShipBlueprint Ship;
            internal Func<ClayField> Make;
        }

        private struct Entry
        {
            internal string Whole;
            internal string Light;
            internal string Json;
        }
    }
}
