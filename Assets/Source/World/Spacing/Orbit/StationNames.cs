using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SpaceJunkyard.World.Spacing
{
    // What stations are called, the same in every language. A name says nothing about what its station does, as that can change.
    [CreateAssetMenu(menuName = "Space Junkyard/Station names")]
    internal sealed class StationNames : ScriptableObject
    {
        [Serializable]
        internal struct Entry
        {
            public string Name;
            [Tooltip("The station that has it for good, as body/ring/slot. Empty: free for the next new one.")] public string Place;
        }

        [SerializeField] private Entry[] _names = Array.Empty<Entry>();

        internal IReadOnlyList<Entry> Names => _names;

        // By place, for all stations of one system. Those that the list does not know take the free names in the order of
        // their places. Such a name can still move on when more stations come, one with its place in the list cannot.
        internal Dictionary<string, string> Give(IEnumerable<StationId> stations)
        {
            var given = new Dictionary<string, string>();
            var known = _names.Where(entry => !string.IsNullOrEmpty(entry.Place)).ToDictionary(entry => entry.Place, entry => entry.Name);
            var free = _names.Where(entry => string.IsNullOrEmpty(entry.Place)).Select(entry => entry.Name).ToList();
            var next = 0;
            foreach (var station in stations.OrderBy(id => id.Body.ToString(), StringComparer.Ordinal).ThenBy(id => id.Ring).ThenBy(id => id.Slot))
            {
                var place = station.ToString();
                given.Add(place, known.TryGetValue(place, out var name) ? name : Free(free, next++));
            }
            return given;
        }

        // Once all are taken they start again, with a number: Cove 2.
        private string Free(List<string> free, int index)
        {
            if (index < free.Count)
            {
                return free[index];
            }
            index -= free.Count;
            return $"{_names[index % _names.Length].Name} {2 + index / _names.Length}";
        }
    }
}
