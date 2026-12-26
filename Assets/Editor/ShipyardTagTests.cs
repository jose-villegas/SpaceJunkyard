using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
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
                        Hold(part);
                        yield return RoomMade();
                        var home = Hidden<Vector3>("_pivot");
                        // Where it is, then close under the top of the bench, and at its left.
                        foreach (var corner in new[] { "", "top", "left" })
                        {
                            var bench = Bench();
                            var spot = At(Part(part).Position);
                            Hands("Pan", corner == "top" ? new Vector2(0, bench.yMin + 30 - spot.y)
                                : corner == "left" ? new Vector2(bench.xMin + 30 - spot.x, 0) : Vector2.zero);
                            // Chosen anew there. How long a name stays where it was is for YardTagTests.
                            Select(-1);
                            yield return null;
                            Select(part);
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

        // Another language, text size or panel gives the name another size or bench while the part stays chosen.
        [UnityTest]
        public IEnumerator TheNameFindsItsPlaceAgainWhenTheYardChanges([Values("place", "offset", "turn")] string tool)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var text = (Localizer)LocalizerHost.Current;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                LoadMochi();
                Press(tool);
                Hold(3);
                Assert.AreEqual("tank.standard", Part(3).Id);
                var changes = new (string Name, System.Action Do)[]
                {
                    ("as it is", () => { }), ("German", () => text.Use(text.Set.Find("de"))), ("Japanese", () => text.Use(text.Set.Find("ja"))),
                    ("small text", () => UiSize.Choose(100)), ("tray", () => Press("tray-toggle")), ("English", () => text.Use(text.Source)),
                    ("large text", () => UiSize.Choose(130)), ("tray again", () => Press("tray-toggle"))
                };
                foreach (var (name, change) in changes)
                {
                    change();
                    yield return null;
                    yield return RoomMade();
                    yield return TagAtRest();
                    Assert.IsNull(TagFault(3, tool), name);
                    var tag = _root.Q<Label>("tag");
                    var words = tag.MeasureTextSize(tag.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    Assert.GreaterOrEqual(tag.contentRect.width, words.x - 1, $"{name}: all of the name fits");
                }
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator TheNameStandsInItsPlaceFromTheFirstFrame()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            // The first name of all, another one, and one that was gone in between.
            foreach (var part in new[] { 3, 1, -1, 1 })
            {
                Select(part);
                if (part < 0)
                {
                    yield return null;
                    yield return null;
                    Assert.IsFalse(Named());
                    continue;
                }
                var tag = _root.Q<Label>("tag");
                var name = _root.Q(Part(part).Id).tooltip;
                yield return Within(3, () => Named() && tag.text == name && tag.layout.width > 0);
                var first = tag.worldBound;
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                }
                Assert.Less(Vector2.Distance(first.center, tag.worldBound.center), 1, $"{name}: {first}, then {tag.worldBound}");
                Assert.Less(Vector2.Distance(first.size, tag.worldBound.size), 1, name);
            }
        }

        // Every limit where a new choice would change sides, in the real yard with the sizes it measures.
        [UnityTest]
        public IEnumerator TheNameChangesSidesOnceAtMostWhileTheShipTurnsToAndFro([Values("place", "offset", "turn")] string tool)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                LoadMochi();
                Press(tool);
                var tag = Hidden<YardTag>("_tag");
                var sizes = 0;
                Hidden<ShipyardHud>("_hud").TagMeasured += () => sizes++;
                var limits = 0;
                for (var part = 1; part < Count() && limits < 4; part++)
                {
                    Look(new Vector2(39, 0));
                    Select(part);
                    yield return RoomMade();
                    yield return TagAtRest();
                    sizes = 0;
                    var last = SideOf(tag);
                    for (var yaw = 0.5f; yaw < 360 && limits < 4; yaw += 0.5f)
                    {
                        Look(new Vector2(39, yaw));
                        tag.Leave();
                        yield return null;
                        yield return null;
                        var side = SideOf(tag);
                        if (side == last)
                        {
                            continue;
                        }
                        last = side;
                        // Still a limit once the view has come to rest?
                        var found = new int[2];
                        for (var i = 1; i >= 0; i--)
                        {
                            Look(new Vector2(39, yaw - 0.5f * (1 - i)));
                            yield return RoomMade();
                            tag.Leave();
                            yield return null;
                            yield return null;
                            found[i] = SideOf(tag);
                        }
                        if (found[0] == found[1])
                        {
                            continue;
                        }
                        limits++;
                        var changes = 0;
                        var now = found[0];
                        for (var i = 0; i < 16; i++)
                        {
                            Look(new Vector2(39, yaw - 0.5f * (i % 2)));
                            yield return null;
                            yield return null;
                            changes += SideOf(tag) == now ? 0 : 1;
                            now = SideOf(tag);
                        }
                        Assert.LessOrEqual(changes, 1, $"{Part(part).Id} at {yaw}");
                    }
                    Assert.AreEqual(0, sizes, $"{Part(part).Id}: the same text has the same size");
                }
                Assert.Greater(limits, 0, "There are limits to cross");
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        private static int SideOf(YardTag tag)
        {
            return (int)typeof(YardTag).GetField("_spot", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tag);
        }

        private IEnumerator TagAtRest()
        {
            var until = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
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

        // How much of a name may lie on the outline of its part: as good as nothing, only its edge where Join and Remove take
        // the one side with room, and more where the part itself leaves no room.
        private const float Clear = 0.02f;
        private const float EdgeOnly = 0.06f;
        private const float Crowded = 0.2f;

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
            var actions = Hidden<ShipyardHud>("_hud").Actions;
            if (actions.width > 0 && tag.Overlaps(actions))
            {
                return $"{tag} on what can be done with the part {actions}";
            }
            var outline = Outline(Part(part));
            // Solar wings can leave no room on a small phone. Even then most of the name is off them. Arrows point down below.
            var level = Mathf.Max(tool == "offset" ? 0 : bench.yMax - outline.yMax, outline.yMin - bench.yMin) < tag.height + 12;
            var tight = level && Mathf.Max(bench.xMax - outline.xMax, outline.xMin - bench.xMin) < tag.width + 12;
            // A name beside the part stands level with its top. Join and Remove take that place where they reach down to it.
            var top = Mathf.Max(outline.yMin, bench.yMin + 6);
            var from = actions.width > 0 && actions.yMin < top + tag.height && actions.yMax > top ? actions.xMax : bench.xMin;
            var taken = level && Mathf.Max(bench.xMax - outline.xMax, outline.xMin - from) < tag.width + 12;
            var limit = tight ? Crowded : taken ? EdgeOnly : Clear;
            var shared = Mathf.Max(Mathf.Min(tag.xMax, outline.xMax) - Mathf.Max(tag.xMin, outline.xMin), 0) *
                Mathf.Max(Mathf.Min(tag.yMax, outline.yMax) - Mathf.Max(tag.yMin, outline.yMin), 0) / (tag.width * tag.height);
            if (shared > limit)
            {
                return $"{tag} covers the part at {outline} by {shared}, over {limit}, beside {actions} in {bench}";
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
