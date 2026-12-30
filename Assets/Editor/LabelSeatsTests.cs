using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation;

namespace SpaceJunkyard.Tests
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
        public void AClockBesideThePanelKeepsItsBeadCloseToTheRing()
        {
            var panel = new LabelBox(new Vector2(543, 134), new Vector2(114, 168));
            var clock = At(1, LabelSign.Timer, 139, number: 1001);
            clock.Radius = 9;
            clock.Outward = -Vector2.UnitX;
            var seat = _places.Place(View(new[] { panel }), new[] { clock }, 4, 0)[0];
            Assert.Less(Vector2.Distance(seat.Bead, seat.Mark), 39);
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
        public void AJoinedClockPointsFromTheNearerBeadAtEveryDepth()
        {
            foreach (var scale in new[] { 11f / 13, 1, 16f / 13 })
            {
                var seat = new LabelSeat
                {
                    First = LabelSign.Ap, Second = LabelSign.Timer, Number = 88, Places = 2, Scale = scale
                };
                var size = seat.Size();
                seat.Box = new LabelBox(size / 2, size);
                seat.Mark = new Vector2(38, -40) * scale;
                Assert.AreEqual(37.5f * scale, seat.Bead.X, 0.001f);
                seat.Mark = new Vector2(13, -40) * scale;
                Assert.AreEqual(13 * scale, seat.Bead.X, 0.001f);
                seat.Mark = new Vector2(26, -40) * scale;
                Assert.AreEqual(15.5f * scale, seat.Bead.X, 0.001f);
                seat.Mark = new Vector2(-20, 10) * scale;
                Assert.AreEqual(10.5f * scale, seat.Bead.X, 0.001f);
            }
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
        public void APlanetCrossingCanReverseAndComesToRest()
        {
            var reveal = new MarkReveal();
            Assert.IsFalse(reveal.Moving);
            reveal.Show(true, 1);
            Assert.AreEqual(0, reveal.Full);
            Assert.IsFalse(reveal.Moving);
            reveal.Show(false, 2);
            Assert.IsTrue(reveal.Moving);
            reveal.Show(false, 2.1);
            Assert.AreEqual(0.5f, reveal.Full, 0.001f);
            reveal.Show(true, 2.1);
            Assert.AreEqual(0.5f, reveal.Full, 0.001f);
            reveal.Show(true, 2.31);
            Assert.AreEqual(0, reveal.Full);
            reveal.Show(false, 3);
            reveal.Show(false, 3.21);
            Assert.AreEqual(1, reveal.Full);
            Assert.IsFalse(reveal.Moving);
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
            var first = seats[0].Box.Center - seats[0].BeadOffset(seats[0].Box.Half);
            var last = first + new Vector2(22, 0);
            var nearest = Vector2.DistanceSquared(first, pointer.Point) <= Vector2.DistanceSquared(last, pointer.Point)
                ? first : last;
            Assert.AreEqual(nearest, seats[0].Bead);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheClockIsAPinThatStandsOnItsPoint(bool letters)
        {
            var labels = letters
                ? new[] { At(1, LabelSign.Timer, 30, number: 90), At(2, LabelSign.Ap, 30) }
                : new[] { At(1, LabelSign.Timer, 30, number: 90) };
            labels[0].Radius = MeetingRing.Edge;
            foreach (var way in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY })
            {
                _places.Reset();
                labels[0].Outward = way;
                Upright(_places.Place(View(), labels, 4, 0)[0]);
            }

            // Without room above it goes to another side, and its line still ends in the middle. Later it comes back.
            var panel = new LabelBox(new Vector2(330, 120), new Vector2(200, 30));
            var aside = _places.Place(View(new[] { panel }), labels, 4, 2)[0];
            Assert.Greater(aside.Bead.Y, 135);
            Assert.AreEqual(aside.Mark, aside.LeaderEnd(false));
            Assert.AreEqual(3, _places.PinCheckAt);
            Assert.Greater(_places.Place(View(), labels, 4, 2.5)[0].Bead.Y, 130, "Not at once");
            Assert.AreEqual(3, _places.PinCheckAt, "Asks once more when the side has been held");
            _places.Place(View(new[] { panel }), labels, 4, 3.2);
            Assert.AreEqual(double.PositiveInfinity, _places.PinCheckAt, "Blocked for good it rests");
            _places.Place(View(), labels, 4, 3.5);
            Upright(_places.Place(View(), labels, 4, 4)[0]);

            void Upright(LabelSeat seat)
            {
                Assert.AreEqual(letters ? LabelSign.Ap : LabelSign.Timer, seat.First);
                Assert.AreEqual(seat.Mark.X, seat.Box.Center.X - seat.Box.Half.X + seat.TailStart * seat.Scale, 0.01f, "The clock itself is its head");
                Assert.AreEqual(seat.Mark.X, seat.Bead.X, 0.01f);
                Assert.That(seat.Mark.Y - seat.Bead.Y, Is.InRange(30, 40));
                Assert.AreEqual(seat.Mark, seat.LeaderEnd(false));
            }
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
            labels[2] = At(2, letters, 55);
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

        [Test]
        public void SideHoldsForARealSecondAcrossReorderingAndGivesWayToTheShip()
        {
            var labels = new[] { At(1, LabelSign.Pe, 0), At(2, LabelSign.Ap, 200) };
            labels[0].Radius = 14;
            var seat = _places.Place(View(), labels, 4, 0)[0];
            Assert.Greater(seat.Box.Center.X, Center.X);
            labels[0].Outward = -Vector2.UnitX;
            Array.Reverse(labels);
            var held = _places.Place(View(), labels, 4, 0.99)[0];
            Assert.AreEqual(seat.Box.Center, held.Box.Center);
            var switched = _places.Place(View(), labels, 4, 1.01)[0];
            Assert.IsTrue(_places.Gliding);
            Assert.AreEqual(held.Box.Center, switched.Box.Center);
            var moved = _places.Place(View(), labels, 4, 1.12)[0];
            Assert.Less(moved.Box.Center.X, Center.X);
            var ship = new LabelBox(Center - new Vector2(60, 0), new Vector2(120, 300));
            var safe = _places.Place(View(protect: new[] { ship }), labels, 4, 1.13)[0];
            Assert.IsFalse(ship.Overlaps(safe.Box, 6));
            Assert.Greater(safe.Box.Center.X, Center.X);
            _places.Place(View(protect: new[] { ship }), labels, 4, 1.5);
            Assert.IsFalse(_places.Gliding);
        }

        [TestCase(LabelSign.Fuel)]
        [TestCase(LabelSign.Magnet)]
        [TestCase(LabelSign.Coins)]
        public void TheTargetStandsAboveEvenWhenCarryingTheClock(int sign)
        {
            var target = At(0, (LabelSign)sign, 0, true);
            target.Outward = Vector2.UnitY;
            var labels = new[] { target, At(1, LabelSign.Timer, 0, number: 725) };
            var seat = _places.Place(View(), labels, 4, 0)[0];
            Assert.AreEqual(LabelSign.Timer, seat.Second);
            Assert.AreEqual(Center.X, seat.Bead.X);
            Assert.Less(seat.Box.Center.Y, Center.Y);
        }

        [Test]
        public void TheTargetReturnsAfterOneUnbrokenSecondOfSpaceAbove()
        {
            var labels = new[] { At(0, LabelSign.Magnet, 0, true) };
            var ship = new[] { new LabelBox(Center - new Vector2(0, 32), new Vector2(16)) };
            var side = _places.Place(View(protect: ship), labels, 4, 0)[0].Box.Center;
            Assert.AreEqual(Center.Y, side.Y);
            Assert.AreEqual(side, _places.Place(View(), labels, 4, 2)[0].Box.Center);
            Assert.AreEqual(3, _places.RecheckAt);
            Assert.AreEqual(side, _places.Place(View(ship), labels, 4, 2.9)[0].Box.Center);
            Assert.AreEqual(double.PositiveInfinity, _places.RecheckAt);
            Assert.AreEqual(side, _places.Place(View(), labels, 4, 3)[0].Box.Center);
            Assert.AreEqual(side, _places.Place(View(), labels, 4, 3.99)[0].Box.Center);
            Assert.AreEqual(side, _places.Place(View(), labels, 4, 4)[0].Box.Center);
            Assert.IsTrue(_places.Gliding);
            var midway = _places.Place(View(), labels, 4, 4.1)[0].Box.Center;
            Assert.Less(midway.Y, Center.Y);
            Assert.AreNotEqual(Center.X, midway.X);
            var above = _places.Place(View(), labels, 4, 4.21)[0];
            Assert.AreEqual(Center.X, above.Bead.X);
            Assert.Less(above.Bead.Y, Center.Y);
            Assert.IsFalse(_places.Gliding);
            Assert.AreEqual(double.PositiveInfinity, _places.RecheckAt);
        }

        [Test]
        public void LosingTheFallbackDoesNotLetTheTargetReturnAboveEarly()
        {
            var labels = StartBlocked(Vector2.UnitX, out _);
            _places.Place(View(), labels, 4, 1);
            var panel = new[] { new LabelBox(Center + new Vector2(45, 0), new Vector2(52, 18)) };
            for (var i = 1; i < 60; i++)
            {
                var seat = _places.Place(View(panel), labels, 4, 1 + i / 60.0)[0];
                Assert.IsFalse(seat.Box.Overlaps(panel[0], 6));
                Assert.IsFalse(seat.Bead.Y < Center.Y && Math.Abs(seat.Bead.X - Center.X) < 1);
                Assert.AreEqual(2, _places.RecheckAt);
            }
        }

        [Test]
        public void AGapAboveBetweenPanelsDoesNotShortenTheHold()
        {
            var labels = StartBlocked(Vector2.UnitX, out _);
            var gap = new[]
            {
                new LabelBox(Center + new Vector2(130, 0), new Vector2(212, 320)),
                new LabelBox(Center - new Vector2(130, 0), new Vector2(212, 320)),
                new LabelBox(Center + new Vector2(0, 85), new Vector2(52, 136))
            };
            for (var i = 0; i < 60; i++)
            {
                var seat = _places.Place(View(gap), labels, 4, 1 + i / 60.0)[0];
                Assert.GreaterOrEqual(Math.Abs(seat.Bead.X - Center.X), 1);
                Assert.AreEqual(2, _places.RecheckAt);
            }
        }

        [Test]
        public void ReturningFromBelowGoesAroundTheTarget()
        {
            var labels = StartBlocked(Vector2.UnitY, out var last);
            _places.Place(View(), labels, 4, 1);
            for (var i = 0; i <= 13; i++)
            {
                var seat = _places.Place(View(), labels, 4, 2 + i / 60.0)[0];
                Assert.Less(Vector2.Distance(last.Bead, seat.Bead), 30);
                var outside = Vector2.Max(Vector2.Zero, Vector2.Abs(seat.Box.Center - Center) - seat.Box.Half);
                Assert.GreaterOrEqual(outside.Length(), 20);
                last = seat;
            }
            Assert.AreEqual(Center.X, last.Bead.X);
            Assert.Less(last.Bead.Y, Center.Y);
            Assert.IsFalse(_places.Gliding);
        }

        [Test]
        public void AClockJoiningAtTheRightEdgeCannotPushTheBeadAcrossTheScreen()
        {
            var target = At(0, LabelSign.Magnet, 287, true);
            var clock = At(1, LabelSign.Timer, 287, number: 725);
            var first = _places.Place(View(), new[] { target }, 4, 0)[0].Bead;
            var seat = _places.Place(View(), new[] { target, clock }, 4, 1.0 / 60)[0];
            Assert.AreEqual(LabelSign.Timer, seat.Second);
            Assert.IsTrue(Sky.Fits(seat.Box));
            Assert.Greater(Vector2.Distance(first, seat.Box.Center - seat.BeadOffset(seat.Box.Half)), 30);
            Assert.AreEqual(0, _places.TargetOpacity);
        }

        [TestCase(5)]
        [TestCase(10)]
        [TestCase(12)]
        public void APanelClosingOffTheNewSeatCannotMakeTheSignJumpBack(int closeAfter)
        {
            var labels = StartBlocked(Vector2.UnitY, out _);
            var walls = SideWalls();
            _places.Place(View(walls), labels, 4, 1);
            var top = new LabelBox(Center - new Vector2(0, 60), new Vector2(100, 80));
            var blocked = new[] { walls[0], walls[1], top };
            var last = _places.Place(View(walls), labels, 4, 2)[0].Bead;
            var moved = -1;
            var opacity = 1f;
            for (var i = 1; i < 75; i++)
            {
                var close = moved >= 0 && i - moved >= closeAfter;
                var view = View(close ? blocked : walls);
                var seat = _places.Place(view, labels, 4, 2 + i / 60.0)[0];
                Assert.IsTrue(view.Clear(seat.Box, 6));
                if (seat.Bead.Y < Center.Y && moved < 0)
                {
                    moved = i;
                }
                if (opacity > 0 && _places.TargetOpacity > 0)
                {
                    Assert.Less(Vector2.Distance(last, seat.Bead), 30, $"Frame {i}");
                }
                last = seat.Bead;
                opacity = _places.TargetOpacity;
                if (close && closeAfter <= 10 && i - moved >= 11)
                {
                    Assert.AreEqual(1, opacity, "A forced move restarted the fade");
                }
            }
            Assert.Greater(moved, 0);
            Assert.Greater(last.Y, Center.Y);
            Assert.AreEqual(1, opacity);
            Assert.IsFalse(_places.Gliding);
        }

        [Test]
        public void AClockJoiningDuringTheFadeLeavesTheFirstBeadInPlace()
        {
            var labels = StartBlocked(Vector2.UnitY, out _);
            var walls = SideWalls();
            _places.Place(View(walls), labels, 4, 1);
            for (var i = 0; i < 60; i++)
            {
                var now = 2 + i / 60.0;
                var old = _places.Place(View(walls), labels, 4, now)[0];
                if (_places.TargetOpacity >= 1)
                {
                    continue;
                }
                var pair = new[] { labels[0], At(1, LabelSign.Timer, 0, number: 725) };
                var joined = _places.Place(View(), pair, 4, now + 1.0 / 60)[0];
                Assert.AreEqual(LabelSign.Timer, joined.Second);
                Assert.Greater(_places.TargetOpacity, 0);
                Assert.AreEqual(old.Bead, joined.Box.Center - joined.BeadOffset(joined.Box.Half));
                return;
            }
            Assert.Fail("The blocked return never faded");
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
        public void ABlockedReturnFadesOnceAndMovesOnlyWhileInvisible()
        {
            var labels = StartBlocked(Vector2.UnitY, out _);
            var walls = SideWalls();
            _places.Place(View(walls), labels, 4, 1);
            var old = _places.Place(View(walls), labels, 4, 2)[0].Bead;
            var outAt = -1;
            var moved = false;
            var back = false;
            for (var i = 1; i <= 90; i++)
            {
                var seat = _places.Place(View(walls), labels, 4, 2 + i / 60.0)[0];
                var opacity = _places.TargetOpacity;
                if (seat.Bead.Y > Center.Y && opacity < 1)
                {
                    Assert.AreEqual(old, seat.Bead);
                    Assert.IsFalse(moved);
                    outAt = outAt < 0 ? i : outAt;
                }
                if (seat.Bead.Y < Center.Y && !moved)
                {
                    Assert.Greater(outAt, 0);
                    Assert.AreEqual(0, opacity);
                    moved = true;
                }
                if (moved && opacity > 0 && opacity < 1)
                {
                    back = true;
                }
                if (outAt > 0 && i - outAt >= 18)
                {
                    Assert.AreEqual(1, opacity);
                    Assert.Less(seat.Bead.Y, Center.Y);
                }
                old = seat.Bead;
            }
            Assert.IsTrue(back);
            Assert.IsFalse(_places.Gliding);
        }

        [Test]
        public void TheTargetSlidesAsideAsTheShipPasses()
        {
            var labels = new[] { At(0, LabelSign.Coins, 0, true) };
            var ship = new LabelBox[1];
            var last = _places.Place(View(), labels, 4, 0)[0];
            for (var i = 0; i <= 240; i++)
            {
                ship[0] = new LabelBox(Center + new Vector2(60 - i, -32), new Vector2(16));
                var seat = _places.Place(View(protect: ship), labels, 4, i / 60.0)[0];
                Assert.IsFalse(seat.Box.Overlaps(ship[0], 6));
                if (_places.TargetOpacity > 0)
                {
                    Assert.Less(Vector2.Distance(last.Bead, seat.Bead), 30, $"Frame {i}");
                }
                last = seat;
            }
            Assert.AreEqual(Center.X, last.Bead.X);
            Assert.Less(last.Bead.Y, Center.Y);
            Assert.IsFalse(_places.Gliding);
        }

        [Test]
        public void AtTheRightEdgeTheSignStillReturnsAbove()
        {
            var sky = new LabelBox(new Vector2(225.5f, 127), new Vector2(451, 254));
            var panels = new[]
            {
                new LabelBox(new Vector2(419, 86), new Vector2(48)),
                new LabelBox(new Vector2(440, 169), new Vector2(24, 50))
            };
            var target = At(0, LabelSign.Magnet, 0, true);
            target.Point = new Vector3(new Vector2(440, 213) - sky.Center, 100);
            target.Outward = Vector2.UnitY;
            var labels = new[] { target };
            var view = new LabelView(sky, sky.Center, 100, 100, panels, default, default);
            Assert.Greater(_places.Place(view, labels, 4, 0)[0].Bead.Y, 213);
            view = new LabelView(sky, sky.Center, 100, 100, panels.AsSpan(0, 1), default, default);
            LabelSeat seat = default;
            for (var i = 1; i <= 108; i++)
            {
                seat = _places.Place(view, labels, 4, i / 60.0)[0];
            }
            Assert.Less(seat.Bead.Y, 213);
            Assert.AreEqual(440, seat.Bead.X);
            Assert.IsFalse(_places.Gliding);
        }

        [TestCase(6, false)]
        [TestCase(60, false)]
        [TestCase(300, false)]
        [TestCase(6, true)]
        [TestCase(60, true)]
        [TestCase(300, true)]
        public void TheTargetKeepsItsSignWhenPassingTheShip(int speed, bool panel)
        {
            var sky = new LabelBox(new Vector2(422.5f, 195.5f), new Vector2(845, 391));
            var panels = new[] { new LabelBox(new Vector2(422, 83), new Vector2(236, 166)) };
            var ship = new[] { new LabelBox(sky.Center, new Vector2(22)) };
            var view = new LabelView(sky, sky.Center, 100, 100, panels.AsSpan(0, panel ? 1 : 0), ship, default);
            var labels = new[] { At(0, LabelSign.Magnet, 0, true), At(1, LabelSign.Timer, 0, number: 325) };
            labels[0].Outward = -Vector2.UnitX;
            labels[1].Point = new Vector3(-175, 100, 100);
            labels[1].Radius = 9;
            var far = 0;
            var longest = 0;
            var worst = 0f;
            var last = Vector2.Zero;
            var fade = -60;
            var opacity = 1f;
            for (var i = 0; i <= 300 * 60 / speed; i++)
            {
                labels[0].Point = new Vector3(i * speed / 60f - 130, panel ? -23 : 6.5f, 100);
                var seat = _places.Place(view, labels, 4, i / 60.0)[0];
                if (opacity == 1 && _places.TargetOpacity < 1)
                {
                    Assert.GreaterOrEqual(i - fade, 36);
                    fade = i;
                }
                if (i > 0 && opacity > 0 && _places.TargetOpacity > 0)
                {
                    Assert.Less(Vector2.Distance(last, seat.Bead), 30);
                }
                last = seat.Bead;
                opacity = _places.TargetOpacity;
                var distance = Vector2.Distance(seat.Bead, seat.Mark);
                worst = Math.Max(worst, distance);
                far = distance > 80 ? far + 1 : 0;
                longest = Math.Max(longest, far);
            }
            Assert.LessOrEqual(longest, 12, $"Worst distance: {worst}");
            Assert.Less(worst, 110);
        }

        [Test]
        public void AClampedClockAtTheRightEdgeDoesNotSkipTheHold()
        {
            var target = At(0, LabelSign.Magnet, 225, true);
            target.Outward = -Vector2.UnitY;
            var labels = new[] { target, At(1, LabelSign.Timer, 225, number: 725) };
            var first = _places.Place(View(), labels, 4, 0)[0];
            Assert.IsTrue(Sky.Fits(first.Box));
            Assert.AreNotEqual(first.Mark.X, first.Box.Center.X - first.BeadOffset(first.Box.Half).X);
            labels[0].Point.X = labels[1].Point.X = 0;
            _places.Place(View(), labels, 4, 1);
            var held = _places.Place(View(), labels, 4, 1.99)[0];
            Assert.AreNotEqual(held.Mark.X, held.Box.Center.X - held.BeadOffset(held.Box.Half).X);
            Assert.AreEqual(2, _places.RecheckAt);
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
            Assert.AreEqual(Center.Y, seat.Bead.Y);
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
            Assert.IsTrue(gap.Clear(seats[0].Box, LabelSeats.Gap));
            Assert.AreEqual(LabelSign.Timer, _places.Place(View(), labels, 4, 2)[0].Second);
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

        private static LabelBox[] SideWalls()
        {
            return new[]
            {
                new LabelBox(Center + new Vector2(25, 0), new Vector2(12, 160)),
                new LabelBox(Center - new Vector2(25, 0), new Vector2(12, 160))
            };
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

        private LabelCandidate[] StartBlocked(Vector2 side, out LabelSeat first)
        {
            var labels = new[] { At(0, LabelSign.Magnet, 0, true) };
            labels[0].Outward = side;
            var panel = new[] { new LabelBox(Center - new Vector2(0, 48), new Vector2(14, 54)) };
            first = _places.Place(View(panel), labels, 4, 0)[0];
            Assert.AreEqual(side, Vector2.Normalize(first.Bead - Center));
            labels[0].Outward = -Vector2.UnitY;
            return labels;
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
