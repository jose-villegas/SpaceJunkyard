using System.Collections;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Dynamics.Orbiting;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    public class LabelTapTests
    {
        private readonly VisualElement _a = new();
        private readonly VisualElement _b = new();

        [TestCase(22, 22, true)]
        [TestCase(-22, -22, true)]
        [TestCase(22.01f, 0, false)]
        [TestCase(0, -22.01f, false)]
        public void ABeadHasAFingerOfRoom(float x, float y, bool inside)
        {
            var hit = new LabelHit(new Vector2(x, y));
            hit.Offer(_a, new Rect(-9, -9, 18, 18), LabelSign.Pe, default, true);
            Assert.AreEqual(inside, hit.Source == _a);
        }

        [TestCase(1, 0, true)]
        [TestCase(96, 7, true)]
        [TestCase(97, 17, false)]
        public void ChooseTheNearestEvenAtTheEndOfANumber(float x, float y, bool clock)
        {
            var hit = new LabelHit(new Vector2(x, y));
            for (var i = 0; i < 2; i++)
            {
                hit.Offer(_a, new Rect(0, -10, 100, 20), LabelSign.Timer, default, false);
                hit.Offer(_b, new Rect(87, 12, 20, 20), LabelSign.Ap, default, true);
                Assert.AreSame(clock ? _a : _b, hit.Source);
                hit = new LabelHit(new Vector2(x, y));
                hit.Offer(_b, new Rect(87, 12, 20, 20), LabelSign.Ap, default, true);
            }
        }

        [Test]
        public void FollowTheOriginalSignIfAnotherTakesItsPlace()
        {
            var hit = new LabelHit(Vector2.zero, _a);
            hit.Offer(_b, new Rect(-10, -10, 20, 20), LabelSign.Ap, default, false);
            Assert.IsNull(hit.Source);
            var later = new Rect(100, 200, 21, 21);
            hit.Offer(_a, later, LabelSign.Magnet, default, false);
            Assert.AreEqual((_a, later), (hit.Source, hit.Bounds));
        }

        [Test]
        public void ACornerBesideAJoinedLabelStillAnswersForTheTargetAlone()
        {
            var hit = new LabelHit(new Vector2(14, -12));
            hit.Offer(_a, new Rect(-10, -40, 100, 21), LabelSign.Magnet, LabelSign.Timer, false);
            hit.Corners(_b, Vector2.zero, 14, LabelSign.Magnet, false, default);
            Assert.AreSame(_b, hit.Source);
            Assert.AreEqual(LabelSign.None, hit.Second);
        }

        [Test]
        public void ACornerHiddenByTheShipDoesNotCompeteWithTheVisibleOnes()
        {
            const int exceptBottomRight = 0b1110;
            var hidden = new LabelHit(new Vector2(14, 14));
            hidden.Corners(_a, Vector2.zero, 14, LabelSign.Magnet, false, default, exceptBottomRight);
            Assert.IsNull(hidden.Source);
            var visible = new LabelHit(new Vector2(-14, 14));
            visible.Corners(_a, Vector2.zero, 14, LabelSign.Magnet, false, default, exceptBottomRight);
            Assert.AreSame(_a, visible.Source);
            var beside = new LabelHit(new Vector2(6, 14));
            beside.Corners(_a, Vector2.zero, 14, LabelSign.Magnet, false, (new Vector2(14, 14), 8), exceptBottomRight);
            Assert.IsNull(beside.Source, "A visible corner's extra reach stops at the ship");
        }

        [TestCase(14, 14, false)]
        [TestCase(20, 14, false)]
        [TestCase(22, 8, true)]
        [TestCase(6, 20, true)]
        [TestCase(-14, -14, true)]
        public void ACornerBehindTheShipBelongsToTheTargetAllAroundIt(float x, float y, bool target)
        {
            var hit = new LabelHit(new Vector2(x, y));
            hit.Corners(_a, Vector2.zero, 14, LabelSign.Magnet, false, (new Vector2(14, 14), 8));
            Assert.AreEqual(target, hit.Source == _a);
        }

        [TestCase(8, 7, 0, 0, 0)]
        [TestCase(12, 8, 0, 8, 0)]
        [TestCase(26, 22, 0, 14, 14)]
        [TestCase(5, 7, 18, 20, 0)]
        public void TheShipKeepsItsPlaceInsideTheCornerTouchArea(float radius, float clearance, float offset, float x, float y)
        {
            var center = new Vector2(260, 140);
            var ship = center + Vector2.right * offset;
            var at = center + new Vector2(x, y);
            var hit = new LabelHit(at);
            hit.Corners(_a, center, radius, LabelSign.Fuel, radius <= 8, (ship, clearance));
            Assert.IsNull(hit.Source);
            var roll = new LabelHit(center - Vector2.one * radius);
            roll.Corners(_a, center, radius, LabelSign.Fuel, radius <= 8, (ship, clearance));
            Assert.AreSame(_a, roll.Source);
            var follow = new LabelHit(center, _a);
            follow.Corners(_a, center, radius, LabelSign.Fuel, radius <= 8, (ship, clearance));
            Assert.IsTrue(roll.Same(follow), "A tap on the clay can still follow the moving mark");
        }

        [Test]
        public void CloseUpTheCornersDoNotTakeTapsOnTheShip()
        {
            var center = new Vector2(260, 140);
            var hit = new LabelHit(center);
            hit.Corners(_a, center, 92, LabelSign.Fuel, false, (center, 88));
            Assert.IsNull(hit.Source);
            var corner = center + new Vector2(-92, 92);
            hit = new LabelHit(corner + new Vector2(18, 19));
            hit.Corners(_a, center, 92, LabelSign.Fuel, false, (center, 88));
            Assert.AreSame(_a, hit.Source);
            Assert.AreEqual(corner, hit.Bounds.center);
        }

        [TestCase(8, 0.45, true)]
        [TestCase(8.01f, 0.1, false)]
        [TestCase(0, 0.451, false)]
        public void OnlyAShortTapOnTheSameSignCounts(float travel, double seconds, bool tap)
        {
            var first = Sign(LabelSign.Pe, LabelSign.Timer);
            Assert.AreEqual(tap, first.Accepts(first, travel, seconds));
            Assert.IsFalse(first.Accepts(Sign(LabelSign.Pe), travel, seconds));
            Assert.IsFalse(first.Accepts(Sign(LabelSign.Ap, LabelSign.Timer), travel, seconds));
            Assert.IsFalse(first.Accepts(default, travel, seconds));
        }

        [Test]
        public void ATagCanStandBetweenThePanelsEvenAtTheEdge()
        {
            var sky = new Rect(12, 18, 620, 280);
            var size = new Vector2(118, 124);
            var boxes = new[] { new Rect(12, 18, 236, 280), new Rect(396, 18, 236, 280), new Rect(580, 266, 24, 21) };
            Assert.IsTrue(LabelTaps.Beside(sky, size, boxes, out var at));
            Assert.AreEqual(new Vector2(272, 174), at);
            Assert.IsFalse(LabelTaps.Beside(sky, new Vector2(221, 80), boxes, out _));
        }

        [Test]
        public void ATagUsesAnExactGapOrCoversOnlyTheMissingStripAfterWrapping()
        {
            var sky = new Rect(0, 0, 451, 254);
            var boxes = new[] { new Rect(0, 0, 225, 160), new Rect(0, 220, 225, 34),
                new Rect(225, 0, 226, 254), new Rect(289, 130, 25, 21) };
            Assert.IsTrue(LabelTaps.Beside(sky, new Vector2(221, 60), boxes, out var at));
            Assert.AreEqual(160, at.y);
            Assert.LessOrEqual(at.x + 221, 225);
            // Even wrapped to the narrowest width, the note needs 16 points more than the gap.
            Assert.IsFalse(LabelTaps.Beside(sky, new Vector2(221, 76), boxes, out _));
            Assert.IsTrue(LabelTaps.Beside(sky, new Vector2(118, 76), boxes, out at));
            Assert.AreEqual(new Vector2(107, 144), at, "Of equally clear places, prefer the closest to the sign");
        }

        [Test]
        public void ASignBeatsOnceAndRestsInReducedMotion()
        {
            var reduced = UiMotion.Reduced;
            try
            {
                UiMotion.Reduced = false;
                var peak = new LabelBeat(LabelSign.Pe, LowBeat.Swing / 2);
                Assert.AreEqual(1.28f, peak.Scale(LabelSign.Pe), 0.001f);
                Assert.AreEqual(1, peak.Scale(LabelSign.Ap));
                Assert.IsTrue(new LabelBeat(LabelSign.Pe, LowBeat.Swing).Same(default));
                Assert.IsTrue(new LabelBeat(LabelSign.Pe, 2 * LowBeat.Round).Same(default));
                var flame = new LabelBeat(LabelSign.Flame, LowBeat.Swing / 2);
                Assert.AreEqual(1, flame.AtShip(0), "Ignition is still ahead");
                Assert.AreEqual(1.28f, flame.AtShip(2), 0.001f);
                Assert.AreEqual(1, peak.AtShip(2));
                Assert.AreEqual(1, new LabelBeat(LabelSign.Flame, LowBeat.Swing).AtShip(2));
                UiMotion.Reduced = true;
                Assert.AreEqual(1, new LabelBeat(LabelSign.Flame, LowBeat.Swing / 2).AtShip(2));
                var still = new LabelBeat(LabelSign.Pe, LowBeat.Swing / 2);
                Assert.AreEqual(1, still.Scale(LabelSign.Pe));
                Assert.IsTrue(still.Still);
            }
            finally
            {
                UiMotion.Reduced = reduced;
            }
        }

        [Test]
        public void MovingASignAndItsNoteMakesNoGarbage()
        {
            var sky = new Rect(0, 0, 451, 254);
            var boxes = new[] { new Rect(245, 50, 206, 120), default };
            var size = new Vector2(154, 50);
            var placed = 0;
            Frame(0);
            NoGarbage.InFrames(600, Frame);
            Assert.AreEqual(601, placed);

            void Frame(int i)
            {
                var hit = new LabelHit(default, _a);
                hit.Offer(_a, new Rect(20 + i % 200, 50, 24, 21), LabelSign.Pe, default, false);
                boxes[1] = hit.Bounds;
                if (LabelTaps.Beside(sky, size, boxes, out _))
                {
                    placed++;
                }
            }
        }

        [Test]
        public void EveryLanguageExplainsTheSignsInOrderWithoutReadingTheRunningNumber()
        {
            var text = new Localizer(LanguageSet.Load(Resources.Load<LocalizationSettings>("GameLanguages")));
            var ellipse = new MapEnds(26, 44);
            var round = new MapEnds(26.01, 26.04);
            foreach (var language in text.Languages)
            {
                text.Use(language);
                foreach (var sign in new[] { LabelSign.Pe, LabelSign.Ap })
                {
                    var key = sign == LabelSign.Pe ? "label.lowest" : "label.highest";
                    var heading = text.Get(key + "Heading");
                    Assert.AreEqual((heading, text.Get(key)), Sign(sign).Explain(text, ellipse, false));
                    Assert.AreEqual((text.Get("label.roundHeading"), text.Get("label.round")), Sign(sign).Explain(text, round, false));
                    Assert.AreEqual((heading, text.Get(key) + "\n" + text.Get("label.burn")),
                        Sign(sign, LabelSign.Timer).Explain(text, ellipse, false));
                    Assert.AreEqual((heading, text.Get(key) + "\n" + text.Get("yard.burn")),
                        Sign(sign, LabelSign.Flame).Explain(text, ellipse, true));
                }
                Assert.AreEqual(("", text.Get("label.debris") + "\n" + text.Get("label.burn")),
                    Sign(LabelSign.Magnet, LabelSign.Timer).Explain(text, ellipse, false));
                Assert.AreEqual(("", text.Get("label.burn")), Sign(LabelSign.Timer, map: true).Explain(text, ellipse, false));
                Assert.AreEqual(("", text.Get("label.burn")), Sign(LabelSign.Flame).Explain(text, ellipse, false));
                Assert.AreEqual(("", text.Get("label.depot")), Sign(LabelSign.Fuel).Explain(text, ellipse, false));
                Assert.AreEqual(("", text.Get("label.buyer")), Sign(LabelSign.Coins).Explain(text, ellipse, false));
            }
        }

        private LabelHit Sign(LabelSign first, LabelSign second = default, bool map = false)
        {
            var hit = new LabelHit(default);
            hit.Offer(_a, new Rect(-10, -10, 20, 20), first, second, map);
            return hit;
        }
    }

    public partial class ShipyardTests
    {
        [UnityTest]
        public IEnumerator TheTargetCornersAnswerInBothViews()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            var hud = Object.FindAnyObjectByType<SalvageHud>();
            var map = Field<OrbitMap>(hud, "_map");
            var marks = Field<SpaceMarks>(Field<FlightCamera>(hud, "_flight"), "_marks");
            var tag = _root.Q<PopUp>("orbit-note");
            var view = MeetingView;
            try
            {
                view.Turn(Vector2.up * ((75 - view.Tilt) / ViewHands.DegreesPerPoint));
                yield return ZoomOutToMeeting();
                yield return Within(5, () => Field<bool>(marks, "_visible"));
                foreach (var owner in new[] { _root.Q("tracks"), _root.Q("space") })
                {
                    var hit = new LabelHit(default, owner);
                    map.Offer(ref hit);
                    marks.Offer(ref hit);
                    Assert.AreSame(owner, hit.Source);
                    // At a corner that no label lies on.
                    var (least, most) = (hit.Bounds.min + Vector2.one * 4, hit.Bounds.max - Vector2.one * 4);
                    var corners = new[] { most, least, new Vector2(least.x, most.y), new Vector2(most.x, least.y) };
                    Tap(corners.First(at =>
                    {
                        var found = new LabelHit(at);
                        map.Offer(ref found);
                        marks.Offer(ref found);
                        return found.Source == owner && found.Bounds == hit.Bounds;
                    }));
                    yield return Within(3, () => tag.Shown && tag.resolvedStyle.opacity == 1);
                    Assert.AreEqual(LocalizerHost.Current.Get("label.debris"), tag.Q<RoleText>(className: "words").Words);
                    // The note follows the corners, and the camera may still have been on its way.
                    hit = new LabelHit(default, owner);
                    map.Offer(ref hit);
                    marks.Offer(ref hit);
                    Assert.IsFalse(tag.worldBound.Overlaps(hit.Bounds));
                    tag.Leave(MessageEnd.SentAway, true);
                }
                var flight = World.GetComponentData<OrbitTransfer>(bridge.Selected);
                AdvanceToMeeting(bridge, flight, (flight.UntilArrival - flight.Remaining) / 2);
                var burn = _root.Q("map-burn");
                yield return TestClock.Trip(5, () => bridge.Trip.ToCutoff > 0 && Shown(burn));
                yield return LayoutSettles();
                // Of the second burn, whose clock has to fade first. The hidden label of the first burn still has a flame too.
                OrbitBead flame = null;
                yield return Within(5, () =>
                {
                    flame = _root.Q("orbit-sign-1").Query<OrbitBead>().Where(bead => bead.Sign == LabelSign.Flame).First();
                    return flame != null && Shown(flame);
                });
                var radius = map.ShipRadius;
                Tap(burn.worldBound.center);
                yield return Within(3, () => map.ShipRadius > radius * 1.1f);
                Assert.AreEqual(map.ShipRadius / radius, Field<float>(flame, "_inkScale"), 0.001f);
                Assert.AreEqual(LocalizerHost.Current.Get("yard.burn"), tag.Q<RoleText>(className: "words").Words);
                yield return Within(3, () => map.ShipRadius == radius);
                Assert.AreEqual(1, Field<float>(flame, "_inkScale"));
                Assert.IsTrue(tag.Shown);
            }
            finally
            {
                bridge.RequestPause(false);
            }
        }

        [UnityTest]
        public IEnumerator OrbitNotesUseTheSameTouchAsTheCameraWhilePaused()
        {
            yield return new EnterPlayMode();
            yield return FlyWithOrbit();
            var bridge = FlightBridge;
            yield return PauseOnTheWay(bridge);
            yield return ZoomOutToMeeting();
            var tag = _root.Q<PopUp>("orbit-note");
            var clock = _root.Q<FloatingLabel>("map-clock");
            var row = _root.Q<FloatingLabel>("pe");
            var point = row.worldBound.center;
            var start = MeetingView.Rotation;
            var left = bridge.Trip.UntilMeeting;
            var text = (Localizer)LocalizerHost.Current;
            var language = text.Language;
            try
            {
                Touch(0, point, TouchPhase.Began);
                Touch(0, point + Vector2.right * 7, TouchPhase.Moved);
                var (bead, digits) = (row.Q(className: "bead"), row.Q(className: "whole"));
                var (width, number) = (bead.worldBound.width, digits.worldBound);
                Touch(0, point, TouchPhase.Ended);
                yield return Within(3, () => bead.worldBound.width > width * 1.15f);
                Assert.Less(Vector2.Distance(number.min, digits.worldBound.min) + Vector2.Distance(number.max, digits.worldBound.max), 0.1f,
                    "Only the bead beats");
                yield return Within(3, () => tag.Shown && tag.resolvedStyle.opacity == 1);
                Assert.AreEqual(start, MeetingView.Rotation);
                var heading = tag.Q<Label>(className: "heading");
                var body = tag.Q<RoleText>(className: "words");
                var expected = new LabelHit(point);
                expected.Offer(row, true);
                Assert.AreEqual(expected.Explain(LocalizerHost.Current, bridge.Exposure.Ends, false), (heading.text, body.Words));
                Assert.LessOrEqual(heading.worldBound.yMax, body.worldBound.yMin + 1);
                Assert.IsFalse(tag.worldBound.Overlaps(_root.Q("orbit-panel").worldBound));
                text.Use(text.Set.Find("ja"));
                yield return LayoutSettles();
                Assert.AreEqual(expected.Explain(text, bridge.Exposure.Ends, false), (heading.text, body.Words));
                Assert.IsTrue(tag.Shown);
                Tap(clock.worldBound.center);
                yield return LayoutSettles();
                Assert.IsTrue(tag.Shown);
                Assert.IsFalse(Shown(heading));
                StringAssert.Contains(LocalizerHost.Current.Get("label.burn"), body.Words);
                Assert.AreEqual(1, _root.Query<PopUp>("orbit-note").ToList().Count);
                Assert.IsFalse(_root.ClassListContains(InputInUse.Keys));
                var sign = CheckSpaceClock(_root.Q("space"), clock);
                Tap(sign.worldBound.center);
                yield return LayoutSettles();
                Assert.IsTrue(tag.Shown);
                Assert.IsFalse(tag.worldBound.Overlaps(sign.worldBound));
                expected = new LabelHit(sign.worldBound.center);
                expected.Offer(sign, false);
                Assert.AreEqual(expected.Explain(LocalizerHost.Current, bridge.Exposure.Ends, false).Words, body.Words);
                Drag(point, point + Vector2.right * 42);
                yield return Within(3, () => Quaternion.Angle(start, MeetingView.Rotation) > 1);
                Assert.IsFalse(tag.Shown);
                Touch(0, point, TouchPhase.Began);
                Touch(0, point, TouchPhase.Canceled);
                Assert.IsFalse(tag.Shown);
                Touch(0, point, TouchPhase.Began);
                Touch(1, point + Vector2.right * 40, TouchPhase.Began);
                Touch(1, point + Vector2.right * 70, TouchPhase.Moved);
                Touch(1, point + Vector2.right * 70, TouchPhase.Ended);
                Touch(0, point, TouchPhase.Ended);
                Assert.IsFalse(tag.Shown);
                Tap(point);
                Assert.IsTrue(tag.Shown);
                yield return Within(3, () => tag.resolvedStyle.opacity == 1);
                for (var i = 0; i < 80; i++)
                {
                    tag.Pass(MessageTime.LongestStep);
                }
                Assert.IsFalse(tag.Running);
                Tap(point);
                Assert.IsTrue(tag.Shown);
                Tap(_root.Q("orbit-toggle").worldBound.center);
                yield return Within(3, () => !tag.Running && !Shown(row));
                Assert.AreEqual(left, bridge.Trip.UntilMeeting);
            }
            finally
            {
                text.Use(language);
                bridge.RequestPause(false);
            }
        }
    }
}
