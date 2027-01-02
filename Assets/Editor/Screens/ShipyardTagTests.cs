using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.Yard;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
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
                if (phone && tool != "place")
                {
                    // Beside the open list this screen has no room for handles and a name.
                    yield return Shut("parts");
                }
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
                            // Chosen anew there. How long a name stays where it was is for PartLabelPlaceTests.
                            NameAtOnce(part);
                            yield return TagAtRest();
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
                    ("small text", () => UiSize.Choose(100)), ("no parts", () => Press("parts-toggle")), ("English", () => text.Use(text.Source)),
                    ("large text", () => UiSize.Choose(130)), ("parts again", () => Press("parts-toggle"))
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
                yield return Within(3, () => tag.parent.style.opacity.value > 0 && tag.text == name);
                var place = Hidden<PartLabelPlace>("_tag");
                var first = place.Bead - place.Mark;
                var size = tag.layout.size;
                for (var i = 0; i < 5; i++)
                {
                    yield return null;
                    Assert.Less(Vector2.Distance(first, place.Bead - place.Mark), 1, $"{name}: no correction after showing");
                }
                yield return TagAtRest();
                Assert.Less(Vector2.Distance(first, place.Bead - place.Mark), 1, $"{name}: nor as it grows");
                Assert.Less(Vector2.Distance(place.Bead, Bead()), 1, $"{name}: the drawn bead ends on its pointer");
                Assert.Less(Vector2.Distance(size, tag.layout.size), 1, name);
            }
        }

        // Another text of the same size changes nothing for the search, but showing it makes the name transparent.
        [UnityTest]
        public IEnumerator ANameShownAgainInTheSamePlaceComesBackIntoSight()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            Select(3);
            yield return TagAtRest();
            var place = Hidden<PartLabelPlace>("_tag");
            var searches = -1;
            yield return Within(3, () =>
            {
                var rests = searches == place.Searches;
                searches = place.Searches;
                return rests;
            });
            var tagged = typeof(ShipyardHud).GetField("_tagged", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(tagged);
            tagged.SetValue(Hidden<ShipyardHud>("_hud"), null);
            Hands("ShowTag", 0f);
            var body = _root.Q<Label>("tag").parent;
            Assert.AreEqual(0, body.style.opacity.value, "Not measured in the frame it is shown");
            yield return Within(3, () => body.style.opacity.value > 0);
            Assert.AreEqual(searches, place.Searches, "Its place was not searched again");
        }

        private IEnumerator TagAtRest()
        {
            var text = _root.Q<Label>("tag");
            var place = Hidden<PartLabelPlace>("_tag");
            yield return Within(3, () => text.parent.style.opacity.value > 0 && !place.Moving && !Hidden<LabelGrowth>("_growth").Moving);
        }

        // As for a part that is chosen already when the yard opens, and without a memory of its last place.
        private void NameAtOnce(int part)
        {
            Hidden<PartLabelPlace>("_tag").Leave();
            SetGrowth(default);
            Select(part);
        }

        private void SetGrowth(LabelGrowth growth)
        {
            typeof(Shipyard).GetField("_growth", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_yard, growth);
        }

        private Vector2 Bead() => _root.Q("tag").parent.Q<Label>(className: "bead").worldBound.center;

        // The test alone moves the clock of the name, frame by frame.
        private IEnumerator NameFrames(float seconds, System.Action check = null)
        {
            const float frame = 1 / 60f;
            for (var i = 0; i < Mathf.RoundToInt(seconds / frame); i++)
            {
                Hands("ShowTag", frame);
                check?.Invoke();
                yield return null;
            }
        }

        // After a moment it grows out of its part and is whole. With less motion it only fades, where it belongs.
        [UnityTest]
        public IEnumerator ANameWaitsAndThenGrowsOutOfItsPart([Values(false, true)] bool reduced)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            var before = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = reduced;
                _yard.enabled = false;
                var (place, tag) = (Hidden<PartLabelPlace>("_tag"), _root.Q<Label>("tag"));
                var (body, layer) = (tag.parent, tag.parent.parent);
                Select(3);
                yield return NameFrames(LabelGrowth.Delay - 0.05f, () => Assert.AreEqual(DisplayStyle.None, layer.style.display.value, "It waits"));
                var (way, seen, small) = (0f, 0f, false);
                yield return NameFrames(LabelGrowth.Duration + 0.15f, () =>
                {
                    if (!(body.style.opacity.value > 0))
                    {
                        return;
                    }
                    var (now, size) = (Vector2.Distance(Bead(), place.Mark), body.style.scale.value.value.x);
                    Assert.GreaterOrEqual(now, way - 0.5f, "Only outwards");
                    Assert.GreaterOrEqual(body.style.opacity.value, seen);
                    small |= size < 1;
                    Assert.IsTrue(!reduced || size == 1 && Vector2.Distance(Bead(), place.Bead) < 1, "It does not move");
                    (way, seen) = (now, body.style.opacity.value);
                });
                Assert.AreEqual(!reduced, small, "The bead came out small");
                AssertWhole(tag, place);

                // The view turns: it follows, and does not begin anew.
                _camera.orthographicSize *= 0.9f;
                yield return NameFrames(0.1f, () => Assert.AreEqual(1, Hidden<LabelGrowth>("_growth").Amount));

                // Another one halfway: this one goes back, and only then the next comes.
                var name = tag.text;
                Select(1);
                var last = 1f;
                yield return NameFrames(0.1f, () =>
                {
                    Assert.AreEqual(name, tag.text, "The old name leaves");
                    Assert.Less(Hidden<LabelGrowth>("_growth").Amount, last);
                    last = Hidden<LabelGrowth>("_growth").Amount;
                });
                // Back to the first one: on from what is seen.
                Select(3);
                Hands("ShowTag", 1 / 60f);
                Assert.Greater(Hidden<LabelGrowth>("_growth").Amount, last);
                Assert.AreEqual(name, tag.text);
                Select(1);
                yield return NameFrames(LabelGrowth.Delay + LabelGrowth.Duration + 0.1f);
                Assert.AreEqual(_root.Q(Part(1).Id).tooltip, tag.text);
                AssertWhole(tag, place);
            }
            finally
            {
                UiMotion.Reduced = before;
            }
        }

        private void AssertWhole(Label tag, PartLabelPlace place)
        {
            Assert.IsFalse(Hidden<LabelGrowth>("_growth").Moving);
            Assert.AreEqual((1f, 1f, 1f), (tag.style.scale.value.value.x, tag.style.opacity.value, tag.parent.style.scale.value.value.x));
            Assert.Less(Vector2.Distance(place.Bead, Bead()), 1);
        }

        [UnityTest]
        public IEnumerator ThePartPointerFollowsAnOffCentrePartThroughAnOrthographicZoom()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            Select(3);
            yield return TagAtRest();
            var place = Hidden<PartLabelPlace>("_tag");
            var middle = _root.panel.visualTree.layout.center;
            var anchor = place.Mark - middle;
            var size = _camera.orthographicSize;
            Assert.Greater(anchor.magnitude, 10, "The part must not be in the middle");
            try
            {
                // Change only the projection, and place the tag before another frame can move the camera.
                _camera.orthographicSize = size * 0.75f;
                Hands("ShowTag", 0f);
                var expected = middle + anchor * (size / _camera.orthographicSize);
                Assert.Less(Vector2.Distance(expected, place.Mark), 0.1f);
            }
            finally
            {
                _camera.orthographicSize = size;
            }
        }

        // Its moment begins as it comes off the list, not as it is put down.
        [UnityTest]
        public IEnumerator ANameGrowsInTheHandAndStaysAsThePartIsPutDown()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            OpenDesign(Bare());
            yield return RoomMade();
            _yard.enabled = false;
            var (place, tag) = (Hidden<PartLabelPlace>("_tag"), _root.Q<Label>("tag"));
            var layer = tag.parent.parent;
            var (card, spot) = (_root.Q("tank.standard").worldBound.center, At(new Vector3(0, 0, -2)));
            Touch(0, card, TouchPhase.Began);
            Touch(0, spot, TouchPhase.Moved);
            Assert.AreEqual(2, Count());
            yield return NameFrames(LabelGrowth.Delay - 0.05f, () => Assert.AreEqual(DisplayStyle.None, layer.style.display.value, "It waits"));
            yield return NameFrames(LabelGrowth.Duration + 0.15f);
            AssertWhole(tag, place);

            // It goes along, always as far from the part.
            var (aside, step) = (place.Bead - place.Mark, 0);
            yield return NameFrames(0.5f, () =>
            {
                AssertCalm(tag, place, ref aside);
                step++;
                Touch(0, spot + 20 * new Vector2(Mathf.Sin(step * 0.2f), Mathf.Cos(step * 0.2f) - 1), TouchPhase.Moved);
            });
            Assert.IsFalse(tag.worldBound.Contains(Hidden<Vector2>("_finger")), "Not under the finger");

            var mark = place.Mark;
            Touch(0, Hidden<Vector2>("_finger"), TouchPhase.Ended);
            Assert.IsFalse(Hidden<bool>("_holding"));
            yield return NameFrames(0.5f, () =>
            {
                AssertCalm(tag, place, ref aside);
                Assert.Less(Vector2.Distance(mark, place.Mark), 8, "Its point does not jump");
                mark = place.Mark;
            });

            // A part of the ship keeps its name as it is taken up.
            spot = At(Part(1).Position);
            Touch(0, spot, TouchPhase.Began);
            Touch(0, spot + Vector2.right * 30, TouchPhase.Moved);
            Assert.IsTrue(Hidden<bool>("_carried"));
            yield return NameFrames(0.2f, () => AssertCalm(tag, place, ref aside));

            // Over the list it is a card, and its moment begins again as it comes back.
            Touch(0, card, TouchPhase.Moved);
            yield return NameFrames(0.2f);
            Assert.AreEqual(DisplayStyle.None, layer.style.display.value, "Back on the list");
            Touch(0, spot, TouchPhase.Moved);
            yield return NameFrames(LabelGrowth.Delay - 0.05f, () => Assert.AreEqual(DisplayStyle.None, layer.style.display.value, "It waits again"));
            yield return NameFrames(LabelGrowth.Duration + 0.15f);
            AssertWhole(tag, place);

            // So it does if it comes back before the label is gone. That one leaves where it was.
            Touch(0, card, TouchPhase.Moved);
            yield return NameFrames(0.05f);
            var (old, seen) = (place.Mark, Hidden<LabelGrowth>("_growth").Amount);
            Assert.That(seen, Is.InRange(0.1f, 0.95f));
            Touch(0, spot + new Vector2(-40, -30), TouchPhase.Moved);
            yield return NameFrames(LabelGrowth.Delay - 0.05f, () =>
            {
                var now = Hidden<LabelGrowth>("_growth").Amount;
                Assert.IsTrue(now < seen || now == 0, $"From {seen} to {now}");
                Assert.AreEqual(old, place.Mark, "It does not jump to the new place");
                seen = now;
            });
            Assert.AreEqual(DisplayStyle.None, layer.style.display.value);
            yield return NameFrames(LabelGrowth.Duration + 0.15f);
            AssertWhole(tag, place);
            Touch(0, spot, TouchPhase.Ended);
        }

        private void AssertCalm(Label tag, PartLabelPlace place, ref Vector2 aside)
        {
            Assert.AreEqual((1f, 1f), (Hidden<LabelGrowth>("_growth").Amount, tag.parent.style.opacity.value));
            Assert.Less(Vector2.Distance(aside, place.Bead - place.Mark), 8.1f, "It never jumps");
            aside = place.Bead - place.Mark;
        }

        // How much of a name may lie on the outline of its part: as good as nothing, and more where the
        // part itself leaves no room.
        private const float Clear = 0.02f;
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
            var outline = Outline(Part(part));
            // Solar wings can leave no room on a small phone. Even then most of the name is off them. Arrows point down below.
            var level = Mathf.Max(tool == "offset" ? 0 : bench.yMax - outline.yMax, outline.yMin - bench.yMin) < tag.height + 12;
            var tight = level && Mathf.Max(bench.xMax - outline.xMax, outline.xMin - bench.xMin) < tag.width + 12;
            var limit = tight ? Crowded : Clear;
            var shared = Mathf.Max(Mathf.Min(tag.xMax, outline.xMax) - Mathf.Max(tag.xMin, outline.xMin), 0) *
                Mathf.Max(Mathf.Min(tag.yMax, outline.yMax) - Mathf.Max(tag.yMin, outline.yMin), 0) / (tag.width * tag.height);
            if (shared > limit)
            {
                return $"{tag} covers the part at {outline} by {shared}, over {limit}, in {bench}";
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
            typeof(Presentation.Yard.Shipyard).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_yard, arguments);
        }
    }
}
