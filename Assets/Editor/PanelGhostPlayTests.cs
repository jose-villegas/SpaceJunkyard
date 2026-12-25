using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Ships;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    public partial class ShipyardTests
    {
        // Random play in the real yard, with answers that take up to four frames more than they need. Whatever shows needs
        // a reason, and whatever has a reason shows.
        [UnityTest]
        public IEnumerator PanelGhostAlwaysHasAReasonHoweverOnePlays()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return Settle();
            // From here on only the test moves the yard's clock.
            _yard.enabled = false;
            var play = new GhostPlay(_yard, _root.Q("tag"));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var wings in new[] { false, true })
            {
                foreach (var sets in new[] { 1, 5, 14 })
                {
                    play.Run(sets, wings, 5000);
                    yield return null;
                }
            }
            TestContext.WriteLine($"{play.Summary}\n{clock.Elapsed.TotalSeconds:F1} s");
            Assert.IsEmpty(play.Faults, play.Summary);
            Assert.IsTrue(play.Refused > 20 && play.Gripped > 20 && play.Faded > 20, play.Summary);
        }

        // An answer about a contact comes in the very frame in which the tank leaves it. Nothing showed before, and from then
        // on every place is clear.
        [UnityTest]
        public IEnumerator PanelGhostStartsNoWarningOnceThePartHasLeft()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            LoadMochi();
            OpenDesign(WithTank(new Vector3(-2.2f, -0.2f, -3.2f), ClayJoin.Soft));
            yield return Settle();
            _yard.enabled = false;
            var play = new GhostPlay(_yard, _root.Q("tag"));
            play.WithAWorkerHeldUp(() =>
            {
                play.MoveTo(new Vector3(-1.2f, -0.2f, -3.2f));
                Assert.IsTrue(ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
                for (var frame = 0; frame < 5; frame++)
                {
                    play.Advance(false);
                }
                for (var frame = 0; frame < 60; frame++)
                {
                    play.MoveTo(new Vector3(-2.2f + 0.01f * (frame % 9), -0.2f, -3.2f));
                    Assert.IsTrue(frame >= 9 || !ShipLaunchTests.Inspect(_yard.Draft.Blueprint).WingsBlocked);
                    play.Advance(frame % 5 == 0);
                    Assert.IsFalse(Shows("Blocked clay"), $"Frame {frame}");
                    Assert.IsFalse(Named(), $"No label on a part in hand, frame {frame}");
                }
            });
        }

        // One side narrowly clears a tank, which takes more than a job to tell. The other one is in the hull.
        [UnityTest]
        public IEnumerator PanelGhostFindsTheBlockedSideOfWingsThatNeverRest()
        {
            yield return new EnterPlayMode();
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Shipyard.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return EnterYard();
            yield return Settle();
            _yard.enabled = false;
            var play = new GhostPlay(_yard, _root.Q("tag"));
            foreach (var frames in new[] { 1, 3, 5 })
            {
                play.WithAWorkerHeldUp(() =>
                {
                    play.Begin(1, true);
                    for (var frame = 0; frame < 60 * frames; frame++)
                    {
                        play.MoveTo(new Vector3(0.01f * (Mathf.Abs(frame % 24 - 12) - 6), 0, 2.75f));
                        play.Advance(frame % frames == frames - 1);
                        Assert.IsTrue(frame < 6 * frames || Shows("Blocked clay"), $"{frames} frames for each job, frame {frame}");
                    }
                });
            }
        }

        // Plays with a tank next to sets of wings on a bare hull, or with one of these sets, and keeps its own account of what
        // may show and what must.
        private sealed class GhostPlay
        {
            private const float Tick = 1 / 60f;
            private const float Linger = 0.5f;
            private const float Slack = 0.001f;
            // Frames after which an answer must have come, however many jobs it took.
            private const int Patience = 150;
            // Three where the panels are blocked, then three in the clear.
            private static readonly Vector3[] TankPlaces = Enumerable.Range(0, 6)
                .Select(i => new Vector3(0, 0.4f + 0.01f * (i % 3), i < 3 ? -3.38f : 0)).ToArray();
            private static readonly Vector3[] WingPlaces = Enumerable.Range(0, 6)
                .Select(i => new Vector3(i < 3 ? 0 : 3, 0.5f * (i / 3) + 0.01f * (i % 3), i < 3 ? 2.75f : 0)).ToArray();

            private readonly Shipyard _yard;
            private readonly PanelGhost _ghost;
            private readonly VisualElement _tag;
            // Stands in for a look that is not done.
            private JobHandle _blocker;
            private readonly SortedDictionary<string, (int Times, string First)> _faults = new();
            private Unity.Mathematics.Random _random = new(20261223);
            private int _sets;
            // A set of wings is what moves, not the tank.
            private bool _wings;
            private int _undos;
            private int _frame;
            private float _now = 1000;

            // Whether a launch is refused with that part in the clear, because of other wings.
            private bool _tangled;
            // What the test knows.
            private int _seen;
            private int _confirmed;
            private int _launched;
            private int _launchFrame;
            private float _markAllowed;
            private float _spaceAllowed;
            private bool _mustStay;
            private bool _gapless;
            private int _dropped;
            // Answers since a drag came into contact in which nothing showed, or -1.
            private int _blind = -1;
            // What the running job looks at.
            private (bool Touching, bool Valid, bool Judging, int Age, int Delay, int Revision) _look;

            internal int Refused { get; private set; }
            internal int Gripped { get; private set; }
            internal int Faded { get; private set; }
            internal IEnumerable<string> Faults => _faults.Keys;
            internal string Summary => $"{Refused} refusals and {Gripped} drags shown, {Faded} fades\n" +
                string.Join("\n", _faults.Select(fault => $"{fault.Key}: {fault.Value.Times} times, first {fault.Value.First}"));

            private int Tank => _yard.Draft.Blueprint.Parts.Count - 1;
            private int Part => _wings ? 1 : Tank;
            private Vector3 Place => _yard.Draft.Blueprint.Parts[Part].Position;
            private Vector3[] Places => _wings ? WingPlaces : TankPlaces;
            private int Revision => _yard.Draft.Revision;
            private bool InHand => Get<bool>(_yard, "_holding") && Get<bool>(_yard, "_moved") && Get<int>(_yard, "_selected") >= 0;

            internal GhostPlay(Shipyard yard, VisualElement tag)
            {
                (_yard, _tag) = (yard, tag);
                _ghost = Get<PanelGhost>(yard, "_ghost");
            }

            internal void Run(int sets, bool wings, int frames)
            {
                WithAWorkerHeldUp(() => Play(sets, wings, frames));
            }

            // All in one go, so that the worker is free again whatever happens.
            internal void WithAWorkerHeldUp(System.Action play)
            {
                HoldUp.Go = false;
                HoldUp.Held = 0;
                _blocker = new HoldUp().Schedule(1, 1);
                JobHandle.ScheduleBatchedJobs();
                try
                {
                    Assert.IsTrue(SpinWait.SpinUntil(() => HoldUp.Held > 0, 60000), "A worker is free");
                    play();
                }
                finally
                {
                    HoldUp.Go = true;
                    _blocker.Complete();
                }
            }

            // Opens the design with nothing in contact.
            internal void Begin(int sets, bool wings)
            {
                LetGo();
                (_sets, _wings) = (sets, wings);
                Load(Places[3]);
                _undos = 0;
            }

            private void Play(int sets, bool wings, int frames)
            {
                Begin(sets, wings);
                var clear = Blocked(Design(Places[3]));
                _tangled = clear.Contains(true);
                foreach (var place in Places)
                {
                    // In the clear the tank makes no difference on any side, and the wings in hand have both sides free.
                    var with = Blocked(Design(place));
                    var fits = wings ? with.Take(2).Contains(true) == Touches(place) : Touches(place) ? with.Contains(true) : with.SequenceEqual(clear);
                    Assert.IsTrue(fits, $"{sets} sets of wings, {(wings ? "one" : "tank")} at {place}");
                }
                Set(_yard, "_selected", -1);
                Wait(60);
                for (var end = _frame + frames; _frame < end;)
                {
                    Act();
                }
                LetGo();
            }

            private void Act()
            {
                switch (_random.NextInt(12))
                {
                    case < 4:
                        Carry(_random.NextInt(3) > 0, _random.NextInt(1, 30));
                        if (_random.NextInt(3) == 0)
                        {
                            // As players do: let go, look, and launch.
                            LetGo();
                            Wait(_random.NextInt(20, 70));
                            LaunchAndGoOn();
                        }
                        break;
                    case 4:
                        // In hand, maybe without having moved.
                        PickUp();
                        Move();
                        Wait(_random.NextInt(1, 70));
                        break;
                    case 5:
                        LetGo();
                        break;
                    case 6:
                        LetGo();
                        Wait(_random.NextInt(1, 80));
                        break;
                    case < 10:
                        LaunchAndGoOn();
                        break;
                    case 10:
                        LetGo();
                        if (_undos > 0 && _random.NextBool())
                        {
                            _undos--;
                            _yard.Draft.Undo();
                            Set(_yard, "_selected", -1);
                            Call("Reshape");
                        }
                        else
                        {
                            Open(Places[_random.NextInt(Places.Length)]);
                        }
                        Wait(_random.NextInt(3));
                        break;
                    default:
                        LetGo();
                        // Nothing, a set of wings or the tank. The hull is never selected.
                        var selected = _random.NextInt(Tank + 1);
                        Set(_yard, "_selected", selected == 0 ? -1 : selected);
                        Wait(_random.NextInt(1, 10));
                        break;
                }
            }

            // Now and then the space goes, and only the stripes stay. Often the part is moved before the answer is there.
            private void LaunchAndGoOn()
            {
                Launch();
                switch (_random.NextInt(8))
                {
                    case 0:
                        Wait(280);
                        break;
                    case < 4:
                        Carry(_random.NextBool(), _random.NextInt(1, 30));
                        break;
                    case < 6:
                        Wait(_random.NextInt(1, 40));
                        break;
                }
            }

            private void Carry(bool contact, int frames)
            {
                for (PickUp(); frames > 0; frames--)
                {
                    if (_random.NextInt(5) > 0)
                    {
                        MoveTo(Places[_random.NextInt(3) + (contact ? 0 : 3)]);
                    }
                    Frame();
                }
            }

            internal void MoveTo(Vector3 place)
            {
                PickUp();
                _yard.Draft.Place(Part, place, Quaternion.identity);
                Move();
                Call("Reshape");
            }

            private void Move()
            {
                Set(_yard, "_moved", true);
                Set(_yard, "_carried", true);
            }

            private void PickUp()
            {
                if (!Get<bool>(_yard, "_holding"))
                {
                    _yard.Draft.Begin();
                    Set(_yard, "_selected", Part);
                    Set(_yard, "_holding", true);
                    Set(_yard, "_moved", false);
                    Set(_yard, "_carried", false);
                }
            }

            private void LetGo()
            {
                if (Get<bool>(_yard, "_holding"))
                {
                    _undos += _yard.Draft.End() ? 1 : 0;
                    Set(_yard, "_holding", false);
                    Set(_yard, "_moved", false);
                }
                _gapless = false;
                _blind = -1;
            }

            private void Open(Vector3 place)
            {
                _undos += place != Place ? 1 : 0;
                Load(place);
            }

            private void Load(Vector3 place)
            {
                _yard.Draft.Load(Design(place));
                Set(_yard, "_selected", -1);
                Call("Reshape");
            }

            private void Launch()
            {
                LetGo();
                if (!Touches(Place) && !_tangled)
                {
                    return;
                }
                Notice(false);
                var busy = Get<bool>(_ghost, "_busy");
                Call("ShowBlockedPanels");
                // Whatever still runs is not about the refusal, and the drag is over.
                _look.Valid = false;
                _dropped = 0;
                (_launched, _launchFrame) = (Revision, _frame);
                Started(!busy);
            }

            private void Wait(int frames)
            {
                for (; frames > 0; frames--)
                {
                    Frame();
                }
            }

            private void Frame()
            {
                _frame++;
                var busy = Get<bool>(_ghost, "_busy");
                var done = busy && _look.Age++ >= _look.Delay;
                var (space, mark) = (Get<float>(_ghost, "_shown"), Get<float>(_ghost, "_marked"));
                Advance(done);

                var changed = Revision != _seen;
                Notice(InHand);
                var refusal = done && Answer();
                Started(done || !busy);
                if (InHand && !changed && _confirmed == Revision)
                {
                    Allow(Linger, Linger);
                }
                if (_launched == Revision && _confirmed == Revision)
                {
                    // Refused again, or right after a drag. The contact is known already, but the space has its time.
                    _markAllowed = math.max(_markAllowed, _now + Tick);
                }
                Judge("space", space, Get<float>(_ghost, "_shown"), _spaceAllowed);
                Judge("stripes", mark, Get<float>(_ghost, "_marked"), _markAllowed);
                Demand(mark, Get<float>(_ghost, "_marked"), refusal);
                Find(done, Get<float>(_ghost, "_marked") > 0);
            }

            // Every side has its turn within as many answers as there are sides. Another one may have been on its way before,
            // and three in a row may be dropped.
            private void Find(bool done, bool shows)
            {
                if (_blind < 0)
                {
                    return;
                }
                _blind = shows ? 0 : _blind + (done ? 1 : 0);
                if (_blind > 2 * (_wings ? 1 : _sets) + 4)
                {
                    Fault("contact in a steady drag does not show");
                    _blind = 0;
                }
            }

            // One frame of the yard. A job that still runs is either done in it or not.
            internal void Advance(bool done)
            {
                _now += Tick;
                var running = Get<JobHandle>(_ghost, "_running");
                var late = Get<bool>(_ghost, "_busy") && !done;
                if (late)
                {
                    Set(_ghost, "_running", _blocker);
                }
                else
                {
                    running.Complete();
                }
                try
                {
                    Call("ShowPanelSpace", _now, Tick);
                }
                finally
                {
                    if (late)
                    {
                        Set(_ghost, "_running", running);
                    }
                }
                Call("ShowTag");
            }

            // The design may be another one than in the last frame.
            private void Notice(bool inHand)
            {
                if (Revision == _seen)
                {
                    return;
                }
                _seen = Revision;
                var last = _now - Tick + (inHand ? Linger : 0);
                _markAllowed = math.min(_markAllowed, last);
                _spaceAllowed = math.min(_spaceAllowed, last);
                _gapless = inHand && (_gapless || _mustStay) && Touches(Place);
                _mustStay = false;
                // In a drag an older answer can still count, but never one about a refusal.
                _look.Valid &= inHand && !_look.Judging;
                _dropped = inHand ? _dropped : 0;
                _blind = inHand && Touches(Place) ? math.max(_blind, 0) : -1;
            }

            // Whether a refusal was confirmed.
            private bool Answer()
            {
                if (!_look.Valid)
                {
                    return false;
                }
                _look.Valid = false;
                // About where the part was before. Only the fourth in a row may say something.
                if (_look.Revision != Revision && _dropped < 3)
                {
                    _dropped++;
                    return false;
                }
                _dropped = 0;
                if (!(_look.Touching || (_look.Judging && _tangled)))
                {
                    // It was in the clear a moment ago, so the stripes may go until the next answer.
                    _gapless = false;
                    return false;
                }
                _confirmed = _look.Revision;
                Allow(_look.Judging ? float.PositiveInfinity : Linger, _look.Judging ? 4 : Linger);
                return _look.Judging;
            }

            private void Allow(float mark, float space)
            {
                _markAllowed = math.max(_markAllowed, _now + mark);
                _spaceAllowed = math.max(_spaceAllowed, _now + space);
            }

            private void Started(bool free)
            {
                if (free && Get<bool>(_ghost, "_busy"))
                {
                    _look = (Touches(Place), true, _launched == Revision, 0, _random.NextInt(5), Revision);
                }
            }

            private void Judge(string what, float before, float after, float allowed)
            {
                // Out of time it only fades, at the usual pace.
                if (_now > allowed + Tick && after > math.max(before - Tick / 0.25f, 0) + Slack)
                {
                    Fault(before <= 0 ? $"{what} without a reason" : $"{what} longer than its reason");
                }
                Faded += what == "stripes" && before > 0 && after <= 0 ? 1 : 0;
            }

            private void Demand(float before, float after, bool refusal)
            {
                var contact = Touches(Place);
                if ((_mustStay || _gapless) && after < before - Slack)
                {
                    Fault(_mustStay ? "stripes of a refusal go" : "gap in a drag that blocks");
                    _gapless = _mustStay = false;
                }
                // Not on the way out from before, with the answer to come from the next job.
                if (refusal && after > 0 && after >= before)
                {
                    Refused += _mustStay ? 0 : 1;
                    _mustStay = true;
                }
                if (_launched == Revision && _frame == _launchFrame + Patience && after < 1)
                {
                    Fault("refusal does not show");
                }
                if (InHand && contact && after > before && !_mustStay)
                {
                    Gripped += _gapless ? 0 : 1;
                    _gapless = true;
                }
                var carried = Get<bool>(_yard, "_holding") && Get<bool>(_yard, "_carried");
                if (Get<int>(_yard, "_selected") >= 0 && _tag.style.display.value == DisplayStyle.None != (after > 0 || carried))
                {
                    Fault("label does not go with the stripes and the hand");
                }
            }

            private void Fault(string what)
            {
                var first = _faults.TryGetValue(what, out var known) ? known.First
                    : $"with {_sets} sets of wings, one of them in hand {_wings}, in frame {_frame}, in hand {InHand}, touching {Touches(Place)}, refused {_launched == Revision}";
                _faults[what] = (known.Times + 1, first);
            }

            private static bool Touches(Vector3 place)
            {
                return math.abs(place.z) > 1;
            }

            private ShipBlueprint Design(Vector3 place)
            {
                // Hull, sets of wings, tank. The first set is the one in hand.
                var design = WithTank(_wings ? new Vector3(0, 0, 5) : place, ClayJoin.Soft);
                design.Parts.RemoveRange(1, design.Parts.Count - 2);
                for (var i = _wings ? 1 : 0; i < _sets; i++)
                {
                    design.Parts.Insert(1, ShipLaunchTests.Part(ShipClay.Wings, Vector3.zero, Quaternion.Euler(0, 0, 1 + 6f * i / 13)));
                }
                if (_wings)
                {
                    design.Parts.Insert(1, ShipLaunchTests.Part(ShipClay.Wings, place, Quaternion.identity));
                }
                return design;
            }

            // What the launch check says about the panels on every side.
            private static bool[] Blocked(ShipBlueprint design)
            {
                var clearance = new WingClearance { Field = ShipClay.Build(design) };
                foreach (var part in design.Parts.Where(part => part.Id == ShipClay.Wings))
                {
                    clearance.Wings.Add(ShipClay.Mount(part));
                }
                return Enumerable.Range(0, 2 * clearance.Wings.Length).Select(clearance.Hits).ToArray();
            }

            private void Call(string method, params object[] arguments)
            {
                typeof(Shipyard).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_yard, arguments);
            }

            private static T Get<T>(object from, string name)
            {
                return (T)from.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(from);
            }

            private static void Set(object on, string name, object value)
            {
                on.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(on, value);
            }
        }
    }
}
