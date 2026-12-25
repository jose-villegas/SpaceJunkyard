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

        [Test]
        public void TiltingAllTheWayNeverLeaps([Values(0, 45, 200)] float yaw)
        {
            foreach (var offset in new[] { new Vector3(1.5f, 0, 1), new Vector3(-4, 0, 4) })
            {
                var point = Middle + offset;
                Vector2? last = null;
                for (var pitch = YardView.Steepest; pitch >= -YardView.Steepest; pitch -= 0.5f)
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
