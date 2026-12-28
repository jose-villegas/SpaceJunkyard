using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    // Which parts of a design stand where they may not.
    public sealed class ShipPlacesTests
    {
        [Test]
        public void OnMochiEveryPartHolds()
        {
            Assert.IsTrue(ShipPlaces.Of(ShipBlueprintTests.Mochi()).Valid);
        }

        // Two tanks beside the hull, one after the other, and one on the second.
        [Test]
        public void ThePartThatCameTooDeepIsMisplacedWithAllThatHangsOnIt()
        {
            var ship = Ship(Tank(-1.62f), Tank(-2.52f), Tank(-3.42f));
            var places = new YardPlaces();
            places.Judge(ship);
            Assert.IsTrue(places.Now.Valid);
            ship.Parts[2].Position = new Vector3(0, -0.14f, -1.8f);
            ship.Parts[3].Position = new Vector3(0, -0.14f, -2.7f);
            places.Judge(ship);
            Assert.AreEqual((0b0100u, 0u, 0b1100u), (places.Now.TooDeep.Mask, places.Now.Apart.Mask, places.Off.Mask));
            // The earlier one comes to the later one.
            ship = Ship(Tank(-1.62f), Tank(1.62f));
            places.Judge(ship);
            Assert.IsTrue(places.Now.Valid);
            ship.Parts[1].Position = new Vector3(0, -0.14f, 1.7f);
            places.Judge(ship);
            Assert.AreEqual(0b010u, places.Off.Mask);
            ship.Name = "It stays the misplaced one";
            places.Judge(ship);
            Assert.AreEqual(0b010u, places.Off.Mask);
            Assert.AreEqual(0b100u, ShipPlaces.Of(ship).Off.Mask, "Unknown how they came there");
        }

        [Test]
        public void WhatHangsOnNothingIsApart()
        {
            var places = ShipPlaces.Of(Ship(Tank(-1.62f), Tank(4), Tank(4.9f)));
            Assert.AreEqual((0b1100u, 0u, 0b1100u), (places.Apart.Mask, places.TooDeep.Mask, places.Off.Mask));
        }

        private static ShipPart Tank(float z)
        {
            return ShipLaunchTests.Part(ShipClay.Tank, new Vector3(0, -0.14f, z));
        }

        private static ShipBlueprint Ship(params ShipPart[] parts)
        {
            var ship = ShipBlueprintTests.Mochi();
            ship.Parts.RemoveAll(part => part.Id != ShipClay.Hull);
            ship.Parts.AddRange(parts);
            return ship;
        }
    }
}
