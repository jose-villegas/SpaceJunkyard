using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // One pop-up over the free space of the yard, which takes every touch the pop-up does not keep.
    public partial class ShipyardTests
    {
        private const string News = "Ten words.";
        private const string Trouble = "Something is wrong";

        private readonly List<MessageEnd> _popUpLeft = new();
        private PopUp _popUp;

        private Vector2 PopUpAt => _popUp.worldBound.center;
        private Vector2 PopUpMoved => new(_popUp.resolvedStyle.translate.x, _popUp.resolvedStyle.translate.y);

        [UnityTest]
        public IEnumerator APopUpComesInStaysItsTimeAndLeaves()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            Assert.IsFalse(_popUp.Running, "Nothing to show, nothing to do");
            Assert.IsTrue(_popUp.Show(MessageLevel.Info, News));
            Assert.AreEqual(0, _popUp.style.opacity.value, "Not before it has a size");
            yield return null;
            yield return null;
            Assert.That(_popUp.style.translate.value.y.value, NUnit.Framework.Is.LessThan(0), "From above");
            _popUp.Pass(0.2);
            Assert.That(_popUp.style.translate.value.y.value, NUnit.Framework.Is.LessThan(0), "A slow frame does not skip the way in");
            PassTime(PopUp.ComingSeconds);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            PassTime(2.5);
            Assert.IsTrue(_popUp.Shown);
            for (var passed = 0f; _popUp.Shown && passed < 1; passed += 0.02f)
            {
                PassTime(0.02);
            }
            CollectionAssert.AreEqual(new[] { MessageEnd.Over }, _popUpLeft);
            Assert.IsTrue(_popUp.Running, "On its way out");
            PassTime(PopUp.LeavingSeconds + 0.01);
            Assert.IsFalse(_popUp.Running);
            Assert.AreEqual(DisplayStyle.None, _popUp.style.display.value);
            Assert.AreEqual(1, _popUpLeft.Count, "Said once");

            Assert.IsTrue(_popUp.Show(MessageLevel.Info, News, readAloud: true));
            yield return null;
            yield return null;
            PassTime(6.5);
            Assert.IsTrue(_popUp.Shown, "Read aloud it stays twice as long");
            PassTime(1);
            Assert.AreEqual(2, _popUpLeft.Count);
        }

        [UnityTest]
        public IEnumerator OnlyAnErrorTakesThePlaceOfAnError()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.Show(MessageLevel.Info, News);
            _popUp.Show(MessageLevel.Error, Trouble, true);
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced }, _popUpLeft);
            Assert.IsFalse(_popUp.Show(MessageLevel.Info, News));
            Assert.IsTrue(_popUp.Lasts);
            yield return null;
            yield return null;
            PassTime(600);
            Assert.IsTrue(_popUp.Shown, "Until its reason is gone");
            Assert.AreEqual(DisplayStyle.Flex, _popUp.Q(className: "handle").resolvedStyle.display);
            Assert.IsTrue(_popUp.Show(MessageLevel.Error, Trouble));
            Assert.IsFalse(_popUp.Lasts, "Leaves by itself unless it is asked to stay");
            yield return null;
            yield return null;
            PassTime(MessageTime.Seconds(MessageLevel.Error, Trouble, false) + PopUp.LeavingSeconds + 0.1);
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced, MessageEnd.Replaced, MessageEnd.Over }, _popUpLeft);
        }

        [UnityTest]
        public IEnumerator WhatIsDoneShowsATickFirst()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            _popUp.Leave(MessageEnd.Done);
            CollectionAssert.AreEqual(new[] { MessageEnd.Done }, _popUpLeft);
            PassTime(0.25);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value, "Long enough to see the tick");
            var tick = _popUp.Q(className: "tick");
            yield return Within(5, () => tick.resolvedStyle.opacity == 1 &&
                _popUp.Q(className: "mark").resolvedStyle.unityBackgroundImageTintColor.a == 0);
            Assert.AreEqual("check", tick.resolvedStyle.backgroundImage.texture?.name);
            Assert.AreEqual(1, tick.resolvedStyle.opacity);
            Assert.AreEqual(0, _popUp.Q(className: "mark").resolvedStyle.unityBackgroundImageTintColor.a, "In the place of its sign");
            Assert.AreEqual(0, _popUp.style.translate.value.y.value);
            PassTime(PopUp.DoneSeconds - 0.05 + PopUp.LeavingSeconds);
            Assert.IsFalse(_popUp.Running);
        }

        [UnityTest]
        public IEnumerator AFingerSwipesItAway()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            foreach (var (way, only) in new[] { (new Vector2(0, -20), false), (new Vector2(80, 0), false), (new Vector2(-80, 0), true) })
            {
                _popUpLeft.Clear();
                _popUp.OnlySideways = only;
                yield return ShowPopUp(News);
                var at = PopUpAt;
                Touch(0, at, TouchPhase.Began);
                Assert.IsTrue(_popUp.Held, "Its time stands still");
                Touch(0, at + way / 2, TouchPhase.Moved);
                Touch(0, at + way, TouchPhase.Moved);
                yield return Seconds(0.15f);
                Assert.AreEqual(way, PopUpMoved, $"It follows the finger by {way}");
                PassTime(60);
                Assert.IsTrue(_popUp.Shown, "Held");
                Touch(0, at + way, TouchPhase.Ended);
                CollectionAssert.AreEqual(new[] { MessageEnd.SentAway }, _popUpLeft, $"{way}");
                PassTime(PopUp.LeavingSeconds / 2);
                var gone = new Vector2(_popUp.style.translate.value.x.value, _popUp.style.translate.value.y.value);
                Assert.Greater(Vector2.Dot(gone, way.normalized), way.magnitude, "On, the way it was pushed");
                PassTime(PopUp.LeavingSeconds);
                Assert.IsFalse(_popUp.Running);
            }
        }

        [UnityTest]
        public IEnumerator LetGoTooEarlyItSpringsBack()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var at = PopUpAt;
            foreach (var way in new[] { new Vector2(0, -12), new Vector2(50, 0) })
            {
                Touch(0, at, TouchPhase.Began);
                Touch(0, at + way, TouchPhase.Moved);
                yield return Seconds(0.15f);
                Touch(0, at + way, TouchPhase.Ended);
                Assert.IsTrue(_popUp.Shown && !_popUp.Held, $"{way}");
                PassTime(0.2);
                Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            }
            // The system takes the finger.
            Touch(0, at, TouchPhase.Began);
            Touch(0, at + new Vector2(200, 0), TouchPhase.Moved);
            Touch(0, at + new Vector2(200, 0), TouchPhase.Canceled);
            Assert.IsTrue(_popUp.Shown && !_popUp.Held);
            Assert.IsEmpty(_popUpLeft);
        }

        [UnityTest]
        public IEnumerator EveryOtherTouchReachesTheGame()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var space = _root.Q("space");
            var heard = new List<string>();
            space.RegisterCallback<PointerDownEvent>(evt => heard.Add($"down {evt.pointerId} {(Vector2)evt.position}"));
            space.RegisterCallback<PointerUpEvent>(evt => heard.Add($"up {evt.pointerId}"));
            var at = PopUpAt;
            var finger = PointerId.touchPointerIdBase;

            Touch(0, at, TouchPhase.Began);
            Assert.IsEmpty(heard, "Not clear yet");
            Touch(0, at, TouchPhase.Ended);
            CollectionAssert.AreEqual(new[] { $"down {finger} {at}", $"up {finger}" }, heard, "A tap");

            heard.Clear();
            Touch(0, at, TouchPhase.Began);
            Touch(0, at + new Vector2(0, 12), TouchPhase.Moved);
            CollectionAssert.AreEqual(new[] { $"down {finger} {at}" }, heard, "Pulled down, from where it landed");
            Assert.IsTrue(space.HasPointerCapture(finger) && !_popUp.Held);
            Touch(0, at + new Vector2(0, 60), TouchPhase.Moved);
            Touch(0, at + new Vector2(0, 60), TouchPhase.Ended);
            Assert.IsFalse(space.HasPointerCapture(finger));

            // The second finger lands on the pop-up as well, or beside it.
            foreach (var second in new[] { at + new Vector2(40, 0), at + new Vector2(0, 120) })
            {
                heard.Clear();
                Touch(0, at, TouchPhase.Began);
                Touch(1, second, TouchPhase.Began);
                Assert.IsTrue(space.HasPointerCapture(finger) && space.HasPointerCapture(finger + 1), $"A pinch with {second}");
                Assert.AreEqual(2, heard.Count);
                Touch(1, second, TouchPhase.Ended);
                Touch(0, at, TouchPhase.Ended);
            }

            // The first finger is on the game already.
            heard.Clear();
            Touch(0, at + new Vector2(0, 120), TouchPhase.Began);
            Touch(1, at, TouchPhase.Began);
            Assert.IsTrue(space.HasPointerCapture(finger) && space.HasPointerCapture(finger + 1), "A pinch that ends on it");
            Assert.AreEqual(2, heard.Count);
            Touch(1, at + new Vector2(80, 0), TouchPhase.Moved);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            Touch(1, at + new Vector2(80, 0), TouchPhase.Ended);
            Touch(1, at, TouchPhase.Began);
            Touch(1, at - new Vector2(0, 40), TouchPhase.Moved);
            Touch(1, at - new Vector2(0, 40), TouchPhase.Ended);
            Touch(0, at + new Vector2(0, 120), TouchPhase.Ended);
            Assert.IsTrue(_popUp.Shown && !_popUp.Held);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            Assert.IsEmpty(_popUpLeft);

            // What began on the game never grabs it.
            Touch(0, at + new Vector2(0, 120), TouchPhase.Began);
            Touch(0, at, TouchPhase.Moved);
            Touch(0, at + new Vector2(0, -60), TouchPhase.Moved);
            Touch(0, at + new Vector2(0, -60), TouchPhase.Ended);
            Assert.IsTrue(_popUp.Shown);
            Assert.AreEqual(Vector2.zero, PopUpMoved);
        }

        [UnityTest]
        public IEnumerator InAListUpAndDownReachesWhatLiesBelow()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.OnlySideways = true;
            yield return ShowPopUp(News);
            Touch(0, PopUpAt, TouchPhase.Began);
            Touch(0, PopUpAt - new Vector2(0, 12), TouchPhase.Moved);
            Assert.IsTrue(_root.Q("space").HasPointerCapture(PointerId.touchPointerIdBase));
            Touch(0, PopUpAt - new Vector2(0, 12), TouchPhase.Ended);
            Assert.IsTrue(_popUp.Shown);

            // A list that scrolls takes the finger by itself, or leaves it at its end. Only a tap is still for the game.
            _popUp.ListScrolls = () => true;
            var heard = 0;
            _root.Q("space").RegisterCallback<PointerDownEvent>(_ => heard++);
            foreach (var (way, taps) in new[] { (-12, 0), (12, 0), (0, 1) })
            {
                Touch(0, PopUpAt, TouchPhase.Began);
                Touch(0, PopUpAt + new Vector2(0, way), TouchPhase.Moved);
                Touch(0, PopUpAt + new Vector2(0, way), TouchPhase.Ended);
                Assert.AreEqual(taps, heard, $"Pushed by {way} where the list scrolls");
                Assert.IsTrue(_popUp.Shown && !_popUp.Held);
            }
        }

        [UnityTest]
        public IEnumerator TheMouseHoldsItAndClosesItWithTheX()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.Closable = true;
            yield return ShowPopUp(News);
            var space = _root.Q("space");
            var close = _popUp.Q("pop-up-out");
            Assert.AreEqual(0, close.resolvedStyle.opacity, "Not without the mouse");
            var away = PopUpAt + new Vector2(0, 150);
            MoveMouse(PopUpAt, Vector2.zero);
            Assert.IsFalse(_popUp.Held, "It only lies there");
            MoveMouse(PopUpAt, Vector2.one);
            Assert.IsTrue(_popUp.Held);
            yield return Seconds(0.25f);
            Assert.AreEqual(1, close.resolvedStyle.opacity);
            PassTime(60);
            Assert.IsTrue(_popUp.Shown);
            MoveMouse(away, Vector2.one);
            Assert.IsFalse(_popUp.Held);

            MouseButton(EventType.MouseDown, PopUpAt, 0);
            Assert.IsTrue(space.HasPointerCapture(PointerId.mousePointerId), "A press beside the x is for the game");
            MouseButton(EventType.MouseUp, PopUpAt, 0);
            Assert.IsTrue(_popUp.Shown);

            MoveMouse(close.worldBound.center, Vector2.one);
            var focused = _root.panel.focusController.focusedElement;
            Assert.IsNotNull(focused);
            MouseButton(EventType.MouseDown, close.worldBound.center, 0);
            yield return Seconds(0.15f);
            Assert.AreNotEqual(StyleKeyword.Null, close.style.scale.keyword, "It gives way like every other button");
            CollectionAssert.AreEquivalent(new[] { "opacity", "background-color" }, close.resolvedStyle.transitionProperty.Select(each => each.ToString()), "And moves in no other way");
            MouseButton(EventType.MouseUp, close.worldBound.center, 0);
            CollectionAssert.AreEqual(new[] { MessageEnd.SentAway }, _popUpLeft);
            Assert.AreEqual(focused, _root.panel.focusController.focusedElement, "The keys stay where they were");
            yield return Seconds(0.6f);
            Assert.AreEqual(StyleKeyword.Null, close.style.scale.keyword, "Back in its shape for the next message");
        }

        [UnityTest]
        public IEnumerator WithLessMotionItOnlyFades()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            UiMotion.Reduced = true;
            try
            {
                _popUp.Show(MessageLevel.Info, News);
                yield return null;
                yield return null;
                Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
                PassTime(0.2);
                Assert.AreEqual(1, _popUp.style.opacity.value);
                _popUp.Leave(MessageEnd.Aside);
                PassTime(0.1);
                Assert.That(_popUp.style.opacity.value, NUnit.Framework.Is.InRange(0.01f, 0.99f));
                Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
                PassTime(0.1);
                Assert.IsFalse(_popUp.Running);
            }
            finally
            {
                UiMotion.Reduced = false;
            }
        }

        [UnityTest]
        public IEnumerator TheNextMessageMayComeWhileTheLastOneLeaves()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(Trouble, true);
            void Next(MessageEnd why)
            {
                _popUp.Left -= Next;
                _popUp.Show(MessageLevel.Info, News);
            }
            _popUp.Left += Next;
            Touch(0, PopUpAt, TouchPhase.Began);
            Touch(0, PopUpAt + new Vector2(90, 0), TouchPhase.Moved);
            Touch(0, PopUpAt + new Vector2(90, 0), TouchPhase.Ended);
            Assert.IsTrue(_popUp.Shown && !_popUp.Lasts && !_popUp.Held);
            yield return null;
            yield return null;
            PassTime(0.5);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            _popUp.RemoveFromHierarchy();
            CollectionAssert.AreEqual(new[] { MessageEnd.SentAway, MessageEnd.Aside }, _popUpLeft, "Its screen closed");
        }

        [UnityTest]
        public IEnumerator TheOldMessageLeavesBeforeTheNextOneComes()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var words = _popUp.Q<Label>(className: "words");
            var came = new List<string>();
            _popUp.Comes += () => came.Add(words.text);
            _popUp.Show(MessageLevel.Warning, Trouble);
            Assert.IsTrue(_popUp.Shown, "It counts at once");
            PassTime(0.1);
            var at = _popUp.style.translate.value.y.value;
            Assert.That(at, NUnit.Framework.Is.LessThan(0));
            Assert.AreEqual(News, words.text, "The picture follows");
            _popUp.Show(MessageLevel.Info, "Last");
            Assert.AreEqual(at, _popUp.style.translate.value.y.value, "Another one changes nothing on the way out");
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced, MessageEnd.Replaced }, _popUpLeft);
            Assert.IsEmpty(came, "The old one keeps its place");
            PassTime(0.12);
            Assert.AreEqual("Last", words.text);
            CollectionAssert.AreEqual(new[] { "Last" }, came);
            PassTime(PopUp.ComingSeconds);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);

            _popUp.Show(MessageLevel.Info, News);
            _popUp.Leave(MessageEnd.Aside);
            PassTime(0.3);
            Assert.IsFalse(_popUp.Running, "Sent away before anyone saw it");
            Assert.AreEqual("Last", words.text);
        }

        [UnityTest]
        public IEnumerator TheMouseThePenAndTheWheelReachTheGame()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var space = _root.Q("space");
            var at = PopUpAt;
            foreach (var button in new[] { 1, 2 })
            {
                MouseButton(EventType.MouseDown, at, button);
                Assert.IsTrue(space.HasPointerCapture(PointerId.mousePointerId), $"Button {button}");
                MouseButton(EventType.MouseUp, at, button);
                Assert.IsFalse(space.HasPointerCapture(PointerId.mousePointerId), $"Button {button}");
            }

            var heard = new List<string>();
            space.RegisterCallback<PointerDownEvent>(evt => heard.Add(evt.pointerType));
            space.RegisterCallback<WheelEvent>(evt => heard.Add($"wheel {evt.delta.y}"));
            using (var pen = PointerDownEvent.GetPooled(new PenData { position = at, contactType = PenEventType.PenDown, penStatus = PenStatus.Contact }))
            {
                _root.panel.visualTree.SendEvent(pen);
            }
            space.ReleasePointer(PointerId.penPointerIdBase);
            using (var wheel = WheelEvent.GetPooled(new Event { type = EventType.ScrollWheel, mousePosition = at, delta = new Vector2(0, 3) }))
            {
                _root.panel.visualTree.SendEvent(wheel);
            }
            CollectionAssert.AreEqual(new[] { UnityEngine.UIElements.PointerType.pen, "wheel 3" }, heard);
            Assert.IsTrue(_popUp.Shown);
            Assert.IsEmpty(_popUpLeft);
        }

        [UnityTest]
        public IEnumerator AFingerNeverMeetsTheX()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.Closable = true;
            yield return ShowPopUp(News);
            var space = _root.Q("space");
            var finger = PointerId.touchPointerIdBase;
            var close = _popUp.Q("pop-up-out").worldBound.center;
            Touch(0, close, TouchPhase.Began);
            Assert.IsTrue(_popUp.Held);
            Touch(0, close, TouchPhase.Ended);
            Assert.IsTrue(_popUp.Shown, "It cannot see it");
            Touch(0, close, TouchPhase.Began);
            Touch(0, close - new Vector2(80, 0), TouchPhase.Moved);
            Assert.AreEqual(-80, _popUp.style.translate.value.x.value, "A swipe starts there as well");
            Touch(0, close - new Vector2(80, 0), TouchPhase.Ended);
            CollectionAssert.AreEqual(new[] { MessageEnd.SentAway }, _popUpLeft);
            Assert.IsFalse(space.HasPointerCapture(finger));
        }

        [UnityTest]
        public IEnumerator ATapCountsWhenTheMessageLeavesUnderIt()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var space = _root.Q("space");
            var finger = PointerId.touchPointerIdBase;
            var ups = 0;
            space.RegisterCallback<PointerUpEvent>(_ => ups++);
            Touch(0, PopUpAt, TouchPhase.Began);
            _popUp.Show(MessageLevel.Info, Trouble);
            Assert.IsTrue(space.HasPointerCapture(finger), "Replaced");
            Touch(0, PopUpAt, TouchPhase.Ended);
            PassTime(0.6);
            Touch(0, PopUpAt, TouchPhase.Began);
            Assert.IsTrue(_popUp.Held);
            _popUp.Leave(MessageEnd.Done);
            Assert.IsTrue(space.HasPointerCapture(finger), "Done");
            Touch(0, PopUpAt, TouchPhase.Ended);
            Assert.AreEqual(2, ups);
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced, MessageEnd.Done }, _popUpLeft);
        }

        [UnityTest]
        public IEnumerator CaughtOnItsWayInItGoesOnFromThere()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.Show(MessageLevel.Info, News);
            yield return null;
            yield return null;
            var y = _popUp.style.translate.value.y.value;
            Assert.That(y, NUnit.Framework.Is.LessThan(0));
            var at = PopUpAt;
            Touch(0, at, TouchPhase.Began);
            Touch(0, at + new Vector2(20, 0), TouchPhase.Moved);
            Assert.AreEqual(new Translate(20, y), _popUp.style.translate.value);
            PassTime(0.1);
            Assert.AreEqual(new Translate(20, y), _popUp.style.translate.value, "Held");
            Touch(0, at + new Vector2(20, 0), TouchPhase.Canceled);
            Assert.AreEqual(new Translate(20, y), _popUp.style.translate.value);
            PassTime(0.3);
            Assert.AreEqual(new Translate(0, 0), _popUp.style.translate.value);
            Assert.IsTrue(_popUp.Shown);
        }

        [UnityTest]
        public IEnumerator TakenOffTheScreenItLetsGo()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            _popUp.Closable = true;
            var yard = _root.Q("yard");
            foreach (var (byMouse, showBeforeAttach) in new[] { (false, false), (true, false), (true, true) })
            {
                _popUpLeft.Clear();
                yield return ShowPopUp(News);
                var at = byMouse ? _popUp.Q("pop-up-out").worldBound.center : PopUpAt;
                if (byMouse)
                {
                    MoveMouse(at, Vector2.one);
                    MouseButton(EventType.MouseDown, at, 0);
                }
                else
                {
                    Touch(0, at, TouchPhase.Began);
                }
                Assert.AreEqual(DisplayStyle.Flex, _popUp.style.display.value);
                var mouse = _popUp.ClassListContains("mouse");
                Assert.IsTrue(!byMouse || mouse);
                _popUp.RemoveFromHierarchy();
                CollectionAssert.AreEqual(new[] { MessageEnd.Aside }, _popUpLeft);
                Assert.IsFalse(_popUp.Shown || _popUp.Held || _popUp.Running);
                Assert.AreEqual(DisplayStyle.Flex, _popUp.style.display.value, "No style change on detach");
                Assert.AreEqual(mouse, _popUp.ClassListContains("mouse"));
                yield return null;
                if (byMouse)
                {
                    MouseButton(EventType.MouseUp, at, 0);
                }
                else
                {
                    Touch(0, at, TouchPhase.Ended);
                }
                Assert.AreEqual(1, _popUpLeft.Count, "Said once");
                if (showBeforeAttach)
                {
                    Assert.IsTrue(_popUp.Show(MessageLevel.Info, News));
                }
                yard.Add(_popUp);
                Assert.AreEqual(showBeforeAttach ? DisplayStyle.Flex : DisplayStyle.None, _popUp.style.display.value);
                Assert.IsFalse(_popUp.ClassListContains("mouse"));
                Assert.AreEqual(showBeforeAttach ? PickingMode.Position : PickingMode.Ignore, _popUp.pickingMode);
                Assert.AreEqual(PickingMode.Ignore, _popUp.Q("pop-up-out").pickingMode);
            }
        }

        [UnityTest]
        public IEnumerator NoMessageGetsLostBetweenTwoOthers()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            yield return ShowPopUp(News);
            var taken = new List<bool>();
            _popUp.Left += _ => taken.Add(_popUp.Show(MessageLevel.Error, "In between"));
            Assert.IsTrue(_popUp.Show(MessageLevel.Info, Trouble));
            CollectionAssert.AreEqual(new[] { false }, taken, "Its place is taken");
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced }, _popUpLeft);
            PassTime(0.3);
            Assert.AreEqual(Trouble, _popUp.Q<Label>(className: "words").text);
            _popUp.Leave(MessageEnd.Solved);
            CollectionAssert.AreEqual(new[] { false, true }, taken, "Free again");
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced, MessageEnd.Solved }, _popUpLeft);
        }

        // As the toast will join them: the rules say which tip and when, the pop-up counts its time.
        [UnityTest]
        public IEnumerator ATipHasOneTimeAndItBelongsToThePopUp()
        {
            yield return new EnterPlayMode();
            yield return OpenPopUp();
            var space = _root.Q("space");
            space.Focus();
            var rules = new TipRules(new[] { new TipEntry("news", MessageLevel.Info), new TipEntry("trouble", MessageLevel.Error) }, Preferences.Store);
            var ends = new List<(string, MessageEnd)>();
            rules.Left += (id, why) => ends.Add((id, why));
            rules.Left += (_, why) => _popUp.Leave(why);
            _popUp.Left += rules.Leave;

            Assert.IsTrue(rules.Happen("news"));
            rules.Show("news");
            yield return ShowPopUp(News, rules.Lasts);
            rules.PartInHand = true;
            _popUp.Kept = !rules.Visible;
            PassTime(60);
            Assert.AreEqual("news", rules.Current, "A part in the hand stops it");
            rules.PartInHand = false;
            _popUp.Kept = !rules.Visible;
            Touch(0, PopUpAt, TouchPhase.Began);
            PassTime(60);
            Assert.AreEqual("news", rules.Current, "So does a finger");
            Touch(0, PopUpAt, TouchPhase.Canceled);
            Assert.AreEqual(space, _root.panel.focusController.focusedElement, "The keys stay where they were");

            // An error takes its place, and is sent away.
            Assert.IsTrue(rules.Happen("trouble"));
            rules.Show("trouble");
            yield return ShowPopUp(Trouble, rules.Lasts);
            PassTime(60);
            Assert.AreEqual("trouble", rules.Current);
            Touch(0, PopUpAt, TouchPhase.Began);
            Touch(0, PopUpAt + new Vector2(90, 0), TouchPhase.Moved);
            Touch(0, PopUpAt + new Vector2(90, 0), TouchPhase.Ended);
            Assert.IsFalse(rules.Happen("trouble"), "Not at once");
            CollectionAssert.AreEqual(new[] { ("news", MessageEnd.Replaced), ("trouble", MessageEnd.SentAway) }, ends);
            CollectionAssert.AreEqual(new[] { MessageEnd.Replaced, MessageEnd.SentAway }, _popUpLeft);
        }

        private IEnumerator OpenPopUp()
        {
            yield return OpenYard();
            _popUpLeft.Clear();
            _popUp = new PopUp { style = { position = Position.Absolute, left = Length.Percent(40), top = Length.Percent(40), width = 220 } };
            _popUp.Left += _popUpLeft.Add;
            _root.Q("yard").Add(_popUp);
        }

        private IEnumerator ShowPopUp(string words, bool stays = false)
        {
            Assert.IsTrue(_popUp.Show(stays ? MessageLevel.Error : MessageLevel.Info, words, stays));
            yield return null;
            yield return null;
            PassTime(PopUp.LeavingSeconds + PopUp.ComingSeconds + 0.1);
            yield return null;
            Assert.AreEqual(Vector2.zero, PopUpMoved);
        }

        // In the short steps of a running game.
        private void PassTime(double seconds)
        {
            for (; seconds > 0; seconds -= 0.02)
            {
                _popUp.Pass(Math.Min(seconds, 0.02));
            }
        }

        private void MoveMouse(Vector2 to, Vector2 by)
        {
            using var move = PointerMoveEvent.GetPooled(new Event { type = EventType.MouseMove, mousePosition = to, delta = by });
            _root.panel.visualTree.SendEvent(move);
        }
    }
}
