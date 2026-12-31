using System.Collections;
using System.Linq;
using NUnit.Framework;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Tests.Ships;
using SpaceJunkyard.Tests.Yard.Checks;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests.Screens
{
    // The ship seen and built from the side and from below.
    public partial class ShipyardTests
    {
        private static readonly Vector2[] Angles =
        {
            new(-88, 0), new(-39, 23), new(-20, 200), new(-6, 45), new(0, 90), new(0, 0), new(12, 300), new(39, 23)
        };

        [UnityTest]
        public IEnumerator AFingerTurnsTheShipToItsUndersideAndItStaysInSight()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var saved = Preferences.Store.Has(SizePreference) ? Preferences.Store.GetInt(SizePreference, 0) : (int?)null;
            try
            {
                foreach (var (width, height, dpi, size) in new[] { (1600, 900, 96f, 100), (2048, 1536, 264f, 100), (Phones[0].Width, Phones[0].Height, Phones[0].Dpi, 130) })
                {
                    UiSize.Choose(size);
                    yield return UseScreen(width, height, dpi);
                    // Wings, and a part at a far corner.
                    var design = ShipBlueprintTests.Mochi();
                    design.Parts.Add(Far("tank.standard", 4, -1.5f, -4));
                    OpenDesign(design);
                    _root.Q("space").Focus();
                    Key(KeyCode.Home);
                    yield return Within(3, () => Quaternion.Angle(Eye.rotation, DockView) < 0.05f);
                    yield return RoomMade();
                    var empty = Empty();
                    var last = Eye.rotation;
                    Touch(0, empty, TouchPhase.Began);
                    for (var i = 1; i <= 40; i++)
                    {
                        Touch(0, empty + Vector2.down * (8 * i), TouchPhase.Moved);
                        yield return null;
                        Assert.Less(Quaternion.Angle(last, Eye.rotation), 4.1f, $"{width}, step {i}: no leap");
                        last = Eye.rotation;
                    }
                    Touch(0, empty + Vector2.down * 320, TouchPhase.Ended);
                    Assert.AreEqual(Mathf.Sin(88 * Mathf.Deg2Rad), Eye.forward.y, 1e-3f, "Looking up at it");
                    foreach (var ship in new[] { design, Bare() })
                    {
                        OpenDesign(ship);
                        foreach (var angle in Angles)
                        {
                            Look(angle);
                            yield return RoomMade();
                            var where = $"{width}, {ship.Parts.Count} parts from {angle}";
                            AssertWholePartsInSight(Bench(), where);
                            Assert.IsTrue(Bench().Contains(At(new Vector3(0.07f, 2.6f, 0.17f))), $"{where}: the antenna");
                        }
                    }
                }
            }
            finally
            {
                LeavePhone(saved);
            }
        }

        [UnityTest]
        public IEnumerator APartFromTheTrayLandsOnTheSideInSight()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var hull = (Vector3)ShipSolid.Hull.Piece.Center;
            var refused = 0;
            foreach (var pitch in new[] { 0, 15, -15 })
            {
                foreach (var yaw in new[] { 23, 45, 90, 203, 300 })
                {
                    foreach (var id in new[] { "tank.standard", "drive.booster" })
                    {
                        foreach (var aside in new[] { -0.9f, 0, 0.9f })
                        {
                            var where = $"{id}, {aside} aside, from {pitch}, {yaw}";
                            OpenDesign(Bare());
                            Look(new Vector2(pitch, yaw));
                            yield return RoomMade();
                            var spot = At(hull + Eye.right * aside);
                            Touch(0, _root.Q(id).worldBound.center, TouchPhase.Began);
                            Touch(0, spot, TouchPhase.Moved);
                            var held = FirstHand.Held;
                            Touch(0, spot, TouchPhase.Ended);
                            // Too deep all the way, it goes back to the list.
                            Assert.AreEqual(held.Blocked ? 1 : 2, Count(), where);
                            if (!held.Fits)
                            {
                                // On the nose an engine would burn the hull.
                                Assert.AreEqual(("drive.booster", true), (id, held.Burns), where);
                                refused++;
                                continue;
                            }
                            var part = Part(1);
                            AssertUnder(spot, 1, where);
                            var ray = new Ray(part.Position - Eye.forward * 30, Eye.forward);
                            var skin = ShipClay.March(ray, ShipSolid.Hull.Distance, 60);
                            Assert.Less(ShipClay.Hit(ray, part, 60), skin - 0.3f, $"{where}: in front of the hull");
                        }
                    }
                }
            }
            Assert.Less(refused, 10);
            // On the cabin, and on another part.
            foreach (var spot in new[] { new Vector3(-0.9f, 1.3f, 0), hull })
            {
                OpenDesign(Bare());
                Look(new Vector2(0, 23));
                yield return RoomMade();
                Drag(_root.Q("drive.booster").worldBound.center, At(hull));
                Drag(_root.Q("tank.standard").worldBound.center, At(spot));
                Assert.AreEqual(3, Count());
                Assert.IsTrue(Taken(2, At(spot)), $"At {spot} the last one is in front");
                var ray = new Ray(Part(2).Position - Eye.forward * 30, Eye.forward);
                Assert.Less(ShipClay.Hit(ray, Part(2), 60), ShipClay.March(ray, ShipSolid.Deck.Distance, 60), $"{spot}");
            }
        }

        [UnityTest]
        public IEnumerator APartFromTheTrayGoesUnderTheHull()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Look(new Vector2(-50, 23));
            yield return RoomMade();
            var spot = At(new Vector3(0.3f, -1.15f, 0.1f));
            Drag(_root.Q("tank.standard").worldBound.center, spot);
            AssertUnder(spot, 1, "Under the hull");
            Assert.Less(Part(1).Position.y, -1);
            yield return null;
            Assert.IsTrue(Taken(1, spot), "It shows, and can be taken again");
            var further = At(new Vector3(-0.6f, -1.15f, 0.1f));
            Drag(spot, further);
            AssertUnder(further, 1, "Along the hull");
            Assert.Less(Part(1).Position.y, -1);
        }

        [UnityTest]
        public IEnumerator PartsBehindTheHullAreOutOfReach()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            var design = Bare();
            var (top, bottom) = (new Vector3(0.4f, 1.1f, 0), new Vector3(0.4f, -1.15f, 0));
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", top));
            design.Parts.Add(ShipLaunchTests.Part("tank.standard", bottom));
            OpenDesign(design);
            foreach (var (pitch, part) in new[] { (88, 1), (-88, 2) })
            {
                Look(new Vector2(pitch, 0));
                yield return RoomMade();
                Assert.IsTrue(Taken(part, At(part == 1 ? top : bottom)), $"From {pitch}");
            }
            // Only the far one is left.
            design.Parts.RemoveAt(2);
            OpenDesign(design);
            Look(new Vector2(-88, 0));
            yield return RoomMade();
            var before = Eye.rotation;
            Drag(At(top), At(top) + Vector2.right * 60);
            Assert.AreEqual(top, Part(1).Position);
            Assert.Greater(Quaternion.Angle(before, Eye.rotation), 5, "A drag there looks around");
            // A tap still finds it, and once chosen it can be dragged.
            Look(new Vector2(-88, 0));
            yield return RoomMade();
            Tap(At(top));
            Assert.IsTrue(_root.Q("remove").enabledSelf);
            // Not to the right: there it climbs the tail fin, up to the top of the build area.
            Drag(At(top), At(top) + Vector2.left * 76);
            Assert.Greater(Vector3.Distance(top, Part(1).Position), 0.1f);
            // Pressed into the clay it can still be taken.
            design.Parts[1].Position = new Vector3(0.4f, -0.75f, 0);
            OpenDesign(design);
            Look(new Vector2(-88, 0));
            yield return RoomMade();
            Assert.IsTrue(Taken(1, At(design.Parts[1].Position)), "Pressed into the hull");
        }

        [UnityTest]
        public IEnumerator KeysFollowTheScreenFromEveryAngle()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            Tap("drive.booster");
            Press("offset");
            var home = Part(1).Position;
            foreach (var angle in Angles)
            {
                Look(angle);
                yield return RoomMade();
                _root.Q("space").Focus();
                var axes = Enumerable.Empty<int>();
                foreach (var key in new[] { KeyCode.RightArrow, KeyCode.UpArrow, KeyCode.PageUp })
                {
                    Key(key);
                    var moved = Part(1).Position - home;
                    var across = At(home + moved) - At(home);
                    var where = $"{key} from {angle}: {moved} goes {across}";
                    axes = axes.Append(Enumerable.Range(0, 3).Single(axis => Mathf.Abs(moved[axis]) > 0.04f)).ToArray();
                    if (key != KeyCode.PageUp)
                    {
                        Assert.IsTrue(key == KeyCode.RightArrow ? across.x > 0 : across.y < 0, where);
                    }
                    else if (Mathf.Abs(angle.x) < 20)
                    {
                        Assert.Greater(Vector3.Dot(moved, Eye.forward), 0, where);
                    }
                    else
                    {
                        Assert.Greater(moved.y, 0, where);
                    }
                    Press("undo");
                    Select(1);
                }
                Assert.AreEqual(3, axes.Distinct().Count(), $"{angle}");
            }
        }

        [UnityTest]
        public IEnumerator TheWayBackTurnsTheShipToTheOpeningView()
        {
            yield return new EnterPlayMode();
            yield return OpenYard();
            LoadMochi();
            yield return RoomMade();
            var opening = Eye.rotation;
            bool Back() => Quaternion.Angle(opening, Eye.rotation) < 0.05f;
            foreach (var key in new[] { true, false })
            {
                Look(new Vector2(-70, key ? 250 : -560));
                yield return RoomMade();
                TurnHome(key);
                Assert.IsFalse(Back(), "It turns from the next frame on");
                // One tap too many changes nothing.
                Tap(Empty());
                // Not only nearly there, or the rest of this way back would turn the next view too.
                yield return Within(2, () => !Hidden<bool>("_returning"));
                Assert.IsTrue(Back());
            }
            // It waits for a finger, and a drag ends it.
            Look(new Vector2(-70, 190));
            yield return RoomMade();
            TurnHome(true);
            yield return null;
            var empty = Empty();
            Touch(0, empty, TouchPhase.Began);
            var held = Eye.rotation;
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            Assert.AreEqual(held, Eye.rotation);
            Touch(0, empty + Vector2.right * 60, TouchPhase.Moved);
            Touch(0, empty + Vector2.right * 60, TouchPhase.Ended);
            held = Eye.rotation;
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            Assert.AreEqual(held, Eye.rotation);

            // With a part in hand it waits.
            Look(new Vector2(-40, 23));
            yield return RoomMade();
            var tank = _yard.Draft.Blueprint.Parts.FindIndex(part => part.Id == "tank.standard");
            var spot = Enumerable.Range(0, 400).Select(i => At(Part(tank).Position) + new Vector2(i % 20 - 10, i / 20 - 10) * 8).First(at => Taken(tank, at));
            Touch(0, spot, TouchPhase.Began);
            Touch(0, spot + Vector2.right * 20, TouchPhase.Moved);
            var place = Part(tank).Position;
            _root.Q("space").Focus();
            Key(KeyCode.Home);
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
            Assert.AreEqual(place, Part(tank).Position);
            Assert.IsFalse(Back());
            Touch(0, spot + Vector2.right * 20, TouchPhase.Ended);
            yield return Within(2, Back);
        }

        private void TurnHome(bool key)
        {
            if (key)
            {
                _root.Q("space").Focus();
                Key(KeyCode.Home);
                return;
            }
            Tap(Empty());
            Tap(Empty());
        }

        // A corner of the bench without any part.
        private Vector2 Empty()
        {
            var bench = Bench();
            return new Vector2(bench.xMin + 6, bench.yMax - 6);
        }

        private bool Taken(int part, Vector2 at)
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var type = typeof(Presentation.Yard.Shipyard);
            return (int)type.GetMethod("InReach", hidden).Invoke(_yard, new[] { type.GetMethod("RayAt", hidden).Invoke(_yard, new object[] { at }) }) == part;
        }
    }
}
