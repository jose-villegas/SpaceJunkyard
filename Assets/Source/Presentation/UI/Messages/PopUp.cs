using System;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;
using Application = UnityEngine.Device.Application;
using PointerType = UnityEngine.UIElements.PointerType;

namespace SpaceJunkyard.Presentation.UI.Messages
{
    // One message on its own piece of clay, for everything that pops up: how it comes and goes, how long it stays, and how
    // a finger or the mouse sends it away. Whoever shows it gives it its place, and hears why it left.
    //
    // It keeps only its swipe and its x. Every other touch goes on to what lies below it.
    internal sealed class PopUp : VisualElement
    {
        internal const float ComingSeconds = 0.22f;
        internal const float LeavingSeconds = 0.17f;
        // How long the green tick shows before it leaves.
        internal const float DoneSeconds = 0.7f;
        // A slower frame does not skip the way in or out.
        private const float LongestFrame = 0.05f;
        private const float FadeSeconds = 0.15f;
        private const float SpringSeconds = 0.18f;
        // Between its place and where it is out of sight, beside its own size.
        private const float Beyond = 24;
        // How far a finger goes before it is clear what it wants.
        private const float Slop = 8;
        // Far enough to send it away, or fast enough in points per second.
        private const float FarUp = 16;
        private const float FarAside = 64;
        private const float Fast = 500;
        // A finger that rests this long before it lifts throws nothing.
        private const float RestSeconds = 0.09f;

        // Upwards, as the panel counts from its top.
        internal static readonly Vector2 Top = new(0, -1);

        private readonly MessageRow _row;
        private readonly Button _out = new() { name = "pop-up-out", focusable = false, pickingMode = PickingMode.Ignore };
        private readonly MessageTime _time = new();
        private readonly IVisualElementScheduledItem _frames;
        private Label _heading;
        private VisualElement _root;
        private double _last;
        private Stage _stage;
        // Shown as soon as the one before it is out of sight.
        private (MessageLevel Level, string Words, string Value, string Heading) _next;
        private bool _replacing;
        private bool _atOnce;
        private (bool Strays, bool Stands) _told;

        // The way it is on, from where to where, and how much of it can be seen at both ends.
        private (Vector2 At, float Seen) _from;
        private (Vector2 At, float Seen) _to;
        private (Vector2 At, float Seen) _now;
        private float _gone;
        private float _length;

        private int _finger = -1;
        // Landed while another was on the message.
        private int _second = -1;
        // The touch screen has reported the finger as down, so it can also tell when it is not any more.
        private bool _felt;
        private Pull _pull;
        private bool _aside;
        private Vector2 _landed;
        // Where the message was when the finger began to pull it.
        private Vector2 _caught;
        private Vector2 _position;
        private float _speed;
        private double _moved;

        // Once for every message, as soon as it is clear.
        internal event Action<MessageEnd> Left;
        // It has its new words and starts now: the moment to give it its place and edge. Before that the last message may
        // still be leaving from there.
        internal event Action Comes;
        // It strays from its place or is back, or it stands there or no longer.
        internal event Action Moved;

        // The side it comes from and leaves to.
        internal Vector2 Edge { get; set; } = Top;
        // In a list, up and down scroll.
        internal bool OnlySideways { get; set; }
        // Whether there is something to scroll now.
        internal Func<bool> ListScrolls { private get; set; }
        // Between other controls, it fades in its place and still accepts a swipe.
        internal bool InPlace { get; set; }

        // Phones and tablets have fingers instead, which swipe a message away.
        internal static bool UnderAMouse => !Application.isMobilePlatform;

        // Room for an x that shows under the mouse. Not for fingers, and not for the name of a button.
        internal bool Closable
        {
            set => EnableInClassList("closable", value);
        }

        // Its time stands still for as long as whoever shows it says so.
        internal bool Kept { get; set; }

        // There, on its way in, or about to be.
        internal bool Shown => _stage is Stage.MakingRoom or Stage.Coming or Stage.Standing;
        // On its way in or out, or under a finger that pulls it.
        internal bool Strays => _stage != Stage.Away && _now.At != Vector2.zero;
        // It has its place, also with its green tick.
        internal bool Stands => _stage is not (Stage.Away or Stage.Leaving);
        // Until its reason is gone. Only such a message has a handle.
        internal bool Lasts => Shown && _time.Lasts;
        internal bool Held => _time.Held;
        // Until it leaves by itself, if nobody holds it.
        internal double SecondsLeft => Math.Max(_time.Left, _row.Unseen);
        // With its whole screen. Whoever hears that it left changes no looks then: Unity would begin a transition on an
        // element that is leaving, and never end it.
        internal bool OffScreen => _root == null;
        // It asks for frames only while there is something to see.
        internal bool Running => _frames.isActive;
        private bool Fades => UiMotion.Reduced || InPlace;

        // On one line, words that are too long run instead of wrapping.
        internal PopUp(bool oneLine = false, bool receipt = false)
        {
            _row = new MessageRow(oneLine, receipt) { pickingMode = PickingMode.Ignore };
            AddToClassList("pop-up");
            usageHints = UsageHints.DynamicTransform;
            _row.Query().ForEach(part => part.pickingMode = PickingMode.Ignore);
            Add(_row);
            var handle = new VisualElement { pickingMode = PickingMode.Ignore };
            handle.AddToClassList("handle");
            Add(handle);
            _out.AddToClassList("out");
            _out.AddToClassList(ButtonRole.Plain);
            _out.clicked += () => Leave(MessageEnd.SentAway);
            var tick = new VisualElement { pickingMode = PickingMode.Ignore };
            tick.AddToClassList("tick");
            _row.Q(className: "mark").Add(tick);
            Add(_out);
            _frames = schedule.Execute(Frame).Every(0);
            Hide();

            // The keys stay with what had them.
            RegisterCallback<PointerDownEvent>(evt => focusController.IgnoreEvent(evt), TrickleDown.TrickleDown);
            RegisterCallback<PointerDownEvent>(Land);
            RegisterCallback<PointerMoveEvent>(Follow);
            RegisterCallback<PointerUpEvent>(Lift);
            RegisterCallback<PointerCancelEvent>(evt => Lose(evt.pointerId));
            RegisterCallback<PointerCaptureOutEvent>(evt => Lose(evt.pointerId));
            RegisterCallback<PointerEnterEvent>(evt =>
            {
                if (!OffScreen && evt.pointerType != PointerType.touch)
                {
                    ShowOut(true);
                }
            });
            RegisterCallback<PointerLeaveEvent>(evt =>
            {
                if (!OffScreen && evt.pointerType != PointerType.touch)
                {
                    _time.Held = false;
                    ShowOut(false);
                }
            });
            RegisterCallback<WheelEvent>(PassOn);
            RegisterCallback<AttachToPanelEvent>(evt =>
            {
                _root = evt.destinationPanel.visualTree;
                _root.RegisterCallback<PointerDownEvent>(HearOthers, TrickleDown.TrickleDown);
                ShowOut(false);
                if (_stage == Stage.Away)
                {
                    pickingMode = PickingMode.Ignore;
                    style.display = DisplayStyle.None;
                }
                ClayFaces.Dress(this);
            });
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                _root?.UnregisterCallback<PointerDownEvent>(HearOthers, TrickleDown.TrickleDown);
                _root = null;
                // A style change here can start a transition after Unity has cancelled the last one.
                var notify = Shown;
                LetGo();
                _second = -1;
                Kept = false;
                Stop();
                if (notify)
                {
                    Left?.Invoke(MessageEnd.Aside);
                }
            });
        }

        // Says whether it is shown: only an error takes the place of one that stays until its reason is gone, and none can
        // come in between while one takes the place of another. At once, it does not travel to its place.
        internal bool Show(MessageLevel level, string words, bool stays = false, bool readAloud = false, string value = "",
            bool atOnce = false, double? remaining = null, string heading = "")
        {
            if (_replacing || Lasts && level != MessageLevel.Error)
            {
                return false;
            }
            _replacing = true;
            try
            {
                Leave(MessageEnd.Replaced);
            }
            finally
            {
                _replacing = false;
            }
            _next = (level, words, value, heading);
            _atOnce = atOnce;
            Kept = false;
            _time.Start(level, heading + words + value, readAloud, stays, remaining);
            if (_stage == Stage.Ticked)
            {
                GoAway(Edge);
            }
            // What can still be seen goes on leaving, however many come meanwhile.
            if (_stage == Stage.Leaving)
            {
                _stage = Stage.MakingRoom;
            }
            else
            {
                Come();
            }
            return true;
        }

        // The same message in another language. It keeps its time.
        internal void Reword(string words, string value = "", string heading = "")
        {
            if (!Shown)
            {
                return;
            }
            _next = (_next.Level, words, value, heading);
            if (_stage != Stage.MakingRoom)
            {
                Write();
            }
        }

        internal void Extend()
        {
            _time.Extend();
        }

        // What it says was done shows as a green tick first.
        internal void Leave(MessageEnd why, bool atOnce = false)
        {
            End(why, atOnce, Edge);
        }

        // Real time, also while the game runs faster or stands still.
        internal void Pass(double seconds)
        {
            if (_stage == Stage.Away)
            {
                return;
            }
            if (_length <= 0 && _stage == Stage.Coming)
            {
                if (!(layout.width > 0))
                {
                    return;
                }
                if (_atOnce)
                {
                    Put((Vector2.zero, 1));
                    _stage = Stage.Standing;
                }
                else
                {
                    Put((Fades ? Vector2.zero : OutOfSight(Edge), Fades ? 0 : 1));
                    Go((Vector2.zero, 1), Fades ? FadeSeconds : ComingSeconds);
                }
            }
            Travel(Mathf.Clamp((float)seconds, 0, LongestFrame));
            if (Shown && _stage != Stage.MakingRoom && !Kept && !Held)
            {
                Stand(seconds);
            }
        }

        private void Stand(double seconds)
        {
            _time.Pass(seconds);
            _row.Run(Mathf.Clamp((float)seconds, 0, LongestFrame), _time.Over);
            // Words that run may need longer than it takes to read them.
            if (_time.Over && _row.SeenWhole)
            {
                Leave(MessageEnd.Over);
            }
        }

        private void Write()
        {
            _row.Show(_next.Level, _next.Words, _next.Value);
            if (_heading == null && _next.Heading.Length > 0)
            {
                _heading = new Label { pickingMode = PickingMode.Ignore, enableRichText = false };
                _heading.AddToClassList("heading");
                _row.Insert(0, _heading);
            }
            if (_heading != null)
            {
                _heading.text = _next.Heading;
                _heading.style.display = _next.Heading.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void Come()
        {
            Write();
            EnableInClassList("lasts", _time.Lasts);
            RemoveFromClassList("done");
            pickingMode = PickingMode.Position;
            style.display = DisplayStyle.Flex;
            // It starts to move once it has a size.
            _stage = Stage.Coming;
            _length = 0;
            Put((Vector2.zero, 0));
            _last = Time.realtimeSinceStartupAsDouble;
            _frames.Resume();
            Comes?.Invoke();
        }

        private void End(MessageEnd why, bool atOnce, Vector2 side)
        {
            if (!Shown)
            {
                if (atOnce && _stage != Stage.Away)
                {
                    Hide();
                }
                return;
            }
            var finger = _pull == Pull.Unclear ? _finger : -1;
            LetGo();
            pickingMode = PickingMode.Ignore;
            ShowOut(false);
            // Before its first frame nobody has seen it.
            if (atOnce || _stage == Stage.Coming && _length <= 0)
            {
                Hide();
            }
            else if (_stage == Stage.MakingRoom)
            {
                _stage = Stage.Leaving;
            }
            else if (why == MessageEnd.Done)
            {
                AddToClassList("done");
                _stage = Stage.Ticked;
                Go((Vector2.zero, 1), DoneSeconds);
            }
            else
            {
                GoAway(side);
            }
            Left?.Invoke(why);
            // Whoever just wanted to tap what lies below still does.
            if (finger >= 0)
            {
                GiveBelow(finger, _landed, false);
            }
        }

        // The x is there only under the mouse. A finger could not see it.
        private void ShowOut(bool on)
        {
            EnableInClassList("mouse", on);
            _out.pickingMode = on ? PickingMode.Position : PickingMode.Ignore;
        }

        private void Frame()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var passed = now - _last;
            _last = now;
            DropLost();
            Pass(passed);
        }

        // The end of a touch can get lost, for example while the game is out of focus. The message must not wait for it.
        private void DropLost()
        {
            if (_finger < 0)
            {
                return;
            }
            if (ViewHands.IsDown(_finger))
            {
                _felt = true;
            }
            else if (_felt)
            {
                Lose(_finger);
            }
        }

        private void Travel(float seconds)
        {
            if (_pull == Pull.Along)
            {
                // Caught while it faded in.
                Put((_now.At, Mathf.MoveTowards(_now.Seen, 1, seconds / FadeSeconds)));
                return;
            }
            if (_length <= 0)
            {
                return;
            }
            _gone += seconds;
            var part = Mathf.Clamp01(_gone / _length);
            // It slows down as it arrives, and speeds up as it leaves.
            var eased = _stage is Stage.Leaving or Stage.MakingRoom ? part * part : 1 - Mathf.Pow(1 - part, 3);
            Put((Vector2.Lerp(_from.At, _to.At, eased), Mathf.Lerp(_from.Seen, _to.Seen, eased)));
            if (part < 1)
            {
                return;
            }
            _length = 0;
            switch (_stage)
            {
                case Stage.Coming:
                    _stage = Stage.Standing;
                    break;
                case Stage.Ticked:
                    GoAway(Edge);
                    break;
                case Stage.MakingRoom:
                    Come();
                    break;
                case Stage.Leaving:
                    Hide();
                    break;
            }
        }

        private void GoAway(Vector2 side)
        {
            _stage = Stage.Leaving;
            if (Fades)
            {
                Go((_now.At, 0), FadeSeconds);
            }
            else
            {
                // Straight on from where it is.
                Go((OutOfSight(side) + (side.x == 0 ? new Vector2(_now.At.x, 0) : new Vector2(0, _now.At.y)), 1), LeavingSeconds);
            }
        }

        private void Go((Vector2, float) to, float seconds)
        {
            (_from, _to, _gone, _length) = (_now, to, 0, seconds);
        }

        private void Put((Vector2 At, float Seen) now)
        {
            _now = now;
            if (!InPlace)
            {
                style.translate = new Translate(now.At.x, now.At.y);
            }
            style.opacity = now.Seen;
            TellMoved();
        }

        private void TellMoved()
        {
            if (_told != (Strays, Stands))
            {
                _told = (Strays, Stands);
                Moved?.Invoke();
            }
        }

        private Vector2 OutOfSight(Vector2 side)
        {
            return Vector2.Scale(side, layout.size + Beyond * Vector2.one);
        }

        private void Hide()
        {
            Stop();
            style.display = DisplayStyle.None;
            TellMoved();
        }

        private void Stop()
        {
            _stage = Stage.Away;
            _length = 0;
            _frames.Pause();
        }

        private void Land(PointerDownEvent evt)
        {
            if (!Shown || evt.target != this)
            {
                return;
            }
            evt.StopPropagation();
            if (evt.pointerType != PointerType.touch || evt.pointerId == _second || IsSecond(evt.pointerId))
            {
                using var press = PointerDownEvent.GetPooled(evt);
                SendBelow(press, evt.position);
                return;
            }
            _finger = evt.pointerId;
            _felt = false;
            _pull = Pull.Unclear;
            _landed = _position = evt.position;
            _speed = 0;
            _moved = Time.realtimeSinceStartupAsDouble;
            _time.Held = true;
            this.CapturePointer(_finger);
        }

        // Whether something else holds another finger already, such as the ship that is being turned.
        private bool IsSecond(int finger)
        {
            for (var i = 0; i < PointerId.touchPointerCount; i++)
            {
                var other = PointerId.touchPointerIdBase + i;
                if (other != finger && panel.GetCapturingElement(other) is { } holder && holder != this)
                {
                    return true;
                }
            }
            return false;
        }

        // Two fingers are always for the game, so it gets the first one as well.
        private void HearOthers(PointerDownEvent evt)
        {
            _second = -1;
            if (_finger >= 0 && evt.pointerId != _finger && evt.pointerType == PointerType.touch)
            {
                _second = evt.pointerId;
                var from = _pull == Pull.Along ? _position : _landed;
                SpringBack();
                HandOn(from, false);
            }
        }

        private void Follow(PointerMoveEvent evt)
        {
            if (evt.pointerType != PointerType.touch)
            {
                // A mouse that only lies where the message happens to come does not hold it.
                _time.Held |= Shown && evt.deltaPosition != Vector3.zero;
                ShowOut(Shown);
                return;
            }
            if (evt.pointerId != _finger || _pull == Pull.OfTheList)
            {
                return;
            }
            Vector2 position = evt.position;
            var way = position - _landed;
            if (_pull == Pull.Unclear)
            {
                if (way.magnitude <= Slop)
                {
                    return;
                }
                var sideways = Mathf.Abs(way.x) > Mathf.Abs(way.y);
                if (!sideways && (OnlySideways || way.y > 0))
                {
                    LeaveToOthers();
                    return;
                }
                _pull = Pull.Along;
                _length = 0;
                _stage = Stage.Standing;
                _aside = sideways;
                _caught = _now.At;
            }
            // Unity's list listens on the message after it, and would take a finger that drifts up or down on its way.
            evt.StopImmediatePropagation();
            var now = Time.realtimeSinceStartupAsDouble;
            if (now > _moved)
            {
                var step = _aside ? position.x - _position.x : position.y - _position.y;
                _speed = 0.4f * _speed + 0.6f * step / (float)(now - _moved);
                _moved = now;
            }
            _position = position;
            if (!InPlace)
            {
                var at = _caught + (_aside ? new Vector2(way.x, 0) : new Vector2(0, way.y));
                Put((new Vector2(at.x, Mathf.Min(at.y, Mathf.Max(_caught.y, 0))), _now.Seen));
            }
        }

        private void Lift(PointerUpEvent evt)
        {
            if (evt.pointerId != _finger)
            {
                return;
            }
            if (_pull == Pull.Unclear)
            {
                HandOn(_landed, true);
                return;
            }
            if (_pull == Pull.OfTheList)
            {
                LetGo();
                return;
            }
            var move = InPlace ? _position - _landed : _now.At - _caught;
            var way = _aside ? move.x : Mathf.Min(move.y, 0);
            var toward = Mathf.Sign(way);
            var speed = Time.realtimeSinceStartupAsDouble - _moved > RestSeconds ? 0 : _speed * toward;
            // Far or fast enough, and not on its way back.
            if (way == 0 || speed < -50 || speed < Fast && Mathf.Abs(way) < (_aside ? FarAside : FarUp))
            {
                SpringBack();
                LetGo();
                return;
            }
            End(MessageEnd.SentAway, false, _aside ? new Vector2(toward, 0) : Top);
        }

        // The system took the finger, for example for a notification shade.
        private void Lose(int pointer)
        {
            if (pointer == _finger)
            {
                SpringBack();
                LetGo();
            }
        }

        private void SpringBack()
        {
            if (_pull != Pull.Along)
            {
                return;
            }
            _pull = Pull.Unclear;
            if (UiMotion.Reduced)
            {
                Put((Vector2.zero, _now.Seen));
            }
            Go((Vector2.zero, 1), SpringSeconds);
        }

        private void LetGo()
        {
            var finger = _finger;
            _finger = -1;
            _pull = Pull.Unclear;
            _time.Held = false;
            if (finger >= 0)
            {
                this.ReleasePointer(finger);
            }
        }

        // A list that scrolls hears the finger as well and takes it by itself. Handed on, it would be lost: Unity tells the list
        // last that the message let go of it. At its end the list never takes it, and that is no tap either.
        private void LeaveToOthers()
        {
            if (ListScrolls?.Invoke() == true)
            {
                _pull = Pull.OfTheList;
            }
            else
            {
                HandOn(_landed, false);
            }
        }

        // What lies below gets the finger as if it had just landed there.
        private void HandOn(Vector2 from, bool lifted)
        {
            var finger = _finger;
            LetGo();
            GiveBelow(finger, from, lifted);
        }

        private void GiveBelow(int finger, Vector2 from, bool lifted)
        {
            if (panel == null)
            {
                return;
            }
            var touch = new Touch { fingerId = finger - PointerId.touchPointerIdBase, position = from, rawPosition = from, tapCount = 1 };
            touch.phase = TouchPhase.Began;
            using (var down = PointerDownEvent.GetPooled(touch))
            {
                SendBelow(down, from);
            }
            if (lifted)
            {
                touch.phase = TouchPhase.Ended;
                using var up = PointerUpEvent.GetPooled(touch);
                SendBelow(up, from);
            }
        }

        private void PassOn(WheelEvent evt)
        {
            evt.StopPropagation();
            using var wheel = WheelEvent.GetPooled(new Event
            {
                type = EventType.ScrollWheel, mousePosition = evt.mousePosition, delta = evt.delta, modifiers = evt.modifiers
            });
            SendBelow(wheel, evt.mousePosition);
        }

        private void SendBelow(EventBase evt, Vector2 at)
        {
            var (own, close) = (pickingMode, _out.pickingMode);
            pickingMode = _out.pickingMode = PickingMode.Ignore;
            var below = panel.Pick(at);
            (pickingMode, _out.pickingMode) = (own, close);
            if (below != null)
            {
                evt.target = below;
                below.SendEvent(evt);
            }
        }

        private enum Stage
        {
            Away,
            // The one before it is still leaving.
            MakingRoom,
            Coming,
            Standing,
            // Shows its green tick.
            Ticked,
            Leaving
        }

        private enum Pull
        {
            Unclear,
            // The message follows the finger.
            Along,
            // The finger goes up or down, which scrolls.
            OfTheList
        }
    }
}
