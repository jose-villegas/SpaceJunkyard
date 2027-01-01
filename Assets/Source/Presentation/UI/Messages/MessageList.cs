using System;
using System.Collections.Generic;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Messages
{
    // Messages about what a panel shows, right on top of it: one line each beside their icon, the most important at the
    // bottom. A line leaves by itself or is sent away. What it is about still counts on the icon until it ends, and a tap on
    // the icon brings the line back.
    internal sealed class MessageList : IDisposable
    {
        // As high as the icon, and what lies between two lines and below the list. Salvage.uss has the same.
        private const float Row = 48;
        private const float Gap = 4;
        private const float Below = 6;
        // What one line or the icon takes from whatever is below.
        private const float Room = Row + Below;
        // The most of the height of the screen that the lines take.
        private const float Share = 0.4f;
        // How far the shadow of a line reaches to each side, in points, and a little more for rounding to pixels.
        private const float ShadowLeft = 15;
        private const float ShadowTop = 10;
        private const float ShadowRight = 18;
        private const float ShadowBottom = 22;
        // How far the layout rounds a height, and a little more for the sum.
        private const float OnePixel = 1.1f;
        private const long FadeMilliseconds = 200;
        // Longer than one frame, and shorter than anyone needs to do something.
        private const long AtOnceMilliseconds = 100;

        private readonly VisualElement _panel;
        private readonly SafeArea _area;
        private readonly IconToggle _toggle;
        private readonly PanelBadge _badge;
        private readonly ScrollView _rows;
        private readonly VisualElement _stack;
        // The most important first.
        private readonly List<Line> _lines = new();
        private readonly IVisualElementScheduledItem _gone;
        private readonly IVisualElementScheduledItem _scroll;
        private readonly IVisualElementScheduledItem _moveAgain;
        private Line _latest;
        private bool _tight;
        private bool _shut;
        private bool _lends;
        private bool _closed;
        // A finger or the wheel scrolled the list. Only a new warning or error moves it again, and no receipt.
        private bool _byHand;
        private bool _dragged;
        private bool _scrolls;
        private float _before;
        // What comes now belongs to what the panel just changed to.
        private bool _atOnce;

        // A line came, by itself or because the player asked for it.
        internal event Action Came;
        // It may need more or less room.
        internal event Action Changed;

        // The height it takes from the panel below with only its icon or a single line, and with all of its lines.
        internal float Least { get; private set; }
        internal float Wanted => Least > 0 ? Mathf.Max(Row, Mathf.Min(Most, Content - Gap)) + Below : 0;

        // The same with only its highest line, which may have words in two rows. One that waits for room counts too.
        internal float Fewest => TightHeight() - Gap + Below;

        // Only one line in sight, and the others scroll. Without news that is the most important one.
        internal bool Tight
        {
            set
            {
                if (_tight != value)
                {
                    _tight = value;
                    if (value && !_byHand)
                    {
                        _latest ??= _lines.Find(line => line.Shown);
                    }
                    Arrange();
                }
            }
        }

        // Without any room for it. What comes or is there waits, and has its full time once it is back.
        internal bool Shut
        {
            set
            {
                if (_shut == value)
                {
                    return;
                }
                _shut = value;
                foreach (var line in _lines)
                {
                    if (value)
                    {
                        line.Wait();
                    }
                    else
                    {
                        line.GoOn();
                    }
                }
                Follow();
            }
        }

        // A line made room for the answer to a tap, so nothing else may take that room yet.
        internal bool Lends
        {
            get => _lends;
            set
            {
                if (_lends != value)
                {
                    _lends = value;
                    Changed?.Invoke();
                }
            }
        }

        // There is something to read now, or there would be with some room.
        internal bool Speaks => _lends || _lines.Exists(line => line.Shown || line.Waits);

        private float Most => Mathf.Max(Row, Share * _area.layout.height);
        // Of all lines once they stand, also while one opens or closes. Not from the layout: that rounds the height to pixels by where
        // the lines are, which is up to the limit that follows from this, so the two would change each other without end.
        private float Content
        {
            get
            {
                var height = 0f;
                foreach (var line in _lines)
                {
                    height += line.Takes ? line.Footprint : 0;
                }
                return height;
            }
        }

        internal MessageList(VisualElement panel)
        {
            _panel = panel;
            _area = panel.GetFirstAncestorOfType<SafeArea>();
            _badge = panel.Q<PanelBadge>();
            _rows = panel.Q<ScrollView>();
            _stack = _rows.Q("message-lines");
            _toggle = new IconToggle(panel, "Messages", PanelSize.Open) { Missing = () => _lines.Exists(line => line.Missing) };
            _gone = panel.schedule.Execute(() => _panel.style.display = DisplayStyle.None);
            _gone.Pause();
            _scroll = panel.schedule.Execute(ScrollToLatest);
            _scroll.Pause();
            _moveAgain = panel.schedule.Execute(() => ComeAtOnce(false));
            _moveAgain.Pause();
            // Without soft edges: only the sky lies behind the lines, where a fade shows as a box.
            _rows.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _toggle.Tapped += Tap;
            _area.CompactChanged += Relayout;
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            _stack.RegisterCallback<GeometryChangedEvent>(Measure);
            ListenForHands();
            Follow();
            _panel.style.display = DisplayStyle.None;
        }

        public void Dispose()
        {
            _closed = true;
            _gone.Pause();
            _scroll.Pause();
            _moveAgain.Pause();
            _toggle.Tapped -= Tap;
            _area.CompactChanged -= Relayout;
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            _stack.UnregisterCallback<GeometryChangedEvent>(Measure);
            _toggle.Dispose();
        }

        // The wheel takes no pointer, and neither does a drag that reaches an end of the list at once.
        private void ListenForHands()
        {
            _rows.RegisterCallback<PointerMoveEvent>(_ => _before = _rows.scrollOffset.y, TrickleDown.TrickleDown);
            _rows.RegisterCallback<WheelEvent>(_ => _before = _rows.scrollOffset.y, TrickleDown.TrickleDown);
            _rows.RegisterCallback<PointerMoveEvent>(_ => HearHand());
            _rows.RegisterCallback<WheelEvent>(_ => HearHand());
            _rows.contentContainer.RegisterCallback<PointerCaptureEvent>(evt => Drag(evt.target, true));
            _rows.contentContainer.RegisterCallback<PointerCaptureOutEvent>(evt => Drag(evt.target, false));
        }

        private void HearHand()
        {
            if (!_dragged && !Mathf.Approximately(_rows.scrollOffset.y, _before))
            {
                LeaveToHand();
            }
        }

        // A swipe on a line takes the finger as well, and does not scroll.
        private void Drag(IEventHandler by, bool drags)
        {
            if (by != _rows.contentContainer)
            {
                return;
            }
            _dragged = drags;
            if (drags)
            {
                LeaveToHand();
            }
            else if (!_closed)
            {
                // What came meanwhile has waited for the finger.
                _scroll.ExecuteLater(0);
            }
        }

        private void LeaveToHand()
        {
            _byHand = true;
            _latest = null;
        }

        // For one kind of message, less important than those before it. One that stays is about the game, whatever the panel
        // shows.
        internal Line Add(bool stays = false, bool receipt = false)
        {
            var line = new Line(this, stays, receipt);
            _lines.Add(line);
            _stack.Insert(0, line.Place);
            return line;
        }

        // The panel shows something else now, so nothing travels: neither what leaves nor what there is to say instead.
        internal void Forget()
        {
            foreach (var line in _lines)
            {
                if (!line.Stays)
                {
                    line.Forget();
                }
            }
            ComeAtOnce(true);
            _moveAgain.ExecuteLater(AtOnceMilliseconds);
        }

        private void ComeAtOnce(bool atOnce)
        {
            _atOnce = atOnce;
            _panel.EnableInClassList("at-once", atOnce);
        }

        // The player opened or closed the list.
        private void Tap()
        {
            Unfold(true);
        }

        // Another layout has its own choice.
        private void Relayout()
        {
            Unfold(false);
        }

        private void Unfold(bool asked)
        {
            var open = _toggle.Size == PanelSize.Open;
            for (var i = _lines.Count - 1; i >= 0; i--)
            {
                if (open)
                {
                    _lines[i].Return(asked);
                }
                else
                {
                    _lines[i].Fold();
                }
            }
            Follow();
        }

        private void Follow()
        {
            if (_closed)
            {
                return;
            }
            MessageLevel? worst = null;
            var count = 0;
            foreach (var line in _lines)
            {
                if (line.Counts)
                {
                    count++;
                    worst = worst > line.Level ? worst : line.Level;
                }
            }
            // On its way out it keeps the last number and sign.
            if (count > 0)
            {
                _badge.Show(worst);
                _toggle.Value = $"{count}";
                _gone.Pause();
                _panel.style.display = _shut ? DisplayStyle.None : DisplayStyle.Flex;
            }
            else if (Least > 0)
            {
                _gone.ExecuteLater(FadeMilliseconds);
            }
            _panel.EnableInClassList("here", count > 0);
            _panel.EnableInClassList("still", UiMotion.Reduced);
            Least = count > 0 ? Room : 0;
            // Without a line there is only the icon, though the player left the list open.
            var empty = !_lines.Exists(line => line.Shown);
            _toggle.GiveWay(empty);
            Changed?.Invoke();
        }

        private void Measure(GeometryChangedEvent evt)
        {
            Arrange();
            Changed?.Invoke();
        }

        private void Arrange()
        {
            var most = _tight ? TightHeight() : Most + Gap;
            // Only the limit: the layout makes the list as high as its lines.
            _rows.style.maxHeight = most;
            // While everything is in sight there is nothing to scroll, so what misses a line is for the game.
            _scrolls = Content > most + 0.5f;
            var picking = _scrolls ? PickingMode.Position : PickingMode.Ignore;
            GiveShadows();
            for (var part = _stack; part != _panel; part = part.hierarchy.parent)
            {
                part.pickingMode = picking;
            }
            _scroll.ExecuteLater(0);
        }

        // Around the lines, which stay where they are. While they scroll the next one would show there.
        private void GiveShadows()
        {
            var style = _rows.contentViewport.style;
            var share = _scrolls ? 0 : 1;
            style.marginLeft = -(share * ShadowLeft);
            style.marginTop = -(share * ShadowTop);
            style.marginRight = -(share * ShadowRight);
            style.marginBottom = -(share * ShadowBottom);
            style.paddingLeft = share * ShadowLeft;
            style.paddingTop = share * ShadowTop;
            style.paddingRight = share * ShadowRight;
            style.paddingBottom = share * ShadowBottom;
        }

        private float TightHeight()
        {
            var height = Row + Gap;
            foreach (var line in _lines)
            {
                if (line.Shown || line.Waits)
                {
                    height = Mathf.Max(height, line.Footprint);
                }
            }
            return height;
        }

        // A new line comes into sight, unless a finger or the mouse is on the list.
        private void ScrollToLatest()
        {
            // With all of them in sight, nothing is left of the way they scrolled while they came.
            if (!_scrolls)
            {
                _rows.scrollOffset = Vector2.zero;
            }
            if (_latest == null || _dragged || _lines.Exists(line => line.Held))
            {
                return;
            }
            _rows.ScrollTo(_latest.Place);
            // One that still opens above it pushes it down.
            if (_lines.TrueForAll(line => !line.Shown || line.Opened))
            {
                _latest = null;
            }
        }

        // One kind of message. Its place in the list opens and closes, so the others move aside instead of jumping.
        internal sealed class Line
        {
            private readonly MessageList _list;
            private readonly PopUp _popUp;
            private readonly IVisualElementScheduledItem _over;
            private readonly bool _receipt;
            private int _reason;
            private bool _news;
            private bool _keepForReview;
            // Its place is still opening or closing.
            private bool _moves;
            // It never came, because something else said it.
            private bool _owed;
            private string _words;
            private string _value;
            // Of its words in as many rows as they need: a receipt, or any line with less motion.
            private float _height = Row;

            internal VisualElement Place { get; } = new() { pickingMode = PickingMode.Ignore };
            internal MessageLevel Level { get; private set; }
            internal bool Stays { get; }
            // What it is about still lasts.
            internal bool Counts { get; private set; }
            internal bool Shown => _popUp.Shown;
            internal bool Held => _popUp.Held;
            internal PopUp View => _popUp;
            internal double SecondsLeft => _popUp.SecondsLeft;
            // Rounded to pixels, its height alone cannot tell.
            internal bool Opened => !_moves && Place.layout.height >= OpenHeight - Rounding;
            internal bool Missing => Counts && !Shown;
            // It would be in sight if the list had room.
            internal bool Waits { get; private set; }
            // It has a place in the list, until that has closed.
            internal bool Takes { get; private set; }
            internal float OpenHeight => _receipt ? _height + Gap : UiMotion.Reduced ? Mathf.Max(Row, _height) : Row + Gap;
            internal float Footprint => OpenHeight + (UiMotion.Reduced && !_receipt ? Gap : 0);

            private float Rounding => OnePixel / _popUp.scaledPixelsPerPoint;

            // Whether something else in sight says it now, for whoever has such a thing.
            internal Func<bool> Elsewhere { private get; set; }

            internal Line(MessageList list, bool stays, bool receipt)
            {
                _list = list;
                Stays = stays;
                _receipt = receipt;
                _popUp = new PopUp(!receipt, receipt)
                {
                    OnlySideways = true, Edge = Vector2.left, Closable = PopUp.UnderAMouse,
                    ListScrolls = () => list._stack.pickingMode == PickingMode.Position
                };
                Place.AddToClassList("message-place");
                Place.EnableInClassList("receipt", receipt);
                Place.Add(_popUp);
                Place.RegisterCallback<TransitionRunEvent>(evt => Move(evt, true));
                Place.RegisterCallback<TransitionEndEvent>(evt => Move(evt, false));
                Place.RegisterCallback<TransitionCancelEvent>(evt => Move(evt, false));
                Place.RegisterCallback<GeometryChangedEvent>(MeasurePlace);
                _popUp.RegisterCallback<GeometryChangedEvent>(MeasureWords);
                _popUp.Left += Leave;
                _popUp.Moved += Cut;
                _over = list._panel.schedule.Execute(Expire);
                _over.Pause();
            }

            // At the end the list scrolls once more, with the height it has then.
            private void Move(EventBase evt, bool moves)
            {
                if (evt.target == Place)
                {
                    _moves = moves;
                    _list._scroll.ExecuteLater(0);
                }
            }

            // Until it stands it ends at its place: before the icon, whose round corners would show it, and below the line above it.
            // Its place is open before it arrives. Later that only follows the pixels, and the line keeps its shadow.
            private void Cut()
            {
                Place.EnableInClassList("cut", _popUp.Strays || !_popUp.Stands);
            }

            // It did not come for this reason, because something else said it.
            internal bool IsQuiet(int reason)
            {
                return _owed && _reason == reason;
            }

            // The same reason again only follows the language. News is over with its line. A quiet one only counts on the
            // icon: it comes when it is no longer quiet, or when the player taps the icon.
            internal void Tell(int reason, MessageLevel level, string words, string value = "", bool news = false, bool quiet = false)
            {
                var known = _reason == reason;
                (_reason, Level, _news) = (reason, level, news);
                if (known)
                {
                    if ((_words, _value) != (words, value))
                    {
                        (_words, _value) = (words, value);
                        _popUp.Reword(words, value);
                    }
                    if (_owed && !quiet)
                    {
                        _owed = false;
                        Come();
                    }
                    return;
                }
                (_words, _value) = (words, value);
                Counts = true;
                _keepForReview = false;
                _owed = quiet;
                if (quiet)
                {
                    // It may still show the reason before this one.
                    _popUp.Leave(MessageEnd.Solved);
                    _list.Follow();
                    return;
                }
                Come();
            }

            // The list has no room any more.
            internal void Wait()
            {
                if (Shown)
                {
                    Waits = true;
                    _keepForReview = _news;
                    Fold();
                }
            }

            internal void GoOn()
            {
                if (Waits)
                {
                    Waits = _keepForReview = false;
                    Come();
                }
            }

            private void Come()
            {
                if (_list._shut && _list._toggle.Chosen == PanelSize.Open)
                {
                    Waits = true;
                    _list.Came?.Invoke();
                    _list.Follow();
                    return;
                }
                if (_list._toggle.Chosen == PanelSize.Open || Shown)
                {
                    Say();
                }
                else if (_news)
                {
                    _over.ExecuteLater((long)(1000 * MessageTime.Seconds(Level, _words + _value, false)));
                }
                _list.Follow();
            }

            // What it was about is over.
            internal void End()
            {
                if (_reason != 0)
                {
                    _reason = 0;
                    Counts = _owed = Waits = false;
                    _popUp.Leave(MessageEnd.Solved);
                    _list.Follow();
                }
            }

            internal void Forget()
            {
                _reason = 0;
                Counts = _owed = Waits = false;
                _popUp.Leave(MessageEnd.Aside, true);
                _list.Follow();
            }

            internal void Return(bool asked)
            {
                if (Missing && (asked || !_keepForReview && !_owed && Elsewhere?.Invoke() != true))
                {
                    Say();
                }
            }

            internal void Fold()
            {
                _popUp.Leave(MessageEnd.Aside);
            }

            internal bool YieldReceipt()
            {
                if (!_news || Level != MessageLevel.Info || !Shown)
                {
                    return false;
                }
                _keepForReview = true;
                Fold();
                return true;
            }

            private void Say()
            {
                _over.Pause();
                _owed = _keepForReview = false;
                _popUp.Closable = PopUp.UnderAMouse && UiSize.TouchDpi <= 0;
                _popUp.Show(Level, _words, value: _value, atOnce: _list._atOnce);
                Place.AddToClassList("taken");
                Takes = true;
                if (_receipt)
                {
                    Place.style.height = OpenHeight;
                }
                _list._byHand &= _receipt;
                // What a sale paid does not scroll an error out of sight, and does not move what a finger scrolled.
                if (!_list._byHand)
                {
                    _list._latest = _receipt ? _list._lines.Find(line => line.Shown && line.Level == MessageLevel.Error) ?? this : this;
                    // New words in an open place change no height, so nothing else would ask for it.
                    _list._scroll.ExecuteLater(0);
                }
                _list.Came?.Invoke();
            }

            // Once its place is gone. It only ever closes here, and opens with its words.
            private void Close()
            {
                Takes &= Place.ClassListContains("taken") || Place.layout.height > 0.5f;
            }

            // The list hears nothing of it when another line opens in the same layout, as it stays as high as before.
            private void MeasurePlace(GeometryChangedEvent evt)
            {
                var took = Takes;
                Close();
                if (took && !Takes)
                {
                    _list.Measure(evt);
                }
            }

            private void MeasureWords(GeometryChangedEvent evt)
            {
                // Other words need a whole row more or less, which always counts. A single pixel comes and goes with the place of
                // the line, and would move that place again.
                if (Shown && evt.newRect.height > 0 && Mathf.Abs(evt.newRect.height - _height) > Rounding)
                {
                    _height = evt.newRect.height;
                    if (_receipt)
                    {
                        Place.style.height = OpenHeight;
                    }
                    // As it grows it must not push the most important one out of sight.
                    if (!_list._byHand)
                    {
                        _list._latest ??= _list._lines.Find(line => line.Shown);
                    }
                    _list.Arrange();
                }
            }

            private void Leave(MessageEnd why)
            {
                if (why != MessageEnd.Replaced && !_popUp.OffScreen)
                {
                    Place.RemoveFromClassList("taken");
                    Close();
                    if (_receipt)
                    {
                        Place.style.height = 0;
                    }
                    Expire();
                }
            }

            private void Expire()
            {
                Counts &= !_news || _keepForReview;
                _list.Follow();
            }
        }
    }
}
