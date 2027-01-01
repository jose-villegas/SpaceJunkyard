using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Clay
{
    // Knows where in PartTable each part of the catalogue is. Apart from it, because Burst takes no class with managed lists.
    // Files keep the id of a part, never its place.
    internal static class PartLibrary
    {
        internal const string CatalogResource = "Modules";
        private const string PartsResource = "Parts";

        private static Dictionary<string, ushort> _places = new();
        private static Dictionary<string, float> _nozzles = new();
        private static Dictionary<string, SolarMast> _masts = new();
        private static Dictionary<string, PartStand> _stands = new();
        private static JobHandle _reading;

        internal static bool Loaded => _places.Count > 0;

        // The Editor has done this before, unless parts could not be loaded then.
        internal static void LoadOnce()
        {
            if (!Loaded)
            {
                Load();
            }
        }

        // The same as a coroutine, for a screen that is shown already and needs no clay yet.
        internal static IEnumerator LoadLater()
        {
            if (Loaded)
            {
                yield break;
            }
            var asked = Resources.LoadAsync<ShipCatalog>(CatalogResource);
            yield return asked;
            var catalog = (ShipCatalog)asked.asset;
            var parts = new List<BakedPart>();
            // Unity loads a whole folder only in one go. One that is missing is named by Use.
            foreach (var module in catalog != null ? catalog.Modules.ToArray() : Array.Empty<ShipModule>())
            {
                var part = Resources.LoadAsync<BakedPart>($"{PartsResource}/{module.Id}");
                yield return part;
                if (part.asset != null)
                {
                    parts.Add((BakedPart)part.asset);
                }
            }
            if (!Loaded)
            {
                Use(catalog, parts);
            }
        }

        internal static void Load()
        {
            Use(Resources.Load<ShipCatalog>(CatalogResource), Resources.LoadAll<BakedPart>(PartsResource));
        }

        // In the order of the catalogue, whatever order the parts were loaded in.
        internal static void Use(ShipCatalog catalog, IEnumerable<BakedPart> parts)
        {
            if (catalog == null)
            {
                throw new InvalidOperationException("No catalogue of parts: Resources/Modules.asset is missing or not imported yet.");
            }
            var baked = new Dictionary<string, BakedPart>();
            foreach (var part in parts)
            {
                if (!baked.TryAdd(part.name, part))
                {
                    throw new InvalidOperationException($"Two parts have the id {part.name}.");
                }
            }
            var modules = catalog.Modules.ToArray().OrderBy(module => !module.Root).ToArray();
            var missing = modules.Where(module => !baked.ContainsKey(module.Id)).Select(module => module.Id).ToArray();
            if (missing.Length > 0)
            {
                throw new InvalidOperationException($"No clay for {string.Join(", ", missing)}.");
            }
            _reading.Complete();
            PartTable.Fill(modules.Select(module => baked[module.Id]).ToArray());
            _places = modules.Select((module, place) => (module.Id, Place: (ushort)place)).ToDictionary(entry => entry.Id, entry => entry.Place);
            _nozzles = modules.Where(module => baked[module.Id].Flame.x != 0).ToDictionary(module => module.Id, module => baked[module.Id].Flame.x);
            _masts = modules.Where(module => !string.IsNullOrEmpty(baked[module.Id].Rig)).ToDictionary(module => module.Id, module => Mast(baked[module.Id]));
            _stands = modules.Where(module => !module.Root).ToDictionary(module => module.Id, module => Stand(baked[module.Id]));
        }

        private static SolarMast Mast(BakedPart part)
        {
            return new SolarMast { Hinge = new RigidTransform(Stand(part).Frame, part.RigPlace), Length = math.length(part.RigPlace) };
        }

        private static PartStand Stand(BakedPart part)
        {
            return new PartStand
            {
                Out = part.Out, Front = part.Front, Pivot = part.Pivot, Ends = part.Ends, Engine = part.Flame.x != 0,
                Mass = part.Mass, Rig = !string.IsNullOrEmpty(part.Rig)
            };
        }

        // For jobs that read the table and may be left to end on their own. The game never fills it again, so it need not know.
        [Conditional("UNITY_EDITOR")]
        internal static void Watch(JobHandle job)
        {
            _reading = JobHandle.CombineDependencies(_reading, job);
        }

        // False for parts that the catalogue does not have.
        internal static bool TryFind(string id, out ushort place)
        {
            return _places.TryGetValue(id, out place);
        }

        // How far along x the exhaust leaves a part. False for parts that do not burn.
        internal static bool TryFindNozzle(string id, out float x)
        {
            return _nozzles.TryGetValue(id, out x);
        }

        // The mast on a wing, seen from the middle of its foot. False for all other parts.
        internal static bool TryFindMast(string id, out SolarMast mast)
        {
            return _masts.TryGetValue(id, out mast);
        }

        // How a part stands on the clay. False for the hull, which stands on nothing.
        internal static bool TryFindStand(string id, out PartStand stand)
        {
            return _stands.TryGetValue(id, out stand);
        }
    }
}
