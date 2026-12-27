using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A row where one of several is chosen: a single lump of clay lies under the signs and slides to the new choice. The
    // choice itself counts at once, and whoever owns the row marks its buttons; only this picture follows.
    //
    // The row's own colour is that of a bare sign, and the lump's is that of a sign it covers. All places are equally wide.
    internal sealed class ChoiceRow : IDisposable
    {
        internal const int None = -1;
        // The one table of the motion, in seconds and in shares of the lump's width and height.
        private const float Settle = 0.06f;
        private const float Travel = UiMotion.Long - Settle;
        private const float Stretch = 0.2f;
        // What it loses in height for its stretch.
        private const float Thin = 0.35f;
        // Shorter once as it arrives, and a little higher.
        private const float Squash = 0.05f;
        private const float Swell = 0.6f;
        // A slower frame does not skip the way.
        private const float LongestFrame = 0.05f;
        // The middle of a button, which its sign takes, in points.
        private const float SignWidth = 28;
        // Neighbours touch, which is not yet lying over each other, in points.
        private const float Touching = 0.1f;

        private readonly VisualElement _row;
        private readonly Button[] _buttons;
        private readonly TimeSign[] _signs;
        // How much of each sign the lump covers, while it is on its way.
        private readonly float?[] _covered;
        // Which places the lump lies over, even with an edge only. Their buttons have a class for it.
        private readonly bool[] _under;
        private readonly bool[] _pressed;
        // Travels. The lump in it only takes the shape of a press, so that the two never pull at one value.
        private readonly VisualElement _slide;
        private readonly VisualElement _lump;
        private readonly IVisualElementScheduledItem _frames;
        private int _chosen = None;
        // The button whose press the lump follows.
        private int _held = None;
        private double _last;
        private float _gone;
        // The two edges as numbers of places, so 1.4 lies between the second and the third, and the height as a share. They
        // hold in any size.
        private (float Left, float Right, float Height) _from;
        private (float Left, float Right, float Height) _now;

        // It asks for frames only on its way.
        internal bool Running { get; private set; }

        private bool HasSize => _chosen != None && _buttons[_chosen].layout.width > 0;

        internal ChoiceRow(VisualElement row, IEnumerable<Button> buttons)
        {
            _row = row;
            _buttons = buttons.ToArray();
            _signs = Array.ConvertAll(_buttons, button => button.Q<TimeSign>());
            _covered = new float?[_buttons.Length];
            _under = new bool[_buttons.Length];
            _pressed = new bool[_buttons.Length];
            _slide = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            _slide.AddToClassList("choice-slide");
            _slide.style.position = Position.Absolute;
            _lump = new VisualElement { pickingMode = PickingMode.Ignore };
            _lump.AddToClassList("choice-lump");
            _lump.style.flexGrow = 1;
            _slide.Add(_lump);
            // First, so below the signs.
            _row.Insert(0, _slide);
            ClayFaces.Dress(_slide);
            _frames = _slide.schedule.Execute(Frame).Every(0);
            Rest();
            _row.RegisterCallback<GeometryChangedEvent>(Follow);
            foreach (var button in _buttons)
            {
                button.RegisterCallback<GeometryChangedEvent>(Follow);
                button.RegisterCallback<PointerEnterEvent>(Point);
                button.RegisterCallback<PointerLeaveEvent>(Point);
            }
            ClayTouch.Gave += Give;
        }

        public void Dispose()
        {
            ClayTouch.Gave -= Give;
            _row.UnregisterCallback<GeometryChangedEvent>(Follow);
            foreach (var button in _buttons)
            {
                button.UnregisterCallback<GeometryChangedEvent>(Follow);
                button.UnregisterCallback<PointerEnterEvent>(Point);
                button.UnregisterCallback<PointerLeaveEvent>(Point);
                button.RemoveFromClassList("under-mouse");
            }
            LetGo();
            Rest();
            _slide.RemoveFromHierarchy();
        }

        // The sheet's own :hover also holds below a finger.
        private static void Point(PointerEnterEvent evt)
        {
            ((VisualElement)evt.currentTarget).EnableInClassList("under-mouse", evt.pointerType == UnityEngine.UIElements.PointerType.mouse);
        }

        private static void Point(PointerLeaveEvent evt)
        {
            ((VisualElement)evt.currentTarget).RemoveFromClassList("under-mouse");
        }

        // Called where the row is marked, so that keys and the game itself move the lump too. The first choice is just there.
        internal void Choose(int index)
        {
            if (index == _chosen)
            {
                return;
            }
            var first = _chosen == None;
            _chosen = index;
            // It goes on from the height that is seen.
            var height = _held == None ? _now.Height : _now.Height * _lump.style.scale.value.value.y;
            LetGo();
            if (index != None)
            {
                // The lump finds the place flat.
                ClayTouch.CloseQuickly(_buttons[index]);
            }
            if (first || UiMotion.Reduced || !HasSize || !IsShown())
            {
                Rest();
                return;
            }
            _from = (_now.Left, _now.Right, height);
            _gone = 0;
            _last = Time.realtimeSinceStartupAsDouble;
            Running = true;
            _row.AddToClassList("sliding");
            _frames.Resume();
            Fit();
            Draw();
        }

        // Real time, as this very row may stop the game's.
        internal void Pass(double seconds)
        {
            if (!Running)
            {
                return;
            }
            _gone += Mathf.Clamp((float)seconds, 0, LongestFrame);
            if (_gone >= Travel + Settle || !IsShown())
            {
                Rest();
            }
            else
            {
                Draw();
            }
        }

        private void Frame()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var passed = now - _last;
            _last = now;
            Pass(passed);
        }

        // Exactly in its place, with nothing left that was set by hand.
        private void Rest()
        {
            Running = false;
            _frames.Pause();
            _now = (_chosen, _chosen, 1);
            _row.RemoveFromClassList("sliding");
            _slide.style.translate = StyleKeyword.Null;
            _slide.style.scale = StyleKeyword.Null;
            ClayFaces.Stretch(_lump, Vector2.one);
            for (var i = 0; i < _buttons.Length; i++)
            {
                LieOver(i, i == _chosen);
                if (_covered[i] != null)
                {
                    _covered[i] = null;
                    Paint(i, StyleKeyword.Null);
                }
            }
            Fit();
        }

        // Another size: at rest it is there at once, and on its way it goes on.
        private void Follow(GeometryChangedEvent evt)
        {
            if (Running && !HasSize)
            {
                Rest();
                return;
            }
            Fit();
            if (Running)
            {
                Draw();
            }
        }

        // It takes the place of the chosen button in the layout. Everything on the way there only moves and scales it.
        private void Fit()
        {
            _slide.style.visibility = HasSize ? new StyleEnum<Visibility>(StyleKeyword.Null) : Visibility.Hidden;
            if (!HasSize)
            {
                return;
            }
            var place = _buttons[_chosen].layout;
            _slide.style.left = place.x;
            _slide.style.top = place.y;
            _slide.style.width = place.width;
            _slide.style.height = place.height;
        }

        private void Draw()
        {
            _now = At(_gone);
            var place = _buttons[_chosen].layout;
            var left = Point(_now.Left, button => button.layout.xMin);
            var right = Point(_now.Right, button => button.layout.xMax);
            _slide.style.translate = new Translate((left + right) / 2 - place.center.x, 0);
            var stretch = new Vector2((right - left) / place.width, _now.Height);
            _slide.style.scale = new Scale(stretch);
            ClayFaces.Stretch(_lump, stretch);
            var bare = _row.resolvedStyle.color;
            var chosen = _lump.resolvedStyle.color;
            for (var i = 0; i < _buttons.Length; i++)
            {
                var button = _buttons[i].layout;
                LieOver(i, Mathf.Min(right, button.xMax) - Mathf.Max(left, button.xMin) > Touching);
                var share = Covered(button, left, right);
                if (_covered[i] != share)
                {
                    _covered[i] = share;
                    Paint(i, Color.Lerp(bare, chosen, share));
                }
            }
        }

        // The front edge leads and never runs past its place. The back edge follows, and catches up as it settles.
        private (float Left, float Right, float Height) At(float time)
        {
            var width = _buttons[_chosen].layout.width / Pitch();
            var middle = (_from.Left + _from.Right) / 2;
            var toRight = _chosen >= middle;
            var u = Mathf.Clamp01(time / Travel);
            var left = 1 - u;
            var go = 1 - left * left;
            var longer = Mathf.Min(Stretch * width, Mathf.Abs(_chosen - middle) / 2) * 4 * u * left;
            var squash = Squash * Mathf.Sin(Mathf.PI * Mathf.Clamp01((time - Travel) / Settle));
            var now = (width + Mathf.Lerp(_from.Right - _from.Left, 0, go) + longer) * (1 - squash);
            var height = 1 - Thin * longer / now + (_from.Height - 1) * left * left + Swell * squash;
            var front = Mathf.Lerp(toRight ? _from.Right : _from.Left, _chosen, go);
            var more = now - width;
            return toRight ? (front - more, front, height) : (front, front + more, height);
        }

        private void LieOver(int index, bool under)
        {
            if (_under[index] != under)
            {
                _under[index] = under;
                _buttons[index].EnableInClassList("under-lump", under);
            }
        }

        // From one place to the next, in points.
        private float Pitch()
        {
            return (_buttons[^1].layout.x - _buttons[0].layout.x) / (_buttons.Length - 1);
        }

        private float Point(float place, Func<Button, float> edge)
        {
            var before = Mathf.Clamp(Mathf.FloorToInt(place), 0, _buttons.Length - 2);
            return Mathf.LerpUnclamped(edge(_buttons[before]), edge(_buttons[before + 1]), place - before);
        }

        private static float Covered(Rect place, float left, float right)
        {
            var half = Mathf.Min(SignWidth, place.width) / 2;
            var over = Mathf.Min(right, place.center.x + half) - Mathf.Max(left, place.center.x - half);
            return Mathf.Clamp01(over / (2 * half));
        }

        // Words take the colour from their button, and so does a sign that draws itself, once it is told to.
        private void Paint(int index, StyleColor color)
        {
            _buttons[index].style.color = color;
            _buttons[index].style.unityBackgroundImageTintColor = color;
            _signs[index]?.MarkDirtyRepaint();
        }

        private bool IsShown()
        {
            for (var each = _row; each != null; each = each.hierarchy.parent)
            {
                if (each.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }
            return _row.panel != null;
        }

        // A press that began on the chosen button bends the lump below it, unless it was still on its way there.
        private void Give(VisualElement control, float level)
        {
            var index = Array.IndexOf(_buttons, control);
            if (index < 0)
            {
                return;
            }
            var began = !_pressed[index];
            _pressed[index] = level > 0;
            if (level <= 0)
            {
                if (index == _held)
                {
                    LetGo();
                }
                return;
            }
            if (began && index == _chosen && !Running)
            {
                _held = index;
            }
            if (index == _held)
            {
                _lump.style.scale = control.style.scale;
                _lump.style.transformOrigin = control.style.transformOrigin;
            }
        }

        private void LetGo()
        {
            if (_held == None)
            {
                return;
            }
            _held = None;
            _lump.style.scale = StyleKeyword.Null;
            _lump.style.transformOrigin = StyleKeyword.Null;
        }
    }
}
