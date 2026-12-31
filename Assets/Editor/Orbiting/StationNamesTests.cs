using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.World.Ships;
using SpaceJunkyard.World.Spacing;
using UnityEditor;

namespace SpaceJunkyard.Tests.Orbiting
{
    public class StationNamesTests
    {
        private const int Slots = 72;

        [Test]
        public void EveryStationKeepsItsOwnShortNameHoweverManyCome()
        {
            var list = AssetDatabase.LoadAssetAtPath<StationNames>("Assets/Settings/StationNames.asset");
            var names = list.Names.Select(entry => entry.Name).ToList();
            Assert.GreaterOrEqual(names.Count, 24);
            CollectionAssert.AllItemsAreUnique(names);
            foreach (var name in names)
            {
                StringAssert.IsMatch("^[A-Z][a-z]{1,5}$", name);
            }

            var ring = Enumerable.Range(0, FirstTrip.Stations.Length).Select(i => At("Earth", 0, i * Slots / FirstTrip.Stations.Length)).ToList();
            var today = list.Give(ring);
            CollectionAssert.AreEqual(names.Take(ring.Count), ring.Select(id => today[id.ToString()]), "Each has its place in the list");

            var added = new List<StationId> { At("Earth", 0, 4), At("Earth", 1, 0), At("Moon", 0, 0) };
            var later = list.Give(added.Concat(ring).Reverse());
            foreach (var id in ring)
            {
                Assert.AreEqual(today[id.ToString()], later[id.ToString()], id.ToString());
            }
            CollectionAssert.AreEqual(names.Skip(ring.Count).Take(added.Count), added.Select(id => later[id.ToString()]), "The next free ones");

            var many = list.Give(ring.Concat(Enumerable.Range(0, 100).Select(i => At("Mars", 0, i))));
            Assert.AreEqual(ring.Count + 100, many.Values.Distinct().Count(), "Never twice, even with too few names");
        }

        private static StationId At(string body, int ring, int slot)
        {
            return new StationId { Body = body, Ring = ring, Slot = slot };
        }
    }
}
