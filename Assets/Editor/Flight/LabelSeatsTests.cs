using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;
using SpaceJunkyard.Presentation.UI.Controls;

namespace SpaceJunkyard.Tests.Flight
{
    public class LabelSeatsTests
    {
        private static readonly Vector2 Center = new(300, 160);
        private static readonly LabelBox Sky = new(Center, Center * 2);
        private readonly LabelSeats _places = new(10);

        [SetUp]
        public void Start()
        {
            _places.Reset();
        }

        [Test]
        public void AClockBesideThePanelKeepsAPieceOfLine()
        {
            var panel = new LabelBox(new Vector2(543, 134), new Vector2(114, 168));
            var clock = At(1, LabelSign.Timer, 139, number: 1001);
            clock.Radius = 9;
            clock.Outward = -Vector2.UnitX;
            var seat = _places.Place(View(new[] { panel }), new[] { clock }, 4, 0)[0];
            Assert.GreaterOrEqual(Vector2.Distance(seat.Bead, seat.LeaderEnd(false)), LabelCircle.Tip + LabelCircle.Line);
            Assert.IsFalse(seat.Box.Overlaps(panel, 6));
        }

        [TestCase(260, 2, false, 24)]
        [TestCase(88, 1, true, 24)]
        [TestCase(725, 2, true, 32)]
        public void ASeparatorTakesLessRoomThanADigit(int value, int places, bool clock, int digits)
        {
            var seat = new LabelSeat
            {
                First = clock ? LabelSign.Timer : LabelSign.Pe, Number = value, Places = places, Scale = 1
            };
            Assert.AreEqual(LabelSeat.BeadWidth(seat.First) + 4 + digits + 3 + 7, seat.Size().X);
        }

        [Test]
        public void AJoinedClockPointsFromTheSameBeadOnEitherSide()
        {
            var seat = new LabelSeat { First = LabelSign.Ap, Second = LabelSign.Timer, Number = 88, Places = 2, Scale = 1 };
            var size = seat.Size();
            seat.Box = new LabelBox(size / 2, size);
            Assert.AreEqual(13, seat.Bead.X, 0.001f);
            seat.Left = true;
            Assert.AreEqual(size.X - 13, seat.Bead.X, 0.001f);
        }

        [TestCase(0.2f)]
        [TestCase(0.3f)]
        [TestCase(1f)]
        public void TheTargetBeadStaysOpaqueWhenItsClockLeavesMidFold(float singleFold)
        {
            var parent = new UnityEngine.UIElements.VisualElement();
            using var label = new FloatingLabel(parent, "flight-face");
            var seat = new LabelSeat
            {
                First = LabelSign.Magnet, Second = LabelSign.Timer, Scale = 1, Number = 85, Places = 2,
                Box = new LabelBox(Center, new Vector2(70, 21)), Opacity = 1, Fold = 0.3f
            };
            label.Follow(seat, ".", true);
            Assert.AreEqual(1, label.First.style.opacity.value);
            seat.Second = LabelSign.None;
            seat.Number = null;
            seat.Fold = singleFold;
            label.Follow(seat, ".", true);
            Assert.AreEqual(LabelSign.Magnet, label.First.Sign);
            Assert.AreEqual(1, label.First.style.opacity.value);
            seat.Fold = 1;
            label.Follow(seat, ".", true);
            Assert.AreEqual(1, label.First.style.opacity.value);
        }

        [Test]
        public void DiagonalLeaderStopsOutsideBothCornerStrokes()
        {
            var seat = new LabelSeat
            {
                First = LabelSign.Magnet, Radius = 14, Scale = 1, Mark = Center,
                Box = new LabelBox(Center + new Vector2(32), new Vector2(21))
            };
            var target = new LabelBox(Center, new Vector2(28));
            Assert.IsFalse(target.Crosses(seat.Bead, seat.LeaderEnd(true), 3.5f));
            Assert.AreEqual(14, Vector2.Distance(seat.LeaderEnd(false), Center), 0.001f);
        }

        [Test]
        public void ALineCrossesABoxWhereverItComesTooClose()
        {
            var ship = new LabelBox(Center, new Vector2(30, 20));
            Assert.IsTrue(ship.Crosses(Center, Center, 1));
            Assert.IsTrue(ship.Crosses(Center - new Vector2(0, 40), Center + new Vector2(0, 40), 1));
            Assert.IsTrue(ship.Crosses(Center + new Vector2(-30, 11), Center + new Vector2(30, 11), 1));
            Assert.IsFalse(ship.Crosses(Center + new Vector2(-30, 12), Center + new Vector2(30, 12), 1));
            Assert.IsFalse(ship.Crosses(Center + new Vector2(-40, 4), Center + new Vector2(0, 20), 1));
            Assert.IsTrue(ship.Crosses(Center + new Vector2(-40, 0), Center + new Vector2(0, 16), 1));
        }

        [Test]
        public void AStationCanCoverAChevronEvenWhenItsCentreIsClear()
        {
            var view = View();
            var mark = Center + new Vector2(18, 0);
            Assert.IsTrue(view.Covers(new Vector3(0, 0, 10), 1, mark, 9));
            Assert.IsFalse(view.Covers(new Vector3(0, 0, 30), 1, mark, 9));
            Assert.IsFalse(view.Covers(new Vector3(0, 0, -1), 1, Center, 9));
        }

        [Test]
        public void EitherBodyHidesOnlyMarksBeyondItsNearSurface()
        {
            var view = View(balls: new[] { (new Vector3(0, 0, 7), 2f), (new Vector3(0, 0, 4), 1f) });
            Assert.IsFalse(view.BehindBody(new Vector3(0, 0, 2)));
            Assert.IsTrue(view.BehindBody(new Vector3(0, 0, 4)));
            Assert.IsTrue(view.BehindBody(new Vector3(2.8f, 0, 10)));
            Assert.IsFalse(view.BehindBody(new Vector3(3.2f, 0, 10)));
        }

        [Test]
        public void TenCandidatesCompeteForFourPlacesInRankOrder()
        {
            var labels = new LabelCandidate[10];
            for (var i = 0; i < labels.Length; i++)
            {
                labels[i] = At(9 - i, LabelSign.Ap, -240 + i * 50);
            }
            var seats = _places.Place(View(), labels, 4, 0);
            Assert.AreEqual(4, seats.Length);
            for (var i = 0; i < seats.Length; i++)
            {
                Assert.AreEqual(i, seats[i].Key);
                for (var j = 0; j < i; j++)
                {
                    Assert.IsFalse(seats[i].Box.Overlaps(seats[j].Box, 6));
                }
            }
        }

        [Test]
        public void OnlyAPanelAndNoPlanetSendsTheClockToTheTarget()
        {
            var labels = new[]
            {
                At(0, LabelSign.Fuel, 100, true), At(1, LabelSign.Timer, -100, number: 125), At(2, LabelSign.Flame, 200, number: 60), At(3, LabelSign.Pe, -200)
            };
            var open = _places.Place(View(), labels, 4, 0).ToArray();
            Assert.AreEqual(4, open.Length);
            var planet = View(balls: new[] { (new Vector3(0, 0, 5), 4.5f) });
            var behind = _places.Place(planet, labels, 4, 0.1);
            Assert.AreEqual(4, behind.Length);
            for (var i = 0; i < 4; i++)
            {
                Assert.IsTrue(planet.BehindBody(labels[i].Point));
                Assert.IsTrue(open[i].Box.Same(behind[i].Box));
                Assert.AreEqual(LabelSign.None, behind[i].Second);
            }
            var covered = _places.Place(View(new[] { new LabelBox(open[1].Mark, new Vector2(40)) }), labels, 4, 0.2);
            Assert.AreEqual(3, covered.Length);
            Assert.AreEqual(LabelSign.Timer, covered[0].Second);
            Assert.AreEqual(125, covered[0].Number);
        }

        [Test]
        public void CrossingThePlanetDoesNotMoveTheSignOrChangeItsScale()
        {
            var target = At(0, LabelSign.Magnet, 30, true);
            target.Point.Z = 20;
            var labels = new[] { target, At(1, LabelSign.Timer, 15, number: 121) };
            var first = _places.Place(View(), labels, 4, 0)[0];
            var planet = View(balls: new[] { (new Vector3(0, 0, 5), 2f) });
            var behind = _places.Place(planet, labels, 4, 0.1)[0];
            Assert.IsNull(_places.Pointer);
            Assert.AreEqual(first.Mark, behind.Mark);
            Assert.AreEqual(first.Scale, behind.Scale);
            Assert.AreEqual(LabelSign.Timer, behind.Second);
            Assert.IsTrue(first.Box.Same(behind.Box));
            Assert.IsTrue(first.Box.Same(_places.Place(View(), labels, 4, 0.2)[0].Box));
        }

        [Test]
        public void ATargetCrossesTheEdgeWithoutPoppingInSizeOrChattering()
        {
            const double frame = 1.0 / 60;
            const float depth = 12;
            var view = View();
            var labels = new[] { At(0, LabelSign.Magnet, 300, true) };
            labels[0].Point.Z = depth;
            var first = _places.Place(view, labels, 4, 0)[0];
            Assert.IsFalse(first.Arrow);
            var time = 10.0;
            labels[0].Point.X = 37;
            var arrow = _places.Place(view, labels, 4, time, frame: (float)frame)[0];
            Assert.IsTrue(arrow.Arrow);
            Assert.That(arrow.Scale, Is.InRange(first.Scale, 1));
            Assert.Less(arrow.Scale, 1);
            Assert.Less(arrow.Scale - first.Scale, 0.05f);
            labels[0].Point.X = 35.9f;
            time += frame;
            Assert.IsTrue(_places.Place(view, labels, 4, time)[0].Arrow, "Inside the return margin");
            labels[0].Point.X = 35;
            time += frame;
            var back = _places.Place(view, labels, 4, time)[0];
            Assert.IsFalse(back.Arrow);
            Assert.Greater(back.Scale, first.Scale);
            Assert.AreEqual(first.Scale, _places.Place(view, labels, 4, time + 1)[0].Scale);
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(120)]
        public void ATargetBeadKeepsItsTravelBudgetOnBothSidesOfTheEdge(int hz)
        {
            const float depth = 12;
            const float start = 32;
            const float outside = 37;
            const float tolerance = 0.01f;
            var frame = 1f / hz;
            var budget = LabelCircle.Travel(frame);
            var view = View();
            var labels = new[] { At(0, LabelSign.Magnet, 300, true) };
            labels[0].Point = new Vector3(start, 0, depth);
            var previous = _places.Place(view, labels, 4, 0)[0];
            var swaps = 0;
            for (var i = 1; i <= 4 * hz; i++)
            {
                var elapsed = i * frame;
                var amount = Math.Clamp(1 - Math.Abs(elapsed - 1), 0, 1);
                labels[0].Point.X = start + (outside - start) * amount;
                var seat = _places.Place(view, labels, 4, elapsed, frame: frame)[0];
                var markMovement = seat.Arrow == previous.Arrow ? Vector2.Distance(seat.Mark, previous.Mark) : 0;
                Assert.LessOrEqual(Vector2.Distance(seat.Bead, previous.Bead), budget + markMovement + tolerance,
                    $"frame {i}: {previous.Arrow} → {seat.Arrow}");
                swaps += seat.Arrow == previous.Arrow ? 0 : 1;
                previous = seat;
            }
            Assert.AreEqual(2, swaps);
            Assert.IsFalse(_places.Moving);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AFlightFaceShrinksUniformlyAroundItsBead(bool reduced)
        {
            var parent = new UnityEngine.UIElements.VisualElement();
            using var label = new FloatingLabel(parent, "flight-face");
            var seat = new LabelSeat
            {
                First = LabelSign.Ap, Scale = 1.15f, Number = 85, Places = 2,
                Box = new LabelBox(Center, new Vector2(70, 21)), Opacity = 1
            };
            var preference = UiMotion.Reduced;
            UiMotion.Reduced = reduced;
            try
            {
                foreach (var left in new[] { false, true })
                {
                    seat.Left = left;
                    foreach (var presence in new[] { 1f, 0.75f, 0.5f, 0.25f, 0f, 0.25f, 0.5f, 0.75f, 1f })
                    {
                        label.PlaceInSpace(seat, presence);
                        var scale = parent.style.scale.value.value;
                        var root = parent.style.transformOrigin.value;
                        var shift = parent.style.translate.value;
                        Assert.AreEqual(scale.x, scale.y);
                        Assert.AreEqual((reduced ? 1 : presence) * seat.Scale, scale.x, 0.001f);
                        Assert.AreEqual(presence, parent.style.opacity.value, 0.001f);
                        Assert.AreEqual(seat.Bead.X, root.x.value + shift.x.value, 0.001f);
                        Assert.AreEqual(seat.Bead.Y, root.y.value + shift.y.value, 0.001f);
                    }
                }
            }
            finally
            {
                UiMotion.Reduced = preference;
            }
        }

        [TestCase(400, 10)]
        [TestCase(250, 10)]
        [TestCase(100, -10)]
        public void EdgeStopsAtPanelAndUsesTheTrueDirectionEvenBehindTheCamera(int x, int depth)
        {
            var panel = new LabelBox(new Vector2(525, 160), new Vector2(150, 320));
            var view = View(new[] { panel });
            var target = At(1, LabelSign.Magnet, x, true);
            target.Point.Z = depth;
            var seats = _places.Place(view, new[] { target, At(2, LabelSign.Timer, 220, number: 8) }, 4, 0);
            var pointer = _places.Pointer.Value;
            Assert.That(pointer.Point.X, Is.InRange(424, 430));
            Assert.AreEqual(Vector2.UnitX, pointer.Direction);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Timer, seats[0].Second);
            Assert.IsFalse(seats[0].Box.Overlaps(panel, 6));
            Assert.IsTrue(Sky.Fits(seats[0].Box));
            Assert.Greater(Vector2.Distance(seats[0].Bead, seats[0].LeaderEnd(false)), LabelCircle.Tip);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AClockStandsAboveItsRingAndComesBackThere(bool letters)
        {
            var labels = Meeting(letters);
            foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY })
            {
                _places.Reset();
                labels[0].Outward = way;
                Above(_places.Place(View(), labels, 4, 0)[0]);
            }

            // Occupy its place above long enough to send it to the side, then clear it again.
            var first = _places.Place(View(), labels, 4, 0)[0];
            var panel = new LabelBox(first.Box.Center, first.Box.Half * 2 + new Vector2(25));
            var aside = first;
            for (var i = 1; i < 120; i++)
            {
                aside = _places.Place(View(new[] { panel }), labels, 4, i / 60.0)[0];
            }
            Assert.IsFalse(aside.Box.Overlaps(panel, LabelCircle.Gap));
            for (var i = 120; i < 240; i++)
            {
                _places.Place(View(), labels, 4, i / 60.0);
            }
            Above(_places.Place(View(), labels, 4, 4)[0]);

            static void Above(LabelSeat seat)
            {
                Assert.AreEqual(seat.Mark.X, seat.Bead.X, 0.06f);
                Assert.Less(seat.Bead.Y, seat.Mark.Y);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void TheLineComesOutOfTheFirstSignOnEverySide(int side)
        {
            const float away = 75;
            const float wide = 90;
            var sides = new[] { Vector2.UnitX, -Vector2.UnitX, -Vector2.UnitY, Vector2.UnitY };
            var target = new[] { At(0, LabelSign.Magnet, 30, true), At(1, LabelSign.Timer, 30, number: 90) };
            foreach (var (labels, first, second) in new[]
            {
                (Meeting(false), LabelSign.Timer, LabelSign.None), (Meeting(true), LabelSign.Ap, LabelSign.Timer), (target, LabelSign.Magnet, LabelSign.Timer),
                (Burn(LabelSign.Pe), LabelSign.Pe, LabelSign.Flame), (Burn(LabelSign.Ap), LabelSign.Ap, LabelSign.Flame)
            })
            {
                _places.Reset();
                var mark = View().Project(labels[0].Point);
                var panels = new LabelBox[3];
                for (int i = 0, count = 0; i < sides.Length; i++)
                {
                    if (i != side)
                    {
                        panels[count++] = new LabelBox(mark + sides[i] * away, new Vector2(wide));
                    }
                }
                var seat = _places.Place(View(panels), labels, 4, 0)[0];
                Assert.AreEqual((first, second), (seat.First, seat.Second));
                Assert.Greater(Vector2.Dot(Vector2.Normalize(seat.Bead - mark), sides[side]), 0.7f, $"{first} and {second}");
                var edge = seat.Left ? seat.Box.Center.X + seat.Box.Half.X : seat.Box.Center.X - seat.Box.Half.X;
                Assert.AreEqual(LabelSeat.BeadWidth(first) / 2 * seat.Scale, Math.Abs(seat.Bead.X - edge), 0.01f, "The first sign is at the end of the label");
                Assert.GreaterOrEqual(Vector2.Distance(seat.Bead, mark), labels[0].Radius + LabelCircle.Tip + LabelCircle.Line);
                Assert.AreEqual(labels[0].Sign == LabelSign.Timer, mark == seat.LeaderEnd(false), "Only a clock at its point ends in the middle of the ring");
                Assert.IsFalse(LabelWayTests.RunsBehindItself(seat));
            }
        }

        // The letters take the place on the circle. The clock or the flame folds out beside them instead of jumping there.
        [TestCase(30, true)]
        [TestCase(60, true)]
        [TestCase(120, true)]
        [TestCase(30, false)]
        [TestCase(60, false)]
        [TestCase(120, false)]
        public void WhenLettersComeOrGoTheRestFoldsOutBesideTheFirstSign(int hz, bool clock)
        {
            var labels = clock ? Meeting(true) : Burn(LabelSign.Ap);
            var apart = labels[1].Point + new Vector3(3, 0, 0);
            var near = labels[1].Point;
            labels[1].Point = apart;
            var before = _places.Place(View(), labels, 4, 0)[0];
            Assert.AreEqual((labels[0].Sign, 1f), (before.First, before.Fold));
            var frame = 1;
            foreach (var (point, first) in new[] { (near, LabelSign.Ap), (apart, labels[0].Sign) })
            {
                labels[1].Point = point;
                var fold = 0f;
                for (var i = 0; i < hz / 2; i++, frame++)
                {
                    var seat = _places.Place(View(), labels, 4, (double)frame / hz, frame: 1f / hz)[0];
                    Assert.AreEqual(first, seat.First);
                    Assert.Less(Vector2.Distance(before.Bead, seat.Bead), 0.01f, "The first sign stays");
                    if (i == 0)
                    {
                        Assert.Zero(seat.Fold);
                        Assert.IsTrue(_places.Moving);
                    }
                    Assert.GreaterOrEqual(seat.Fold, fold);
                    fold = seat.Fold;
                }
                Assert.AreEqual(1, fold);
                Assert.IsFalse(_places.Moving);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void LettersThatTrembleAtTheEdgeOfTheirRoomChangeTheLabelOnce(bool clock)
        {
            var labels = clock ? Meeting(true) : Burn(LabelSign.Ap);
            var at = labels[1].Point;
            var changes = 0;
            var last = labels[0].Sign;
            for (var i = 0; i < 120; i++)
            {
                labels[1].Point = at + new Vector3(i % 2 == 0 ? 1.1f : 0.9f, 0, 0);
                var first = _places.Place(View(), labels, 4, i / 60.0)[0].First;
                changes += first == last ? 0 : 1;
                last = first;
            }
            Assert.AreEqual(1, changes);

            // A new subject knows nothing of it.
            _places.Reset();
            labels[1].Point = at + new Vector3(1.1f, 0, 0);
            Assert.AreEqual(labels[0].Sign, _places.Place(View(), labels, 4, 3)[0].First);
        }

        private static LabelCandidate[] Burn(LabelSign letters)
        {
            var flame = At(2, LabelSign.Flame, 30, number: 90);
            flame.Radius = 12;
            return new[] { flame, At(3, letters, 30) };
        }

        private static LabelCandidate[] Meeting(bool letters)
        {
            var clock = At(1, LabelSign.Timer, 30, number: 90);
            clock.Radius = MeetingRing.Edge;
            return letters ? new[] { clock, At(2, LabelSign.Ap, 30) } : new[] { clock };
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MeetingTakesTheNearbyLettersUntilInsideTheCorners(bool low)
        {
            var letters = low ? LabelSign.Pe : LabelSign.Ap;
            var labels = new[]
            {
                At(0, LabelSign.Fuel, -100, true), At(1, LabelSign.Timer, 30, number: 90),
                At(2, letters, 39, number: 1440)
            };
            var seats = _places.Place(View(), labels, 4, 0);
            Assert.AreEqual(2, seats.Length);
            Assert.AreEqual(letters, seats[1].First);
            Assert.AreEqual(LabelSign.Timer, seats[1].Second);
            Assert.AreEqual(90, seats[1].Number);
            labels[0] = At(0, LabelSign.Fuel, 42, true);
            seats = _places.Place(View(), labels, 4, 0.1);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Fuel, seats[0].First);
            Assert.AreEqual(LabelSign.Timer, seats[0].Second);
            Assert.AreEqual(90, seats[0].Number);
            labels[2] = At(2, letters, 75);
            Assert.AreEqual(2, _places.Place(View(), labels, 4, 0.2).Length);
        }

        [Test]
        public void AClockKeepsItsColumnsAcrossACarryWhenJoiningAndLeavingTheTarget()
        {
            var labels = new[] { At(0, LabelSign.Magnet, -120, true), At(1, LabelSign.Timer, 30, number: 60000) };
            var clock = _places.Place(View(), labels, 4, 0)[1];
            Assert.AreEqual(4, clock.Places);
            labels[1].Places = clock.Places;
            labels[1].Number = 59999;
            labels[0].Point.X = labels[1].Point.X;
            var joined = _places.Place(View(), labels, 4, 0.1)[0];
            Assert.AreEqual(4, joined.Places);
            Assert.AreEqual(LabelNumber.Seconds, joined.Kind);
            Assert.AreEqual(clock.Size().X + LabelSeat.BeadWidth(LabelSign.Magnet) + 1, joined.Size().X);
            labels[0] = At(0, LabelSign.Magnet, -120, true);
            labels[1].Places = joined.Places;
            Assert.AreEqual(clock.Size(), _places.Place(View(), labels, 4, 0.2)[1].Size());
        }

        [Test]
        public void IgnitionTakesNearbyLettersAndKeepsItsOwnTime()
        {
            var labels = new[] { At(0, LabelSign.Flame, 100, number: 12), At(1, LabelSign.Pe, 99, number: 264) };
            var seats = _places.Place(View(), labels, 4, 0);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Pe, seats[0].First);
            Assert.AreEqual(LabelSign.Flame, seats[0].Second);
            Assert.AreEqual(12, seats[0].Number);
        }

        [Test]
        public void MarksScaleWithDepthButStayLegible()
        {
            var labels = new[] { At(0, LabelSign.Flame, -10), At(1, LabelSign.Ap, 200) };
            labels[0].Point.Z = 1;
            labels[1].Point.Z = 40;
            var seats = _places.Place(View(), labels, 4, 0);
            Assert.AreEqual(16, seats[0].Scale * 13, 0.001);
            Assert.AreEqual(11, seats[1].Scale * 13, 0.001);
        }

        [TestCase(LabelSign.Fuel)]
        [TestCase(LabelSign.Magnet)]
        [TestCase(LabelSign.Coins)]
        public void TheTargetTurnsAwayFromThePlanetEvenWhenCarryingTheClock(int sign)
        {
            var target = At(0, (LabelSign)sign, 0, true);
            target.Outward = Vector2.UnitY;
            var labels = new[] { target, At(1, LabelSign.Timer, 0, number: 725) };
            var seat = _places.Place(View(), labels, 4, 0)[0];
            Assert.AreEqual(LabelSign.Timer, seat.Second);
            Assert.AreEqual(Center.X, seat.Bead.X);
            Assert.Greater(seat.Box.Center.Y, Center.Y);
        }

        [TestCase(24.6f, 104.76f)]
        [TestCase(28.8f, 104.09f)]
        [TestCase(35.1f, 103.16f)]
        public void AMeetingAtPeKeepsItsReservedMinuteColumnBetweenPanels(float x, float y)
        {
            var sky = new LabelBox(new Vector2(225.5f, 127), new Vector2(451, 254));
            var panels = CompactPanels();
            var ship = new LabelBox(sky.Center, new Vector2(20));
            var view = new LabelView(sky, sky.Center, 100, 125, panels.AsSpan(0, 4), new[] { ship }, default);
            var target = At(0, LabelSign.Fuel, 0, true);
            target.Point = new Vector3(new Vector2(211, 112) - sky.Center, 100);
            target.Radius = 14 * view.Scale(100);
            target.Outward = -Vector2.UnitX;
            var clock = At(1, LabelSign.Timer, 0, number: 221);
            clock.Point = new Vector3(new Vector2(x, y) - sky.Center, 100);
            clock.Places = 2;
            clock.Radius = 10;
            var pe = At(3, LabelSign.Pe, 0);
            pe.Point = clock.Point;
            pe.Radius = 2;
            var seats = _places.Place(view, new[] { target, clock, pe }, 4, 0);
            Assert.AreEqual(2, seats.Length);
            Assert.AreEqual(LabelSign.Pe, seats[1].First);
            Assert.AreEqual(LabelSign.Timer, seats[1].Second);
            Assert.AreEqual(2, seats[1].Places);
            Assert.IsTrue(view.Clear(seats[1].Box, 6));
            Assert.IsFalse(seats[0].Box.Overlaps(seats[1].Box, 6));
        }

        [Test]
        public void TheTargetLeavesBothDirectionMarksClear()
        {
            var labels = new[] { At(0, LabelSign.Coins, 0, true) };
            labels[0].Outward = -Vector2.UnitY;
            var first = Center - new Vector2(0, 32);
            var second = Center - new Vector2(0, 64);
            var seat = _places.Place(View(), labels, 4, 0, (first, second))[0];
            Assert.IsFalse(seat.Box.Overlaps(new LabelBox(first, new Vector2(18))));
            Assert.IsFalse(seat.Box.Overlaps(new LabelBox(second, new Vector2(18))));
            Assert.Greater(Vector2.Distance(seat.Bead, seat.LeaderEnd(true)), LabelCircle.Tip);
        }

        [Test]
        public void APanelAgainstTheShipLetsThePointerSlideAlongItsEdgeWithTheClock()
        {
            var panel = new LabelBox(new Vector2(464, 160), new Vector2(272, 160));
            var ship = new LabelBox(Center, new Vector2(22));
            var view = View(new[] { panel }, new[] { ship });
            var target = At(0, LabelSign.Magnet, 400, true);
            var seats = _places.Place(view, new[] { target, At(1, LabelSign.Timer, 330, number: 61) }, 4, 0);
            Assert.IsTrue(_places.Pointer.HasValue);
            var pointer = _places.Pointer.Value;
            Assert.IsTrue(view.Clear(new LabelBox(pointer.Point, new Vector2(LabelPointer.Radius * 2)), 6));
            Assert.Greater(pointer.Direction.X, 0);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Timer, seats[0].Second);
            Assert.IsTrue(view.Clear(seats[0].Box, 6));
        }

        [Test]
        public void AnArrowBeyondACoveredTargetPointsBackTowardsIt()
        {
            var sky = new LabelBox(new Vector2(225.5f, 127), new Vector2(451, 254));
            var panel = new LabelBox(new Vector2(138, 32), new Vector2(152, 48));
            var view = new LabelView(sky, sky.Center, 100, 100, new[] { panel }, default, default);
            var target = At(0, LabelSign.Magnet, 0, true);
            target.Point = new Vector3(new Vector2(66, 30) - sky.Center, 100);
            _places.Place(view, new[] { target }, 4, 0);
            var pointer = _places.Pointer.Value;
            Assert.Less(pointer.Point.X, 66);
            Assert.AreEqual(Vector2.Normalize(view.Project(target.Point) - pointer.Point), pointer.Direction);
        }

        [Test]
        public void AnApsisInAGapBetweenPanelsNeedsAVisibleLeader()
        {
            var panels = new[]
            {
                new LabelBox(Center - new Vector2(32, 0), new Vector2(48, 320)),
                new LabelBox(Center + new Vector2(32, 0), new Vector2(48, 320))
            };
            var labels = new[] { At(0, LabelSign.Pe, 0, number: 260), At(1, LabelSign.Ap, 160) };
            Assert.AreEqual(2, _places.Place(View(), labels, 4, 0).Length);
            var view = View(panels);
            Assert.IsTrue(view.Visible(labels[0].Point, out _));
            var seats = _places.Place(view, labels, 4, 1);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Ap, seats[0].First);
            Assert.AreEqual(2, _places.Place(View(), labels, 4, 2).Length);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AMapCoveringTheProjectedTargetKeepsThePointerAndClockOnACompactPhone(bool fleet)
        {
            var sky = new LabelBox(new Vector2(225.5f, 127), new Vector2(451, 254));
            var panels = CompactPanels();
            var ship = new LabelBox(sky.Center, new Vector2(12));
            var target = At(0, LabelSign.Magnet, 0, true);
            target.Point = fleet ? new Vector3(65, 72, 164) : new Vector3(27, -4, 164);
            var planet = target.Point * 0.7f;
            var view = new LabelView(sky, sky.Center, 220, 120, panels.AsSpan(0, fleet ? 5 : 4),
                new[] { ship }, new[] { (planet, 10f) });
            var clock = At(1, LabelSign.Timer, 0, number: 1001);
            clock.Point = target.Point;
            var seats = _places.Place(view, new[] { target, clock }, 4, 0);
            Assert.IsTrue(_places.Pointer.HasValue);
            var pointer = _places.Pointer.Value;
            Assert.IsTrue(view.Clear(new LabelBox(pointer.Point, new Vector2(2 * LabelPointer.Radius)), 6));
            Assert.AreEqual(Vector2.Normalize(view.Project(target.Point) - pointer.Point), pointer.Direction);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Magnet, seats[0].First);
            Assert.AreEqual(LabelSign.Timer, seats[0].Second);
            Assert.IsTrue(view.Clear(seats[0].Box, 6));
        }

        [Test]
        public void AClockBelowTheShipPanelCanStandBesideIt()
        {
            var sky = new LabelBox(new Vector2(246, 138.5f), new Vector2(492, 277));
            var panel = new LabelBox(new Vector2(111, 209), new Vector2(206, 120));
            var view = new LabelView(sky, sky.Center, 240, 48, new[] { panel }, default, default);
            var target = At(0, LabelSign.Magnet, 0, true);
            target.Point = new Vector3(-4.33f, 5.25f, 9.29f);
            target.Radius *= view.Scale(target.Point.Z);
            var seats = _places.Place(view, new[] { target, At(1, LabelSign.Timer, -400, number: 689) }, 4, 0);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Magnet, seats[0].First);
            Assert.AreEqual(LabelSign.Timer, seats[0].Second);
            Assert.IsTrue(view.Clear(seats[0].Box, 6));
            Assert.Greater(seats[0].Box.Center.X, panel.Center.X + panel.Half.X);
        }

        [Test]
        public void AClockSqueezedAboveTheMapFindsTheGapNextToIt()
        {
            var sky = new LabelBox(new Vector2(246, 138.5f), new Vector2(492, 277));
            var panels = new[]
            {
                new LabelBox(new Vector2(84, 31), new Vector2(152, 48)),
                new LabelBox(new Vector2(111, 209), new Vector2(206, 120)),
                new LabelBox(new Vector2(379, 31), new Vector2(206, 48)),
                new LabelBox(new Vector2(381, 122), new Vector2(206, 120))
            };
            var ship = new LabelBox(sky.Center, new Vector2(22));
            var view = new LabelView(sky, sky.Center, 240, 29, panels, new[] { ship }, default);
            var target = At(0, LabelSign.Fuel, 0, true);
            target.Point = new Vector3(-5.44f, 0.12f, 33.96f);
            target.Outward = new Vector2(-320, -150);
            target.Radius = 12;
            var clock = At(1, LabelSign.Timer, 0, number: 323);
            clock.Point = new Vector3(25.77f, -23.02f, 40.17f);
            clock.Radius = 9;
            var ap = clock;
            ap.Key = 2;
            ap.Sign = LabelSign.Ap;
            ap.Number = null;
            ap.Radius = 2;
            var seats = _places.Place(view, new[] { target, clock, ap }, 4, 0);
            Assert.AreEqual(2, seats.Length);
            Assert.AreEqual(LabelSign.Timer, seats[1].Second);
            Assert.IsTrue(view.Clear(seats[1].Box, 6));
            Assert.IsFalse(seats[0].Box.Overlaps(seats[1].Box, 6));
        }

        [Test]
        public void AGapOfFortyTwoPointsKeepsTheTargetWhenItsClockCannotFit()
        {
            var panels = new[]
            {
                new LabelBox(new Vector2(139.5f, 160), new Vector2(279, 320)),
                new LabelBox(new Vector2(460.5f, 160), new Vector2(279, 320))
            };
            var labels = new[] { At(0, LabelSign.Magnet, 0, true), At(1, LabelSign.Timer, 400, number: 125) };
            var pair = _places.Place(View(), labels, 4, 0)[0];
            Assert.AreEqual(81, pair.Size().X);
            var gap = View(panels);
            var seats = _places.Place(gap, labels, 4, 1);
            Assert.AreEqual(1, seats.Length);
            Assert.AreEqual(LabelSign.Magnet, seats[0].First);
            Assert.AreEqual(LabelSign.None, seats[0].Second);
            Assert.IsNull(seats[0].Number);
            Assert.AreEqual(0, seats[0].Places);
            Assert.AreEqual(21, seats[0].Size().X);
            for (var i = 1; i < 90; i++)
            {
                seats = _places.Place(gap, labels, 4, 1 + i / 60.0);
            }
            Assert.IsTrue(gap.Clear(seats[0].Box, LabelSeats.Gap));
            Assert.AreEqual(LabelSign.Timer, _places.Place(View(), labels, 4, 3)[0].Second);
        }

        [Test]
        public void NoRoomLeavesNoSeatAndNoStalePointer()
        {
            var labels = new[] { At(0, LabelSign.Magnet, 400, true) };
            Assert.AreEqual(1, _places.Place(View(), labels, 4, 0).Length);
            Assert.AreEqual(0, _places.Place(View(new[] { Sky }), labels, 4, 1).Length);
            Assert.IsNull(_places.Pointer);
        }

        [Test]
        public void MovingLabelsAllocateNothingInSixHundredFrames()
        {
            var labels = new[]
            {
                At(0, LabelSign.Magnet, 0, true), At(1, LabelSign.Timer, 50, number: 600),
                At(2, LabelSign.Ap, 50), At(3, LabelSign.Pe, -150)
            };
            _places.Place(View(), labels, 4, 0);
            NoGarbage.InFrames(600, i =>
            {
                labels[0].Point.X = (i - 300) / 8f;
                labels[1].Number = 600 - i;
                _places.Place(View(), labels, 4, i / 60.0);
            });
        }

        private static LabelBox[] CompactPanels()
        {
            return new[]
            {
                new LabelBox(new Vector2(138, 32), new Vector2(152, 48)),
                new LabelBox(new Vector2(419, 32), new Vector2(48)),
                new LabelBox(new Vector2(111, 199), new Vector2(206, 94)),
                new LabelBox(new Vector2(340, 122), new Vector2(206, 120)),
                new LabelBox(new Vector2(340, 222), new Vector2(206, 48))
            };
        }

        private static LabelView View(LabelBox[] panels = null, LabelBox[] protect = null,
            (Vector3, float)[] balls = null)
        {
            return new LabelView(Sky, Center, 100, 10, panels, protect, balls);
        }

        private static LabelCandidate At(int key, LabelSign sign, int x, bool pointer = false, int? number = null)
        {
            return new LabelCandidate
            {
                Key = key, Rank = key, Point = new Vector3(x / 10f, 0, 10), Sign = sign,
                Outward = Vector2.UnitX, Radius = pointer ? 14 : 4, MayPoint = pointer, Number = number
            };
        }
    }
}
