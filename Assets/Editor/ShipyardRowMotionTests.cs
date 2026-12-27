using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // How the filter, the cards and the buttons of the chosen part come and go. What they are counts at once.
    public partial class ShipyardTests
    {
        [Test]
        public void AGlideTurnsRoundFromWhereItIsSeen()
        {
            var seen = -1f;
            var glide = new Glide(new VisualElement(), share => seen = share);
            Assert.IsFalse(glide.Running);
            glide.Go(1, 0.2f);
            Assert.AreEqual(0, seen);
            // One long frame does not skip the way.
            glide.Pass(5);
            Assert.That(seen, Is.GreaterThan(0.1f).And.LessThan(0.6f));
            var before = seen;
            glide.Go(0, 0.15f);
            Assert.AreEqual(before, seen);
            glide.Pass(0.01);
            Assert.Less(seen, before);
            for (var i = 0; i < 4; i++)
            {
                glide.Pass(0.05);
            }
            Assert.AreEqual(0, seen);
            Assert.IsFalse(glide.Running);
        }

        // As drawn, not as the style has it: the clay is that of today once a change is over.
        [UnityTest]
        public IEnumerator TheFilterAndJoinAreDrawnAsTheyAre([Values(false, true)] bool less)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = less;
                UiSize.Choose(130);
                yield return UseScreen(1334, 750, 326);
                LoadMochi();
                yield return Open("tray");
                yield return Seconds(0.6f);
                AssertDrawn("parts-filter", "button", "At first");
                for (var turn = 0; turn < 2; turn++)
                {
                    foreach (var face in new[] { "chosen", "button" })
                    {
                        TapButton("parts-filter", 1);
                        yield return Seconds(0.6f);
                        TapButton("filter-tanks", 1);
                        yield return Seconds(0.6f);
                        AssertDrawn("parts-filter", face, $"Turn {turn}");
                    }
                }
                Hold(1);
                yield return Seconds(0.6f);
                AssertDrawn("blend", "chosen", "A part is chosen");
                foreach (var face in new[] { "button", "chosen", "button" })
                {
                    TapButton("blend", 1);
                    yield return Seconds(0.6f);
                    AssertDrawn("blend", face, "Joined another way");
                }
                // Parts that join another way. No press draws the button anew then, and it never locks.
                foreach (var (part, face) in new[] { (2, "chosen"), (1, "button"), (2, "chosen") })
                {
                    Hold(part);
                    yield return Seconds(0.6f);
                    AssertDrawn("blend", face, $"Part {part}");
                }
                // Another part, and none in between, where the button locks and opens again.
                Hold(-1);
                yield return Seconds(0.6f);
                Hold(2);
                yield return Seconds(0.6f);
                AssertDrawn("blend", "chosen", "Another part");
                // With the keys, which colour it for as long as they are in use.
                Press("parts-filter");
                yield return Seconds(0.6f);
                Press("filter-tanks");
                yield return Seconds(0.6f);
                AssertDrawn("parts-filter", "focus", "Set with the keys");
                Tap(FreePlace());
                yield return Seconds(0.6f);
                AssertDrawn("parts-filter", "chosen", "A finger again");
            }
            finally
            {
                UiMotion.Reduced = reduced;
                LeavePhone(saved);
            }
        }

        // Beside the sign, left and right, where raised clay is closest to its own colour. The frame of the keys lies around the clay.
        private void AssertDrawn(string name, string colour, string where)
        {
            var area = _root.Q(name).worldBound;
            var framed = colour == "focus";
            var scale = _screen.width / _root.panel.visualTree.layout.width;
            var picture = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var active = RenderTexture.active;
            RenderTexture.active = _screen;
            foreach (var x in framed ? new[] { area.xMin - 3, area.xMax + 3 } : new[] { area.xMin + 0.14f * area.width, area.xMax - 0.14f * area.width })
            {
                picture.ReadPixels(new Rect(Mathf.Floor(x * scale), _screen.height - 1 - Mathf.Floor(area.center.y * scale), 1, 1), 0, 0);
                Color32 seen = picture.GetPixel(0, 0);
                var closest = new[] { "button", "chosen", "focus" }.OrderBy(each => Far(seen, PaletteTests.Named(each))).First();
                Assert.AreEqual(colour, closest, $"{where}: {name} at {x} is {seen}");
            }
            RenderTexture.active = active;
            UnityEngine.Object.Destroy(picture);

            static int Far(Color32 one, Color32 other) => Mathf.Abs(one.r - other.r) + Mathf.Abs(one.g - other.g) + Mathf.Abs(one.b - other.b);
        }

        // Also while the game stands still.
        [UnityTest]
        public IEnumerator TheChoicesGrowWhileTheCardsMakeRoom([Values(false, true)] bool stopped)
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var shelf = _root.Q("shelf");
            var options = _root.Q("filter-options");
            var slot = _root.Q("filter-tanks").parent;
            var pace = Time.timeScale;
            try
            {
                Time.timeScale = stopped ? 0 : pace;
                var closed = shelf.layout;
                Press("parts-filter");
                yield return null;
                yield return null;
                Assert.IsTrue(Shown(options));
                var open = shelf.layout;
                Assert.AreEqual(106, open.y - closed.y, Rounding(), "Laid out where it ends");
                Assert.That(shelf.resolvedStyle.translate.y, Is.LessThan(0).And.GreaterThan(-106 - Rounding()), "Seen on its way");
                Assert.That(slot.resolvedStyle.scale.value.x, Is.GreaterThanOrEqualTo(0.4f).And.LessThan(1));

                // Closed again on the way, it turns round, and nothing on its way out can be pressed.
                var size = slot.resolvedStyle.scale.value.x;
                var place = _root.Q("filter-tanks").worldBound.center;
                Press("parts-filter");
                Assert.AreEqual(size, slot.resolvedStyle.scale.value.x, 0.01f);
                var under = _root.panel.Pick(place);
                Assert.IsFalse(options.Query<Button>().ToList().Any(button => button == under || button.Contains(under)));
                yield return Rested();
                Assert.IsFalse(Shown(options));
                AssertStill(shelf, slot, options);
                Assert.AreEqual(closed, shelf.layout);

                var bottom = shelf.worldBound.yMax;
                Press("parts-filter");
                for (var i = 0; i < 12; i++)
                {
                    yield return null;
                    Assert.GreaterOrEqual(shelf.worldBound.yMax, bottom - Rounding(), "Cards down to the end of the panel");
                }
                yield return Rested();
                AssertStill(shelf, slot, options);
                Assert.AreEqual(open.position, shelf.layout.position);
                Assert.AreEqual(bottom, shelf.worldBound.yMax, Rounding());
                Press("filter-tanks");
                CollectionAssert.AreEqual(new[] { "tank.standard" }, Cards().Where(card => card.style.display != DisplayStyle.None)
                    .Select(card => card.name), "The choice counts at once");
                yield return Rested();
                AssertStill(shelf, slot, options);
                Assert.AreEqual(1, _root.Q("stock").resolvedStyle.opacity, 0.01f);
            }
            finally
            {
                Time.timeScale = pace;
            }
        }

        [UnityTest]
        public IEnumerator TheButtonsOfAPartGrowOutOfThePanel()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var actions = _root.Q("actions");
            Hold(1);
            yield return null;
            yield return null;
            Assert.IsTrue(Shown(_root.Q("remove")));
            Assert.That(actions.resolvedStyle.scale.value.x, Is.GreaterThanOrEqualTo(0.4f).And.LessThan(1));
            Assert.AreEqual(Box(actions).xMin, actions.worldBound.xMin, 0.1f, "They stay at the panel");
            Assert.AreEqual(Box(actions).height, Hidden<ShipyardHud>("_hud").Actions.height - 3, 0.1f, "A name avoids all of them at once");
            yield return Rested();
            Assert.AreEqual(StyleKeyword.Null, actions.style.scale.keyword);

            // Another part: they stand where they are, and only the sign of the join turns.
            Press("blend");
            yield return Rested();
            Assert.AreEqual(1, _root.Q("joins-hard").resolvedStyle.opacity, 0.01f);
            Hold(2);
            Assert.AreEqual(StyleKeyword.Null, actions.style.scale.keyword);
            yield return null;
            yield return null;
            Assert.AreEqual(StyleKeyword.Null, actions.style.scale.keyword);
            Assert.Less(_root.Q("joins-soft").resolvedStyle.opacity, 1, "Turning");
            yield return Rested();
            Assert.AreEqual(1, _root.Q("joins-soft").resolvedStyle.opacity, 0.01f);

            // On their way out they are gone for a finger.
            var place = _root.Q("remove").worldBound.center;
            Hold(-1);
            yield return null;
            Assert.AreNotSame(_root.Q("remove"), _root.panel.Pick(place));
            Assert.IsFalse(_root.Q("remove").focusable || _root.Q("blend").focusable, "And for the keys");
            Assert.AreEqual(Rect.zero, Hidden<ShipyardHud>("_hud").Actions);
            yield return Rested();
            Assert.IsFalse(Shown(actions));
            Assert.AreEqual(StyleKeyword.Null, actions.style.scale.keyword);

            // And they go as they stood. Wings have no join, so theirs is grey to the end.
            foreach (var (part, face) in new[] { (1, "button"), (2, "chosen"), (4, "locked") })
            {
                Hold(part);
                yield return Seconds(0.6f);
                AssertColour(PaletteTests.Named(face), PaletteTests.Face(_root.Q("blend")), $"Part {part}");
                Hold(-1);
                yield return null;
                while (Shown(actions))
                {
                    AssertColour(PaletteTests.Named(face), PaletteTests.Face(_root.Q("blend")), $"Part {part}, leaving");
                    yield return null;
                }
            }
        }

        // On the small phone they come in place of the cards. A finger may be quicker than they grow.
        [UnityTest]
        public IEnumerator AChoiceCanBeTappedBeforeItHasGrown([Values(false, true)] bool reduced)
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                UiMotion.Reduced = reduced;
                UiSize.Choose(130);
                yield return UseScreen(Phones[0].Width, Phones[0].Height, Phones[0].Dpi);
                yield return Open("tray");
                Press("parts-filter");
                yield return null;
                yield return null;
                Assert.AreNotEqual(StyleKeyword.Null, _root.Q("filter-options").style.opacity.keyword, "On their way");
                Tap(Box(_root.Q("filter-tanks").parent).max - Vector2.one * 4);
                yield return Rested();
                AssertFilterButton(PartKind.Tanks);
                Assert.AreEqual(1, Count());
            }
            finally
            {
                UiMotion.Reduced = false;
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator ATapOnRemoveOnlyClosesTheFilter()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Hold(1);
            yield return Rested();
            var count = Count();
            Press("parts-filter");
            yield return Rested();
            Tap("remove");
            yield return Rested();
            Assert.IsFalse(Shown(_root.Q("filter-options")));
            Assert.AreEqual(count, Count());
            Tap("remove");
            Assert.AreEqual(count - 1, Count());
        }

        // What was under the finger is gone with the first tap. A second one there does not reach what comes to light, but one
        // somewhere else is meant.
        [UnityTest]
        public IEnumerator ADoubleTapGoesNoFurtherThanTheFirst()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            var reached = 0;
            foreach (var name in new[] { "space", "shelf" })
            {
                _root.Q(name).RegisterCallback<PointerDownEvent>(_ => reached++, TrickleDown.TrickleDown);
            }
            Hold(1);
            yield return Rested();
            Press("parts-filter");
            yield return Rested();
            var count = Count();
            Tap("filter-tanks");
            yield return null;
            Assert.AreEqual(0, reached);
            Tap("tank.standard");
            Assert.AreEqual(count + 1, Count(), "Another place counts at once");
            yield return Rested();
            Press("parts-filter");
            yield return Rested();
            reached = 0;
            foreach (var (name, taken) in new[] { ("filter-tanks", 0), ("remove", 1) })
            {
                var left = Count() - taken;
                var place = _root.Q(name).worldBound.center;
                Tap(place);
                yield return null;
                Tap(place + Vector2.one * 5);
                Assert.AreEqual(left, Count(), name);
                Assert.AreEqual(0, reached, name);
                yield return Rested();
                Tap(place);
                Assert.AreEqual(1, reached, $"{name}: later it is a tap like any other");
                Hold(1);
                yield return Rested();
                reached = 0;
            }
        }

        // The first of the two lets the part go, and Join and Remove with it, but it did not press either of them.
        [UnityTest]
        public IEnumerator ADoubleTapBetweenJoinAndRemoveLooksAtTheHullAgain()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            Hold(1);
            yield return Rested();
            var middle = Hidden<Vector3>("_pivot");
            Hands("Pan", new Vector2(40, 40));
            yield return null;
            Assert.AreNotEqual(middle, Hidden<Vector3>("_pivot"));
            var gap = (Box(_root.Q("blend")).center + Box(_root.Q("remove")).center) / 2;
            Assert.AreSame(_root.Q("space"), _root.panel.Pick(gap));
            Tap(gap);
            yield return null;
            Assert.AreEqual(-1, Hidden<int>("_selected"));
            Tap(gap);
            yield return null;
            Assert.AreEqual(middle, Hidden<Vector3>("_pivot"));
        }

        [UnityTest]
        public IEnumerator NothingMovesOnThePartsPanelForAnotherLanguageOrSize()
        {
            yield return new EnterPlayMode();
            yield return OpenTray();
            var text = (Localizer)LocalizerHost.Current;
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            var shelf = _root.Q("shelf");
            var options = _root.Q("filter-options");
            var slot = _root.Q("filter-tanks").parent;
            try
            {
                AssertStill(shelf, slot, options);
                Press("parts-filter");
                yield return Rested();
                foreach (var change in new Action[] { () => text.Use(text.Set.Find("de")), () => UiSize.Choose(115), () => UiSize.Choose(100) })
                {
                    change();
                    for (var i = 0; i < 4; i++)
                    {
                        yield return null;
                        AssertStill(shelf, slot, options);
                        Assert.IsTrue(Shown(options));
                    }
                }
                // In the middle of a motion too, everything ends where it belongs.
                Press("parts-filter");
                yield return null;
                text.Use(text.Source);
                UiSize.Choose(115);
                yield return Rested();
                AssertStill(shelf, slot, options);
                Assert.IsFalse(Shown(options));
            }
            finally
            {
                text.Use(text.Source);
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator WithLessMotionThePartsPanelOnlyFades()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Settle();
            var shelf = _root.Q("shelf");
            var options = _root.Q("filter-options");
            var slot = _root.Q("filter-tanks").parent;
            var actions = _root.Q("actions");
            try
            {
                UiMotion.Reduced = true;
                foreach (var open in new[] { true, false })
                {
                    Press("parts-filter");
                    Hold(open ? 1 : -1);
                    yield return null;
                    Assert.That(options.resolvedStyle.opacity, Is.LessThan(1));
                    Assert.That(actions.resolvedStyle.opacity, Is.LessThan(1));
                    for (var i = 0; i < 6; i++)
                    {
                        Assert.AreEqual(StyleKeyword.Null, shelf.style.translate.keyword);
                        Assert.AreEqual(StyleKeyword.Null, slot.style.scale.keyword);
                        Assert.AreEqual(StyleKeyword.Null, actions.style.scale.keyword);
                        yield return null;
                    }
                    yield return Rested();
                    AssertStill(shelf, slot, options);
                    Assert.AreEqual(open, Shown(options));
                    Assert.AreEqual(open, Shown(actions));
                }
            }
            finally
            {
                UiMotion.Reduced = false;
            }
        }

        // Nothing is left that was set for a motion.
        private static void AssertStill(VisualElement shelf, VisualElement slot, VisualElement options)
        {
            Assert.AreEqual(StyleKeyword.Null, shelf.style.translate.keyword);
            Assert.AreEqual(StyleKeyword.Null, shelf.style.opacity.keyword);
            Assert.AreEqual(StyleKeyword.Null, slot.style.scale.keyword);
            Assert.AreEqual(StyleKeyword.Null, options.style.opacity.keyword);
        }
    }
}
