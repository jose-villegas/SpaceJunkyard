using System;
using System.Numerics;
using NUnit.Framework;
using SpaceJunkyard.Presentation.Flight;
using SpaceJunkyard.Presentation.Labels;

namespace SpaceJunkyard.Tests.Flight
{
    // The own ship may stand under a label, so that the label stays near its point. The places are those of two screenshots
    // from a phone (2026-12-31), and the same on a small one.
    public class LabelOverShipTests
    {
        private const float Depth = 45;
        private const float Corners = 13;
        // The usual distance: past the corners on their diagonal, then tip and line.
        private const float Usual = 60;
        private readonly LabelSeats _places = new(5);

        [SetUp]
        public void Start()
        {
            _places.Reset();
        }

        // The target behind the hull or a wing, the ring in the sky or behind the other wing. From near, the ship's ball fills the view.
        [TestCase(false, 175, 320, 99, 607, 95)]
        [TestCase(false, 175, 418, 160, 607, 95)]
        [TestCase(false, 175, 220, 103, 512, 97)]
        [TestCase(false, 300, 320, 99, 607, 95)]
        [TestCase(false, 300, 220, 103, 512, 97)]
        [TestCase(true, 110, 170, 100, 290, 45)]
        [TestCase(true, 190, 226, 110, 300, 90)]
        public void ATargetAndARingBehindTheShipKeepTheirLabelsNear(bool small, int reach, int x, int y, int ringX, int ringY)
        {
            var view = View(small, reach);
            var seats = _places.Place(view, Labels(small, new Vector2(x, y), new Vector2(ringX, ringY)), 4, 0);
            Assert.IsNull(_places.Pointer, "No arrow while the target is in the view");
            Assert.AreEqual(2, seats.Length, "The target and the clock");
            Assert.IsTrue(seats[1].InRing);
            foreach (var seat in seats)
            {
                Assert.LessOrEqual(Vector2.Distance(seat.Bead, seat.Mark), Usual, $"{seat.First}");
                Assert.IsTrue(view.Clear(seat.Box, LabelCircle.Gap));
            }
            Assert.IsFalse(seats[0].Box.Overlaps(seats[1].Box, LabelCircle.Gap));
        }

        [Test]
        public void ALabelTurnsToTheSkyBesideTheShipAndElseStandsOverIt()
        {
            var view = View(false, 100);
            var beside = _places.Place(view, Labels(false, new Vector2(500, 160), new Vector2(700, 300)), 4, 0)[0];
            Assert.IsFalse(view.OverShip(beside.Box, LabelCircle.Gap));
            _places.Reset();
            var middle = _places.Place(view, Labels(false, new Vector2(418, 160), new Vector2(700, 300)), 4, 0)[0];
            Assert.IsTrue(view.OverShip(middle.Box, 0), "Rather over the ship than far away");
            Assert.Less(Vector2.Distance(middle.Bead, middle.Mark), Usual, "And at its usual distance");
        }

        // All the way behind the ship and out again, for each of the two.
        [TestCase(0, 30)]
        [TestCase(0, 120)]
        [TestCase(1, 30)]
        [TestCase(1, 120)]
        public void PassingBehindTheShipALabelChangesItsMindOnceOnEachSide(int moving, int hz)
        {
            const int seconds = 12;
            const float step = 30;
            var view = View(false, 175, false);
            var changes = 0;
            var last = default(LabelSeat?);
            var goal = Vector2.Zero;
            for (var i = 0; i <= seconds * hz; i++)
            {
                var at = new Vector2(150 + 540f * i / (seconds * hz), 150);
                var labels = Labels(false, moving == 0 ? at : new Vector2(60, 340), moving == 1 ? at : new Vector2(60, 340));
                var seats = _places.Place(view, labels, 4, (double)i / hz, frame: 1f / hz);
                Assert.IsNull(_places.Pointer);
                Assert.AreEqual(2, seats.Length);
                var seat = seats[moving];
                Assert.AreEqual(1, seat.Opacity);
                var wish = _places.Goals[moving].Bead - _places.Goals[moving].Mark;
                changes += last.HasValue && Vector2.Distance(wish, goal) > step ? 1 : 0;
                goal = wish;
                if (last is { } old)
                {
                    Assert.LessOrEqual(Vector2.Distance(old.Bead - old.Mark, seat.Bead - seat.Mark), LabelCircle.Travel(1f / hz) + 1);
                    Assert.Less(Vector2.Distance(seat.Bead, seat.Mark), Usual);
                }
                last = seat;
            }
            Assert.LessOrEqual(changes, 3, "Over the ship and down again, with one turn more for the sky");
        }

        // A point, or an edge of the ship, that goes to and fro by less than the margin.
        [Test]
        public void ATremblingPointAtTheEdgeOfTheShipDoesNotMoveItsLabelToAndFro([Values(0, 1)] int moving)
        {
            var view = View(false, 175, false);
            for (var x = 220; x < 620; x += 3)
            {
                _places.Reset();
                var changes = 0;
                var goal = default(Vector2?);
                for (var i = 0; i < 60; i++)
                {
                    var at = new Vector2(x + (i % 2 == 0 ? 3 : -3), 150);
                    var labels = Labels(false, moving == 0 ? at : new Vector2(60, 340), moving == 1 ? at : new Vector2(60, 340));
                    _places.Place(view, labels, 4, i / 60.0, frame: 1 / 60f);
                    var wish = _places.Goals[moving].Bead - _places.Goals[moving].Mark;
                    changes += goal is { } old && Vector2.Distance(old, wish) > 30 ? 1 : 0;
                    goal = wish;
                }
                Assert.LessOrEqual(changes, 1, $"At {x}");
            }
        }

        private static LabelView View(bool small, float reach, bool panels = true)
        {
            var sky = Sky(small);
            var ship = small ? new Vector2(225, 110) : new Vector2(418, 160);
            return new LabelView(sky, sky.Center, Focal(small), Depth - 5, !panels ? default : small ? Small : Phone,
                new[] { new LabelBox(ship, new Vector2(2 * reach)) }, default);
        }

        private static readonly LabelBox[] Phone =
        {
            new(new Vector2(142, 30), new Vector2(46, 46)), new(new Vector2(181, 278), new Vector2(226, 178)),
            new(new Vector2(715, 31), new Vector2(226, 45)), new(new Vector2(806, 83), new Vector2(45, 46))
        };

        private static readonly LabelBox[] Small =
        {
            new(new Vector2(70, 32), new Vector2(48, 48)), new(new Vector2(111, 199), new Vector2(206, 94)),
            new(new Vector2(395, 32), new Vector2(100, 48))
        };

        private static LabelBox Sky(bool small) => small ? new(new Vector2(225, 127), new Vector2(450, 254)) : new(new Vector2(418, 187), new Vector2(836, 374));

        private static float Focal(bool small) => Sky(small).Half.Y * MathF.Sqrt(3);

        private static LabelCandidate[] Labels(bool small, Vector2 target, Vector2 ring)
        {
            return new[]
            {
                new LabelCandidate { Key = 0, Rank = 0, Sign = LabelSign.Magnet, Point = At(target), Radius = Corners, MayPoint = true, Outward = new Vector2(-500, -120) },
                new LabelCandidate { Key = 1, Rank = 1, Sign = LabelSign.Timer, Point = At(ring), Radius = MeetingRing.Edge, Number = 2510 }
            };

            Vector3 At(Vector2 screen) => new((screen - Sky(small).Center) * (Depth / Focal(small)), Depth);
        }
    }
}
