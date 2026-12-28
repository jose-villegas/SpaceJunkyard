using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // The part in hand as it is seen, apart from where it is.
    public sealed class HandLookTests
    {
        private const float PerPoint = 0.01f;
        private static readonly float3 Sight = new(0, 0, 1);

        private static Pose At(float x, float y = 0, float z = 0, float turned = 0)
        {
            return new Pose(new Vector3(x, y, z), quaternion.AxisAngle(new float3(0, 0, 1), turned));
        }

        private static float Apart(Pose a, Pose b)
        {
            return math.length((float3)(a.position - b.position)) + math.distance(((quaternion)a.rotation).value, ((quaternion)b.rotation).value);
        }

        [Test]
        public void ALeapIsSeenAsAShortWay()
        {
            var glide = new HandGlide();
            var place = At(1, 1, 3, 1);
            glide.Follow(At(0), place, 0, Sight, PerPoint);
            // Only how far away it is changes at once, which nobody sees.
            Assert.Less(Apart(glide.Seen(place), At(0, 0, 3)), 0.001f);
            var last = Apart(glide.Seen(place), place);
            for (var i = 0; i < 6; i++)
            {
                glide.Pass(1 / 60f);
                var left = Apart(glide.Seen(place), place);
                Assert.Less(left, last);
                last = left;
            }
            Assert.Less(last, 0.12f);
            glide.Pass(0.2f);
            Assert.IsFalse(glide.Moving);
            Assert.AreEqual(place, glide.Seen(place));
        }

        [Test]
        public void APartUnderTheFingerDoesNotLagBehind()
        {
            var glide = new HandGlide();
            glide.Follow(At(0), At(2), new float3(2, 0, 0), Sight, PerPoint);
            Assert.IsFalse(glide.Moving, "The finger went as far");
            glide.Follow(At(0), At(0.11f), 0, Sight, PerPoint);
            Assert.IsFalse(glide.Moving, "Too short for a leap");
            glide.Follow(At(0), At(0.13f), 0, Sight, PerPoint);
            Assert.IsTrue(glide.Moving);
        }

        [Test]
        public void TwoLeapsInARowMakeOneWay()
        {
            var glide = new HandGlide();
            glide.Follow(At(0), At(1, turned: 1), 0, Sight, PerPoint);
            glide.Pass(0.02f);
            var seen = glide.Seen(At(1, turned: 1));
            glide.Follow(At(1, turned: 1), At(1, 1, turned: -1), 0, Sight, PerPoint);
            Assert.Less(Apart(glide.Seen(At(1, 1, turned: -1)), seen), 0.001f);
        }

        [Test]
        public void OffTheShipItLeavesTheClayAndComesBack()
        {
            var ship = Ship();
            var look = new HandLook();
            look.Take(ship, new[] { 2, 1 });
            look.Frame(At(9, turned: 0.5f), false, UiMotion.Short);
            Assert.AreEqual(1, look.Share);
            Assert.AreEqual(0.5f, look.Cover);
            Assert.IsTrue(look.Loose);
            var field = ShipClay.Build(ship);
            Assert.AreEqual(1, look.Field(field, true).Pieces.Length);
            // Until its own clay is built it stays in that of the ship, which ends at the build area.
            Assert.AreEqual(ShipBlueprint.Reach.x, look.Field(field, false).Pieces[1].Center.x);
            Assert.IsTrue(look.TryFind(1, out var carried));
            var arm = (float3)(carried.Position - look.Parts[0].Position);
            Assert.Less(math.distance(arm, math.rotate(At(0, turned: 0.5f).rotation, new float3(1, 0, 0))), 0.001f);
            look.Frame(At(2), true, UiMotion.Short / 2);
            Assert.IsTrue(look.Loose, "It is still on its way back into the clay");
            look.Frame(At(2), true, UiMotion.Short);
            Assert.IsFalse(look.Moving);
            Assert.IsTrue(look.Field(field, false).Same(field), "Bit for bit where it is");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LetGoWhereItMayNotStayItGoesBack(bool ends)
        {
            var ship = Ship();
            var look = new HandLook();
            look.Take(ship, new[] { 1 });
            look.Frame(At(9), false, 1);
            look.Return(ends ? At(12) : look.From, ends);
            look.Frame(default, true, UiMotion.Middle / 2);
            Assert.IsTrue(look.Returning);
            Assert.AreEqual(ends, look.Seen.position.x > 9);
            Assert.AreEqual(ends, look.Cover < 0.5f, "Only what goes to the list fades away");
            Assert.Less(look.Told, 1);
            look.Frame(default, true, UiMotion.Middle);
            Assert.IsFalse(look.Moving);
            Assert.AreEqual(!ends, look.Any);
            Assert.IsTrue(ends || look.Seen == look.From);
        }

        [Test]
        public void TheSideItIsFarthestPastIsTheNearest()
        {
            var look = new HandLook();
            look.Take(Ship(), new[] { 1 });
            look.Frame(At(0, -ShipBlueprint.Reach.y - 1, ShipBlueprint.Reach.z + 0.5f), false, 1);
            Assert.AreEqual((1, -1f), look.Edge());
        }

        private static ShipBlueprint Ship()
        {
            var ship = new ShipBlueprint { Blend = 0.1f };
            foreach (var (id, x) in new[] { (ShipClay.Hull, 0f), (ShipClay.Tank, 3f), (ShipClay.Tank, 2f), (ShipClay.Tank, -2f) })
            {
                ship.Parts.Add(new ShipPart { Id = id, Position = new Vector3(x, 0, 0), Rotation = Quaternion.identity });
            }
            return ship;
        }
    }
}
