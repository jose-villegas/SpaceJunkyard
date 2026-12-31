using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.Tests.UI.Skin;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // How long the pictures of clay are kept, and that nothing goes on once its face is gone.
    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator PagesGoWithTheLastScreenOfTheirScene()
        {
            yield return new EnterPlayMode();
            var dropped = 0;
            Action count = () => dropped++;
            FacePictures.Dropped += count;
            try
            {
                yield return OpenYard();
                LoadMochi();
                yield return Within(60, () => _yard.Settled);
                yield return Seconds(1);
                var yard = Held("yard");
                Press("launch");
                yield return EnterFlight();
                yield return Seconds(1);
                Assert.IsTrue(yard.All(page => page == null), "The yard is gone, and its pages with it");
                Held("flight");
                yield return Sell(Ship(World), 5);
                yield return Seconds(1);
                var (flight, pictures) = (Held("flight, in its berth"), FacePictures.Count);
                dropped = 0;
                yield return OpenBay();
                yield return Within(60, () => _yard.Settled);
                yield return Seconds(1);
                var both = Held("refit over the flight");
                CollectionAssert.IsSubsetOf(flight, both, "The flight keeps its own");
                Assert.IsEmpty(Bare(_root), "In the yard");
                Assert.AreEqual(0, dropped, "Nothing is painted twice for the refit");
                Press("cancel");
                yield return LeaveBay();
                yield return TwoFrames();
                Assert.IsEmpty(Bare(_flight), "Right after the refit");
                yield return Seconds(1);
                Assert.IsTrue(both.Except(flight).All(page => page == null), "The pages of the yard are gone");
                CollectionAssert.AreEquivalent(flight, Held("back in the flight"));
                Assert.AreEqual(0, dropped, "Nothing is painted twice for the way back");
                Assert.IsEmpty(Bare(_flight), "Back in the flight");
                Debug.Log($"CLAY PAGES new pictures of the flight since its refit: {FacePictures.Count - pictures}");
            }
            finally
            {
                FacePictures.Dropped -= count;
            }
            // Or an Editor that loads its code anew would keep them for good.
            yield return new ExitPlayMode();
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<RenderTexture>().Where(page => page.name == "Clay faces"), "After the game");
        }

        private static RenderTexture[] Held(string where)
        {
            var pages = Pages();
            Debug.Log($"CLAY PAGES {where}: {pages.Length} pages ({string.Join(", ", pages.Select(page => $"{page.width} x {page.height}"))}), " +
                $"{pages.Sum(page => 4.0 * page.width * page.height) / (1 << 20):0} MB, {FacePictures.Count} pictures");
            return pages;
        }

        // What is in sight and has no picture.
        private static string[] Bare(VisualElement screen)
        {
            return screen.Query().Where(each => Shown(each) && (ClayFaces.IsFlat(each) || !ClayFaces.IsReady(each))).ToList().Select(each => each.name).ToArray();
        }

        // More than all pages can hold is asked for. The screen goes on with what there may be.
        [UnityTest]
        public IEnumerator Flight_PagesHaveAnEnd()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            yield return Seconds(1);
            var (most, budget, drops) = (FacePictures.MostPages, FacePictures.Budget, 0);
            Action count = () => drops++;
            FacePictures.Dropped += count;
            try
            {
                (FacePictures.MostPages, FacePictures.Budget) = (2, 1000);
                var (album, kind, scale) = (ClayFaces.AlbumOf(_flight), ClayFace.Skin.Find("button"), _flight.scaledPixelsPerPoint);
                // The second time it is too soon to clear them again.
                foreach (var green in new[] { 0, 0.5f })
                {
                    for (var i = 1; i <= 12; i++)
                    {
                        FacePictures.Prepare(album, kind, null, new Color(i / 20f, green, 0), Color.clear, Vector2.one * 900 / scale, Vector4.one * 10, scale);
                        Assert.LessOrEqual(Pages().Length, 2);
                        yield return null;
                    }
                    yield return Seconds(1);
                    Assert.LessOrEqual(Pages().Length, 2);
                    Assert.AreEqual(1, drops, "Drawn anew once, and not again and again");
                }
                Assert.IsEmpty(Bare(_flight));
            }
            finally
            {
                FacePictures.Dropped -= count;
                (FacePictures.MostPages, FacePictures.Budget) = (most, budget);
            }
        }

        // In a scene that goes on nothing waits for a job, however long it takes, and the face is there as soon as it is done.
        [UnityTest]
        public IEnumerator Flight_NobodyWaitsForAPicture()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            yield return Seconds(1);
            var budget = FacePictures.Budget;
            try
            {
                // Without any time left, so that only its turn can bring it.
                FacePictures.Budget = 0;
                var cold = Cold();
                _flight.Add(cold);
                ClayFaces.Dress(cold);
                FacePictures.Picture picture = null;
                var album = ClayFaces.AlbumOf(_flight);
                yield return Within(5, () => (picture = Keep(album, each => each.Face == ClayFaces.Colour(cold))) != null);
                var until = Time.frameCount + 30;
                while (Time.frameCount < until)
                {
                    yield return null;
                    Assert.IsTrue(ClayFaces.IsFlat(cold), "Plain for as long as it takes");
                }
                Assert.IsFalse(picture.Work.IsCompleted, "Somebody waited until the gate gave up");
                Gate.Set();
                Assert.IsTrue(SpinWait.SpinUntil(() => picture.Work.IsCompleted, 5000));
                var done = Time.frameCount;
                yield return Within(5, () => Time.frameCount > done);
                Assert.IsFalse(ClayFaces.IsFlat(cold), "In the first frame after it is done");
                Assert.AreEqual(done + 1, Time.frameCount);
            }
            finally
            {
                Gate.Set();
                FacePictures.Budget = budget;
            }
        }

        // With all pages full, a face without room is drawn once, and again only when there is room.
        [UnityTest]
        public IEnumerator Flight_AFaceWithoutRoomDoesNotAskInEveryFrame()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            yield return Seconds(1);
            var (budget, drops, told) = (FacePictures.Budget, 0, 0);
            Action count = () => drops++;
            Application.LogCallback listen = (words, _, _) => told += words.StartsWith("Clay: all ") ? 1 : 0;
            Application.logMessageReceived += listen;
            FacePictures.Dropped += count;
            try
            {
                yield return FillTwice(() => drops);
                // One with nothing like it, one that another stands in for, and the soft edge of a list.
                var (cold, other) = (Cold(), new Button { name = "other" });
                other.AddToClassList(ButtonRole.Plain);
                (other.style.position, other.style.width, other.style.height) = (Position.Absolute, 231, 57);
                var edge = EdgeFades.Add(cold, "fade-bottom", EdgeFades.Edge.Bottom);
                edge.AddToClassList("shown");
                var drawn = new Dictionary<VisualElement, int> { [cold] = 0, [other] = 0, [edge] = 0 };
                foreach (var each in drawn.Keys.ToList())
                {
                    each.generateVisualContent += _ => drawn[each]++;
                }
                foreach (var each in new[] { cold, other })
                {
                    _flight.Add(each);
                    ClayFaces.Dress(each);
                }
                yield return Seconds(0.5f);
                Assert.IsTrue(ClayFaces.IsFlat(cold), "Nothing is like it");
                Assert.IsFalse(ClayFaces.IsFlat(other), "Another stands in");
                foreach (var each in drawn.Keys.ToList())
                {
                    Assert.Greater(drawn[each], 0, each.name);
                    drawn[each] = 0;
                }
                var until = Time.frameCount + 30;
                yield return Within(5, () => Time.frameCount >= until);
                Assert.AreEqual(1, drops, "Still full");
                Assert.IsEmpty(drawn.Where(each => each.Value > 0).Select(each => $"{each.Key.name} was drawn {each.Value} times"));
                yield return CheckAFadeThatMoves();
                Assert.AreEqual(1, drops, "Still full after that");
                yield return Within(15, () => drops == 2);
                yield return TwoFrames();
                Assert.IsFalse(ClayFaces.IsFlat(cold), "There is room again");
                Assert.IsTrue(drawn.Values.All(each => each > 0), "All are drawn anew");
                Assert.AreEqual(1, told, "Lines in the log");
            }
            finally
            {
                Application.logMessageReceived -= listen;
                FacePictures.Dropped -= count;
                FacePictures.Budget = budget;
            }
        }

        // From one face without room to another: only the one it lies on now wakes it.
        private IEnumerator CheckAFadeThatMoves()
        {
            var (first, second) = (Cold(), Cold());
            foreach (var each in new[] { first, second })
            {
                _flight.Add(each);
                ClayFaces.Dress(each);
            }
            var (fade, drawn) = (EdgeFades.Add(first, "fade-bottom", EdgeFades.Edge.Bottom), 0);
            fade.AddToClassList("shown");
            fade.generateVisualContent += _ => drawn++;
            yield return Seconds(0.2f);
            Assert.Greater(drawn, 0, "On the first");
            drawn = 0;
            second.hierarchy.Add(fade);
            yield return Seconds(0.2f);
            Assert.Greater(drawn, 0, "On the second");
            Assert.IsTrue(ClayFaces.IsFlat(first) && ClayFaces.IsFlat(second), "Both without room");
            drawn = 0;
            first.RemoveFromClassList(ButtonRole.Take);
            yield return Seconds(0.2f);
            Assert.AreEqual(0, drawn, "The first is nothing to it any more");
            second.RemoveFromClassList(ButtonRole.Take);
            yield return Seconds(0.2f);
            Assert.Greater(drawn, 0, "The second wakes it");
            first.RemoveFromHierarchy();
            second.RemoveFromHierarchy();
        }

        // Refused, with nothing to stand in but one that is still being painted: that one comes a frame after it is done.
        [UnityTest]
        public IEnumerator Flight_AFaceWithoutRoomTakesOneThatIsStillPainted()
        {
            yield return new EnterPlayMode();
            yield return SceneManager.LoadSceneAsync(SceneNames.SampleScene);
            yield return EnterFlight();
            yield return Seconds(1);
            var (budget, drops) = (FacePictures.Budget, 0);
            Action count = () => drops++;
            FacePictures.Dropped += count;
            try
            {
                FacePictures.Picture picture = null;
                yield return FillTwice(() => drops, () =>
                {
                    var album = ClayFaces.AlbumOf(_flight);
                    // Not on the screen: only its picture is on the way.
                    FacePictures.Prepare(album, ClayFace.Skin.Find("button"), ClayFace.Skin.Tone("take"), PaletteTests.Named("take"),
                        Color.clear, new Vector2(120, 40), 20 * Vector4.one, _flight.scaledPixelsPerPoint);
                    picture = Keep(album, each => each.Tone == "take");
                });
                var cold = Cold();
                var edge = EdgeFades.Add(cold, "fade-bottom", EdgeFades.Edge.Bottom);
                edge.AddToClassList("shown");
                _flight.Add(cold);
                ClayFaces.Dress(cold);
                yield return Seconds(0.3f);
                Assert.IsTrue(ClayFaces.IsFlat(cold), "Nothing is there yet");
                Assert.IsFalse(picture.Work.IsCompleted, "Somebody waited until the gate gave up");
                Gate.Set();
                Assert.IsTrue(SpinWait.SpinUntil(() => picture.Work.IsCompleted, 5000));
                yield return TwoFrames();
                Assert.IsFalse(ClayFaces.IsFlat(cold), "The other stands in");
                Assert.AreEqual(1, drops, "Without room of its own");
                // Both are at rest again.
                yield return TwoFrames();
                var drawn = 0;
                cold.generateVisualContent += _ => drawn++;
                edge.generateVisualContent += _ => drawn++;
                yield return TwoFrames();
                drawn = 0;
                yield return Seconds(0.3f);
                Assert.AreEqual(0, drawn, "Drawn again and again");
            }
            finally
            {
                Gate.Set();
                FacePictures.Dropped -= count;
                FacePictures.Budget = budget;
            }
        }

        // A picture that is not done before the gate opens. Null as long as there is none like it.
        private static FacePictures.Picture Keep(FacePictures.Album album, Predicate<FacePictures.Picture> like)
        {
            var picture = album.Waiting.Find(like);
            if (picture != null)
            {
                Gate.Reset();
                picture.Work = new GateJob().Schedule(picture.Work);
                JobHandle.ScheduleBatchedJobs();
            }
            return picture;
        }

        // The second time it is too soon to clear the pages, so they stay full for some seconds.
        private IEnumerator FillTwice(Func<int> drops, Action before = null)
        {
            FacePictures.Budget = 1000;
            Fill(0);
            yield return Within(5, () => drops() == 1);
            yield return Seconds(1);
            before?.Invoke();
            Fill(0.5f);
        }

        // A look that nothing in the flight has asked for before.
        private static VisualElement Cold()
        {
            var cold = new VisualElement { name = "cold" };
            cold.AddToClassList(ButtonRole.Take);
            (cold.style.position, cold.style.width, cold.style.height) = (Position.Absolute, 80, 40);
            return cold;
        }

        // Until not even a small face has room.
        private void Fill(float green)
        {
            var (album, kind, scale) = (ClayFaces.AlbumOf(_flight), ClayFace.Skin.Find("button"), _flight.scaledPixelsPerPoint);
            var asked = 0;
            foreach (var side in new[] { 900, 400, 200, 100, 50, 24, 12 })
            {
                for (var before = -1; before < FacePictures.Count;)
                {
                    before = FacePictures.Count;
                    FacePictures.Prepare(album, kind, null, new Color(++asked / 4096f, green, 0), Color.clear, Vector2.one * side / scale, Vector4.one * 4 / scale, scale);
                    Assert.Less(asked, 4000);
                }
            }
        }

        // What follows a colour on its way is drawn in every frame. Without a face, or off the screen, nobody tells it to stop.
        [UnityTest]
        public IEnumerator AFaceThatIsGoneIsNotDrawnInEveryFrame()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return Within(60, () => _yard.Settled);
            var button = new Button { name = "followed", text = "Clay" };
            button.AddToClassList(ButtonRole.Plain);
            button.style.position = Position.Absolute;
            button.style.transitionProperty = new List<StylePropertyName> { new("color") };
            button.style.transitionDuration = new List<TimeValue> { new(20) };
            button.style.color = Color.white;
            _root.Add(button);
            ClayFaces.Dress(button);
            yield return Seconds(0.2f);
            button.style.color = Color.red;
            yield return Within(1, () => ClayFaces.Follows(button));
            ButtonRole.Give(button, ButtonRole.Refused);
            yield return TwoFrames();
            Assert.IsFalse(ClayFaces.Follows(button), "Without clay");
            ButtonRole.Give(button, ButtonRole.Plain);
            yield return TwoFrames();
            button.style.color = Color.blue;
            yield return Within(1, () => ClayFaces.Follows(button));
            button.RemoveFromHierarchy();
            Assert.IsFalse(ClayFaces.Follows(button), "Off the screen");
            _root.Add(button);
            yield return Seconds(0.2f);
            Assert.IsFalse(ClayFaces.Follows(button), "On it again, and at rest");
            Assert.IsFalse(ClayFaces.IsFlat(button));

            // Closed and opened again before either is done.
            for (var i = 0; i < 3; i++)
            {
                Hold(1);
                yield return null;
                yield return null;
                Hold(-1);
                yield return null;
            }
            Hold(1);
            yield return Rested();
            yield return Seconds(0.5f);
            Assert.IsEmpty(_root.Query().Where(ClayFaces.Follows).ToList().Select(each => each.name));
        }
    }
}
