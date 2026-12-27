using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Application = UnityEngine.Device.Application;

namespace SpaceJunkyard.Presentation
{
    // The seat belongs to the screen; the PopUp still owns motion, timing and input.
    internal sealed class ScreenToast : IDisposable
    {
        private const float Gap = 8;
        private const float PhoneWidth = 330;
        private const float DesktopWidth = 420;
        private const float MinimumHeight = 48;
        private const float CompactHeight = 46;
        private const float ReceiptGap = 1;
        private const float ReceiptChrome = 45;

        private readonly VisualElement _area;
        private readonly VisualElement[] _panels;
        private readonly List<Rect> _occupied = new();
        private readonly VisualElement _seat;
        private readonly PopUp _message;
        private readonly Label _words;
        private readonly IVisualElementScheduledItem _deliver;
        private Rect _placed;
        private Answer _active;
        // A protected answer keeps its turn even if the receipt has not finished leaving.
        private Answer? _atReceipt;
        private Answer? _waiting;

        internal Func<(Rect Space, Rect? Ship, bool TwoLines)?> SideRoom { get; set; }
        internal Func<bool> YieldReceipt { get; set; }
        internal Func<bool> ReceiptLeaving { get; set; }

        internal ScreenToast(VisualElement area, params VisualElement[] panels)
        {
            _area = area;
            _panels = panels;
            _seat = new VisualElement { pickingMode = PickingMode.Ignore };
            _seat.style.position = Position.Absolute;
            // Stay in the seat so the clay's shadow draws whole and the face never slides across controls.
            _message = new PopUp { name = "screen-toast", InPlace = true };
            _message.style.minHeight = MinimumHeight;
            _words = _message.Q<Label>(className: "words");
            _seat.Add(_message);
            _area.Add(_seat);
            _message.Left += Left;
            _deliver = _seat.schedule.Execute(Deliver).Every(0);
            _deliver.Pause();
            _area.RegisterCallback<GeometryChangedEvent>(Measure);
            foreach (var panel in _panels)
            {
                panel.RegisterCallback<GeometryChangedEvent>(Measure);
            }
        }

        public void Dispose()
        {
            Hide();
            _message.Left -= Left;
            _area.UnregisterCallback<GeometryChangedEvent>(Measure);
            foreach (var panel in _panels)
            {
                panel.UnregisterCallback<GeometryChangedEvent>(Measure);
            }
            _seat.RemoveFromHierarchy();
        }

        internal bool Say(MessageLevel level, string words, object key = null)
        {
            var answer = new Answer(level, words, key);
            if (_atReceipt is { } first && (first.Level == MessageLevel.Info || key != null && Equals(first.Key, key)))
            {
                _atReceipt = answer;
                return true;
            }
            if (_atReceipt.HasValue || _waiting.HasValue || _message.Running && _active.Level != MessageLevel.Info)
            {
                _waiting = answer;
                return true;
            }
            return Show(answer);
        }

        internal bool Repeat(object key, string words)
        {
            if (!_message.Shown || !Equals(_active.Key, key))
            {
                return false;
            }
            if (_active.Words != words && Reseat(words, keep: false))
            {
                _active = new Answer(_active.Level, words, key);
                _message.Reword(words);
            }
            _message.Extend();
            return true;
        }

        internal void Hide()
        {
            _atReceipt = _waiting = null;
            _deliver.Pause();
            _message.Leave(MessageEnd.Aside, true);
        }

        private bool Show(Answer answer, bool mayYield = true)
        {
            if (!Seat(answer.Words, avoidShip: true))
            {
                if (mayYield && YieldReceipt?.Invoke() == true)
                {
                    _atReceipt = answer;
                    _message.Leave(MessageEnd.Replaced, true);
                    _deliver.Resume();
                    return true;
                }
                if (!Seat(answer.Words, avoidShip: false))
                {
                    return false;
                }
            }
            _message.Leave(MessageEnd.Replaced, true);
            _active = answer;
            return _message.Show(answer.Level, answer.Words);
        }

        private void Deliver()
        {
            if (_message.Running || _atReceipt.HasValue && ReceiptLeaving?.Invoke() == true)
            {
                return;
            }
            _deliver.Pause();
            if (_atReceipt is { } first)
            {
                _atReceipt = null;
                if (Show(first, mayYield: false))
                {
                    return;
                }
            }
            if (_waiting is { } latest)
            {
                _waiting = null;
                Show(latest);
            }
        }

        private void Left(MessageEnd reason)
        {
            if (_waiting.HasValue)
            {
                _deliver.Resume();
            }
        }

        private void Measure(GeometryChangedEvent evt)
        {
            if (_message.Shown && !Reseat(_active.Words, keep: true))
            {
                Hide();
            }
        }

        private bool Reseat(string words, bool keep)
        {
            return Seat(words, avoidShip: true, keep: keep) || Seat(words, avoidShip: false);
        }

        private bool Seat(string words, bool avoidShip, bool keep = false)
        {
            _occupied.Clear();
            foreach (var panel in _panels)
            {
                if (ReasonLink.Visible(panel))
                {
                    _occupied.Add(_area.WorldToLocal(panel.worldBound));
                }
            }
            if (keep && KeepsSeat())
            {
                return true;
            }
            var bare = RoleText.Bare(words);
            var style = _message.resolvedStyle;
            var compact = _area.ClassListContains("compact");
            var phone = Application.isMobilePlatform || UiSize.TouchDpi > 0;
            _message.Closable = !phone;
            // The close button changes the padding before the new style is resolved.
            var horizontal = Mathf.Max(12, style.paddingLeft) + (phone ? compact ? 14 : 18 : 48) + 24;
            var max = Mathf.Min(phone ? PhoneWidth : DesktopWidth, _area.layout.width - 2 * Gap);
            var natural = Width(bare, horizontal, max);
            var firstHeight = Height(bare, horizontal, natural);
            var second = MinimumHeight + 2 * Gap;
            var size = new Vector2(natural, firstHeight);
            var side = SideRoom?.Invoke();
            if (avoidShip && side?.Ship is { } ship)
            {
                _occupied.Add(_area.WorldToLocal(ship));
            }
            if (side is { TwoLines: true } above && PlaceBeside(bare, horizontal, above.Space, twoLines: true))
            {
                return true;
            }
            if (TrySeat(_area.contentRect, _occupied, size, Gap, out var seat) ||
                TrySeat(_area.contentRect, _occupied, size, second, out seat) ||
                Wrap(bare, horizontal, natural, second, out seat))
            {
                Place(seat, MinimumHeight);
                return true;
            }
            return side is { TwoLines: false } room && PlaceBeside(bare, horizontal, room.Space, twoLines: false);
        }

        private bool KeepsSeat()
        {
            var area = _area.contentRect;
            var current = _placed;
            if (_seat.layout.height > current.height)
            {
                current.height = _seat.layout.height;
            }
            return current.xMin >= area.xMin && current.yMin >= area.yMin && current.xMax <= area.xMax &&
                current.yMax <= area.yMax && Free(_occupied, current, 0);
        }

        private bool PlaceBeside(string words, float chrome, Rect room, bool twoLines)
        {
            if (!TrySide(words, chrome, _area.WorldToLocal(room), twoLines, out var seat))
            {
                return false;
            }
            Place(seat, CompactHeight, atReceipt: !twoLines);
            return true;
        }

        private void Place(Rect seat, float minimumHeight, bool atReceipt = false)
        {
            _placed = seat;
            _message.EnableInClassList("in-receipt-space", atReceipt);
            _message.style.minHeight = minimumHeight;
            _seat.style.left = seat.x;
            _seat.style.top = seat.y;
            _seat.style.width = seat.width;
        }

        private bool TrySide(string words, float chrome, Rect room, bool twoLines, out Rect seat)
        {
            var gap = twoLines ? Gap : ReceiptGap;
            // In the receipt's place use its padding; the letters keep the same size.
            chrome = twoLines ? chrome : ReceiptChrome;
            var widest = RoleText.WidestWord(_words, words) + chrome + 2;
            var lineHeight = RoleText.SizeOf(_words, words).y;
            var column = new Rect(room.xMin - gap, 0, room.width + 2 * gap, _area.layout.height);
            for (var width = Width(words, chrome, room.width); width >= widest; width -= 2)
            {
                var lines = RoleText.SizeOf(_words, words, width - chrome).y;
                var height = Mathf.Max(CompactHeight, Mathf.Ceil(lines + (twoLines ? 18 : 4)));
                if (height <= room.height && (!twoLines || lines <= 2 * lineHeight + 0.5f) &&
                    TrySeat(column, _occupied, new Vector2(width, height), room.yMin, out seat, gap))
                {
                    return true;
                }
            }
            seat = default;
            return false;
        }

        private float Width(string words, float chrome, float max)
        {
            var width = _words.MeasureTextSize(words, 0, VisualElement.MeasureMode.Undefined,
                0, VisualElement.MeasureMode.Undefined).x;
            return Mathf.Min(max, Mathf.Ceil((float.IsFinite(width) && width > 0 ? width : words.Length * 9) + chrome + 2));
        }

        private float Height(string words, float chrome, float width)
        {
            var height = _words.MeasureTextSize(words, Mathf.Max(1, width - chrome), VisualElement.MeasureMode.AtMost,
                0, VisualElement.MeasureMode.Undefined).y;
            var style = _message.resolvedStyle;
            var padding = _area.ClassListContains("compact") ? 14 : 16;
            return Mathf.Max(MinimumHeight, Mathf.Ceil(height + Mathf.Max(padding, style.paddingTop + style.paddingBottom) + 6));
        }

        private bool Wrap(string words, float chrome, float natural, float second, out Rect seat)
        {
            var least = RoleText.WidestWord(_words, words) + chrome + 2;
            for (var width = natural - 8; width >= least; width -= 8)
            {
                var size = new Vector2(width, Height(words, chrome, width));
                if (TrySeat(_area.contentRect, _occupied, size, second, out seat) ||
                    TrySeat(_area.contentRect, _occupied, size, Gap, out seat))
                {
                    return true;
                }
            }
            seat = default;
            return false;
        }

        internal static bool TrySeat(Rect area, IReadOnlyList<Rect> occupied, Vector2 size, float top, out Rect seat, float gap = Gap)
        {
            seat = default;
            var left = area.xMin + gap;
            var right = area.xMax - gap - size.x;
            if (!(size.x > 0 && size.y > 0 && right >= left && top + size.y <= area.yMax - gap))
            {
                return false;
            }
            var centre = area.center.x - size.x * 0.5f;
            var best = float.PositiveInfinity;
            TakeSeat(occupied, new Rect(Mathf.Clamp(centre, left, right), top, size.x, size.y), gap, centre, ref seat, ref best);
            foreach (var panel in occupied)
            {
                var before = Mathf.Clamp(panel.xMin - gap - size.x, left, right);
                var after = Mathf.Clamp(panel.xMax + gap, left, right);
                TakeSeat(occupied, new Rect(before, top, size.x, size.y), gap, centre, ref seat, ref best);
                TakeSeat(occupied, new Rect(after, top, size.x, size.y), gap, centre, ref seat, ref best);
            }
            return !float.IsPositiveInfinity(best);
        }

        private static void TakeSeat(IReadOnlyList<Rect> occupied, Rect proposed, float gap, float centre, ref Rect seat, ref float best)
        {
            var distance = Mathf.Abs(centre - proposed.x);
            if (distance >= best || !Free(occupied, proposed, gap))
            {
                return;
            }
            best = distance;
            seat = proposed;
        }

        private static bool Free(IReadOnlyList<Rect> occupied, Rect proposed, float gap)
        {
            foreach (var panel in occupied)
            {
                if (proposed.Overlaps(new Rect(panel.x - gap, panel.y, panel.width + 2 * gap, panel.height)))
                {
                    return false;
                }
            }
            return true;
        }

        private readonly struct Answer
        {
            internal readonly MessageLevel Level;
            internal readonly string Words;
            internal readonly object Key;

            internal Answer(MessageLevel level, string words, object key)
            {
                (Level, Words, Key) = (level, words, key);
            }
        }
    }
}
