using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The name of the selected part stands next to it, and never covers it.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheNameOfAPartLeavesThePartInSight([Values(false, true)] bool phone, [Values("place", "offset", "turn")] string tool)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(phone ? 130 : 100);
                yield return phone ? UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi) : UseScreen(1600, 900, 96);
                LoadMochi();
                Press(tool);
                var faults = new List<string>();
                foreach (var view in new[] { new Vector2(39, 23), new Vector2(0, 0), new Vector2(-39, 200) })
                {
                    Look(view);
                    for (var part = 1; part < Count(); part++)
                    {
                        Select(part);
                        yield return RoomMade();
                        var home = Hidden<Vector3>("_pivot");
                        // Where it is, then close under the top of the bench, and at its left.
                        foreach (var corner in new[] { "", "top", "left" })
                        {
                            var bench = Bench();
                            var spot = At(Part(part).Position);
                            Hands("Pan", corner == "top" ? new Vector2(0, bench.yMin + 30 - spot.y)
                                : corner == "left" ? new Vector2(bench.xMin + 30 - spot.x, 0) : Vector2.zero);
                            yield return null;
                            yield return null;
                            yield return null;
                            var fault = TagFault(part, tool);
                            if (fault != null)
                            {
                                faults.Add($"{Part(part).Id} {part} from {view} {corner}: {fault}");
                            }
                            Hands("LookAt", home);
                            yield return null;
                        }
                    }
                }
                Assert.IsEmpty(faults, string.Join("\n", faults));
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator APartInHandHasNoName()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(Bare());
            yield return RoomMade();
            var spot = At(new Vector3(0, 0, -2));
            Touch(0, _root.Q("tank.standard").worldBound.center, TouchPhase.Began);
            Touch(0, spot, TouchPhase.Moved);
            yield return null;
            Assert.AreEqual(2, Count());
            Assert.IsFalse(Named(), "From the tray");
            Touch(0, spot, TouchPhase.Ended);
            yield return null;
            Assert.IsTrue(Named(), "Dropped");
            spot = At(Part(1).Position);
            Touch(0, spot, TouchPhase.Began);
            Touch(0, spot + Vector2.right * 2, TouchPhase.Moved);
            yield return null;
            Assert.IsTrue(Named(), "Only tapped");
            Touch(0, spot + Vector2.right * 30, TouchPhase.Moved);
            yield return null;
            Assert.IsFalse(Named(), "Carried");
            Touch(0, spot + Vector2.right * 30, TouchPhase.Ended);
            yield return null;
            Assert.IsTrue(Named(), "Let go");
        }

        // What is wrong with where the name stands, or null.
        private string TagFault(int part, string tool)
        {
            var tag = _root.Q("tag").worldBound;
            var bench = Bench();
            if (!Named())
            {
                return "no name";
            }
            if (!Grown(bench, 0.5f).Contains(tag.min) || !Grown(bench, 0.5f).Contains(tag.max))
            {
                return $"{tag} outside {bench}";
            }
            var filter = _root.Q("parts-filter").worldBound;
            if (Shown(_root.Q("tray")) && tag.Overlaps(filter))
            {
                return $"{tag} on the filter button {filter}";
            }
            var outline = Outline(Part(part));
            // Solar wings can leave no room on a small phone. Even then most of the name is off them. Arrows point down below.
            var tight = Mathf.Max(bench.xMax - outline.xMax, outline.xMin - bench.xMin) < tag.width + 12 &&
                Mathf.Max(tool == "offset" ? 0 : bench.yMax - outline.yMax, outline.yMin - bench.yMin) < tag.height + 12;
            var shared = Mathf.Max(Mathf.Min(tag.xMax, outline.xMax) - Mathf.Max(tag.xMin, outline.xMin), 0) *
                Mathf.Max(Mathf.Min(tag.yMax, outline.yMax) - Mathf.Max(tag.yMin, outline.yMin), 0) / (tag.width * tag.height);
            if (shared > (tight ? 0.2f : 0.02f))
            {
                return $"{tag} covers the part at {outline} by {shared}, tight {tight}";
            }
            var handles = tool == "place" ? Enumerable.Empty<Vector2>()
                : tool == "offset" ? Enumerable.Range(0, 3).SelectMany(axis => Enumerable.Range(3, 9)
                    .Select(i => Drawn(Handle(axis).TransformPoint(0, 10 * i, 0))))
                : Enumerable.Range(0, 3).SelectMany(axis => Enumerable.Range(0, 72).Select(i => Ring(axis, 5 * i)));
            var covered = handles.Count(Grown(tag, 5).Contains);
            // Nor may the rings leave a long name a corner of the bench. Then it touches them as little as this.
            var room = true;
            if (tool == "turn")
            {
                var middle = Drawn(Handle(0).position);
                var apart = Vector2.Max(bench.max - middle, middle - bench.min) - tag.size - Vector2.one * 6;
                room = Vector2.Max(apart, Vector2.zero).magnitude > handles.Max(point => Vector2.Distance(point, middle)) + 10;
            }
            return covered > (room ? 0 : 8) ? $"{tag} covers {covered} points of the handles, room {room}" : null;
        }

        private void Hands(string method, params object[] arguments)
        {
            typeof(Presentation.Shipyard).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_yard, arguments);
        }
    }
}
