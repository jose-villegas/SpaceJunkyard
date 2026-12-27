using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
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
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return EnterFlight();
            yield return Seconds(1);
            var (most, budget, drops) = (FacePictures.MostPages, FacePictures.Budget, 0);
            Action count = () => drops++;
            FacePictures.Dropped += count;
            try
            {
                (FacePictures.MostPages, FacePictures.Budget) = (2, 1000);
                var (album, kind, scale) = (ClayFaces.AlbumOf(_flight), ClayFace.Skin.Find("button"), _flight.scaledPixelsPerPoint);
                for (var i = 1; i <= 12; i++)
                {
                    FacePictures.Prepare(album, kind, null, new Color(i / 20f, 0, 0), Color.clear, Vector2.one * 900 / scale, Vector4.one * 10, scale);
                    Assert.LessOrEqual(Pages().Length, 2);
                    yield return null;
                }
                yield return Seconds(1);
                Assert.LessOrEqual(Pages().Length, 2);
                Assert.AreEqual(1, drops, "Drawn anew once, and not again and again");
                Assert.IsEmpty(Bare(_flight));
            }
            finally
            {
                FacePictures.Dropped -= count;
                (FacePictures.MostPages, FacePictures.Budget) = (most, budget);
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
