using System.Collections.Generic;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using UnityEngine;

namespace SpaceJunkyard.Tests
{
    public class YardViewTests
    {
        private static readonly float[] Pitches = { -88, -39, -20, -19, -5, 0, 5, 19, 20, 39, 88 };
        private static readonly float[] Yaws = { 0, 23, 45, 90, 180, 270 };
        private static readonly Vector3 Middle = Vector3.up * 0.26f;
        private static readonly Vector3 Reach = new(4, 2.5f, 4);

        [Test]
        public void ATurnedShipLooksAsItDidToATurnedCamera([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw)
        {
            var rest = Quaternion.Euler(39, 23, 0);
            var camera = new Pose(Middle - rest * new Vector3(0.7f, -0.3f, 20), rest);
            var turn = Quaternion.Euler(pitch, yaw, 0);
            var view = new Pose(new Vector3(1, 0.26f, -2) - turn * new Vector3(0.7f, -0.3f, 20), turn);
            var ship = YardView.Ship(camera, view);
            foreach (var point in new[] { Vector3.zero, new Vector3(3, -2, 1), new Vector3(-1, 2, -4) })
            {
                var seen = Quaternion.Inverse(camera.rotation) * (ship.position + ship.rotation * point - camera.position);
                var meant = Quaternion.Inverse(view.rotation) * (point - view.position);
                Assert.Less(Vector3.Distance(meant, seen), 1e-3f, $"{point}");
            }
        }

        [Test]
        public void AShipAtTheUsualViewStandsAsItWasBuilt()
        {
            var camera = new Pose(new Vector3(-6, 13, -14), Quaternion.Euler(39, 23, 0));
            var ship = YardView.Ship(camera, camera);
            Assert.Less(ship.position.magnitude, 1e-4f);
            Assert.Less(Quaternion.Angle(Quaternion.identity, ship.rotation), 0.05f);
        }

        [Test]
        public void ADraggedPartFollowsTheFingerAtASensiblePace([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            var part = new Vector3(1, -1.2f, 0.5f);
            var plane = YardView.DragPlane(view, part);
            var eye = part - view * Vector3.forward * 20;
            Assert.Less(Vector3.Distance(part, YardView.PointAt(new Ray(eye, view * Vector3.forward), plane)), 1e-3f, "It stays when nothing moves");
            foreach (var step in new[] { Vector3.right, Vector3.up, new Vector3(-2, -1, 0) })
            {
                var moved = YardView.PointAt(new Ray(eye + view * step, view * Vector3.forward), plane) - part;
                var seen = Quaternion.Inverse(view) * moved;
                Assert.Less(Vector2.Distance(step, seen), 1e-3f, $"{step}: under the finger");
                Assert.LessOrEqual(moved.magnitude, step.magnitude / Mathf.Sin(20 * Mathf.Deg2Rad) + 1e-3f, $"{step}: no leap");
            }
        }

        [Test]
        public void FromTheSideADragLiftsAndFromAboveAndBelowItDoesNot([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            var plane = YardView.DragPlane(view, Vector3.zero);
            var up = YardView.PointAt(new Ray(view * new Vector3(0, 1, -20), view * Vector3.forward), plane);
            if (Mathf.Abs(pitch) < YardView.Shallow)
            {
                Assert.AreEqual(1 / Mathf.Cos(pitch * Mathf.Deg2Rad), up.y, 1e-3f);
                Assert.Less(new Vector2(up.x, up.z).magnitude, 1e-3f, "Straight up");
            }
            else
            {
                Assert.AreEqual(0, up.y, 1e-3f);
            }
        }

        [Test]
        public void TheViewStaysAtTheAreaAndDoesNotCreep([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            Assert.Less(Vector3.Distance(Middle, YardView.Keep(Middle, view, Middle, Reach)), 1e-4f);
            Assert.Less(Vector3.Distance(Middle, YardView.Keep(new Vector3(9, 9, 9), view, Middle, Vector3.zero)), 1e-4f, "Farthest out");
            // Inside, nothing on the screen moves.
            var near = Middle + view * new Vector3(0.6f, -0.4f, 0);
            var kept = YardView.Keep(near, view, Middle, Reach);
            Assert.Less(((Vector2)(Quaternion.Inverse(view) * (kept - near))).magnitude, 1e-3f);
            var far = YardView.Keep(Middle + view * new Vector3(50, -50, 0), view, Middle, Reach);
            Assert.Less((far - Middle).magnitude, 2 * Reach.magnitude);
            Assert.Less(Vector3.Distance(far, YardView.Keep(far, view, Middle, Reach)), 1e-3f);
        }

        [Test]
        public void FromAboveAndBelowTheViewReachesAsFarAsTheBench([Values(-88, -39, -20, 20, 39, 88)] float pitch,
            [ValueSource(nameof(Yaws))] float yaw)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            foreach (var (x, z) in new[] { (-9f, -9f), (-9f, 2f), (1f, 9f), (9f, 9f), (3f, -30f) })
            {
                var kept = YardView.Keep(Middle + new Vector3(x, 0, z), view, Middle, Reach) - Middle;
                Assert.AreEqual(0, kept.y, 1e-3f);
                Assert.LessOrEqual(Mathf.Abs(kept.x), Reach.x + 1e-3f);
                Assert.LessOrEqual(Mathf.Abs(kept.z), Reach.z + 1e-3f);
                Assert.AreEqual(4, Mathf.Max(Mathf.Abs(kept.x), Mathf.Abs(kept.z)), 1e-3f, "As far as it goes");
            }
            var corner = Middle + new Vector3(Reach.x, 0, -Reach.z);
            Assert.Less(Vector3.Distance(corner, YardView.Keep(corner, view, Middle, Reach)), 1e-3f);
        }

        // Spots are in halves of the screen's height from its middle. Farther in than these zooms, any spot of the area can stay.
        [Test]
        public void APinchHoldsWhereItBeganAndLeadsBack([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw,
            [Values(3, 5)] float zoom, [Values(-0.4f, 0, 0.4f)] float right, [Values(-0.2f, 0.2f)] float up)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            var across = view * new Vector3(right, up, 0);
            var point = YardView.Keep(Middle + view * new Vector3(0.3f, 0.1f, 0), view, Middle, Reach);
            // It comes in with a hand that drifts, and goes out again.
            foreach (var (nowZoom, now) in Pinch(view, point, zoom, across, new[] { 1.2f, 2, 3, 1.5f, 1 }, 12))
            {
                Vector2 seen = Quaternion.Inverse(view) * (point + zoom * across - now) / nowZoom;
                Assert.Less(Vector2.Distance(new Vector2(right, up), seen), 0.002f, $"At {nowZoom}");
                Assert.IsTrue(nowZoom != zoom || Vector3.Distance(point, now) < 1e-3f, "Another way back");
            }
        }

        [Test]
        public void ZoomedOutAllTheWayTheShipIsInTheMiddle([ValueSource(nameof(Pitches))] float pitch, [ValueSource(nameof(Yaws))] float yaw,
            [Values(-0.8f, 0.8f)] float right, [Values(0.5f, 1.4f)] float zoom)
        {
            var view = Quaternion.Euler(pitch, yaw, 0);
            var from = YardView.Keep(Middle + view * new Vector3(-3 * right, 1, 0), view, Middle, YardView.Roam(zoom / Farthest) * Reach);
            var ways = new List<float>();
            for (var way = 1f; way > 0.05f; way *= 0.98f)
            {
                ways.Add(way);
            }
            var last = (Zoom: zoom, Point: from);
            foreach (var now in Pinch(view, from, zoom, view * new Vector3(right, 0.3f, 0), ways, 0))
            {
                // Where the middle of the ship shows.
                Vector2 Seen((float Zoom, Vector3 Point) at) => Quaternion.Inverse(view) * (Middle - at.Point) / at.Zoom;
                Assert.Less(Vector2.Distance(Seen(last), Seen(now)), 0.12f, $"A leap at {now.Zoom}");
                last = now;
            }
            Assert.AreEqual(Farthest, last.Zoom, 1e-4f);
            Assert.Less(Vector3.Distance(Middle, last.Point), 1e-3f, "Not in the middle");
        }

        [Test]
        public void AtTheLimitTheWayBackBeginsAtOnce([Values(0.05f, 40)] float beyond)
        {
            var (last, zooms) = (0f, new List<float>());
            foreach (var (zoom, _) in Pinch(Quaternion.identity, Middle, 3, Vector3.zero, new[] { 1, (1 + beyond) / 2, beyond, 0.9f * beyond + 0.1f, 1 }, 0))
            {
                zooms.Add(zoom);
            }
            Assert.AreEqual(beyond < 1 ? Farthest : 0.5f, zooms[2], 1e-3f, "Not at the limit");
            last = zooms[2] * beyond / (0.9f * beyond + 0.1f);
            Assert.AreEqual(last, zooms[3], 1e-3f);
            Assert.AreEqual(beyond < 1 ? 0.5f : 9, zooms[4], 1e-3f, "On from there");
        }

        private const float Farthest = 9;

        // What two fingers do that are so many times as far apart as they began, one after the other.
        private static IEnumerable<(float Zoom, Vector3 Point)> Pinch(Quaternion view, Vector3 point, float zoom, Vector3 across,
            IEnumerable<float> ways, float drift)
        {
            var two = new TwoFingers();
            Dictionary<int, Vector2> Fingers(float apart, float aside) => new() { [1] = new Vector2(0, aside), [2] = new Vector2(400 * apart, aside) };
            two.Begin(Fingers(1, 0), zoom);
            var aside = 0f;
            foreach (var way in ways)
            {
                var now = Mathf.Clamp(two.Follow(Fingers(way, aside += drift)).Zoom, 0.5f, Farthest);
                two.Stop(now);
                yield return (now, YardView.Keep(YardView.Zoom(point, across, zoom, now), view, Middle, YardView.Roam(now / Farthest) * Reach));
            }
        }

        [Test]
        public void TiltingAllTheWayNeverLeaps([Values(0, 45, 200)] float yaw)
        {
            foreach (var offset in new[] { new Vector3(1.5f, 0, 1), new Vector3(-4, 0, 4) })
            {
                var point = Middle + offset;
                Vector2? last = null;
                for (var pitch = ViewHands.Steepest; pitch >= -ViewHands.Steepest; pitch -= 0.5f)
                {
                    var view = Quaternion.Euler(pitch, yaw, 0);
                    point = YardView.Keep(point, view, Middle, Reach);
                    // Where the middle of the ship shows.
                    Vector2 seen = Quaternion.Inverse(view) * (Middle - point);
                    if (last is { } before)
                    {
                        Assert.Less(Vector2.Distance(before, seen), 0.15f, $"{offset} at {pitch}");
                    }
                    last = seen;
                }
            }
        }
    }
}
