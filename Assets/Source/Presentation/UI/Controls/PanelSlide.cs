using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Takes the clay of a panel from one size to another, with the tab that it may have on top as a row. It stays in the corner of its
    // icon and starts from what is seen, so it can turn round on its way. What lies on it has its new place at once, and shows as far as
    // the clay reaches. At rest nothing here is drawn or asked for, and the sheets alone say how large the panel is.
    internal sealed class PanelSlide : IDisposable
    {
        // The corner of a panel, as in the sheets.
        internal const float Corner = 22;
        // How high a tab is, with its two curves on top of each other, and where it begins: beside the icon.
        internal const float Tab = 2 * Corner + FaceShape.Upright;
        internal const float TabStart = PanelFrame.Icon;
        // While the panel has it, its clay is on its way.
        internal const string Moving = "unfolding";
        // To the icon, the tab goes first and the row follows. From there the row goes first.
        private const float RowWaits = 0.25f;
        private const float TabSinks = 0.45f;
        private const float TabWaits = 0.2f;

        private readonly VisualElement _panel;
        private readonly VisualElement _body;
        private readonly VisualElement _room;
        private readonly VisualElement _window = new() { pickingMode = PickingMode.Ignore };
        private readonly Glide _glide;
        private (float Width, float Height, float Rise) _from;
        private bool _open;
        private float _width;
        private float _tab;
        private bool _placed;

        internal bool Moves { get; private set; }
        // The share of the time that is over.
        internal float Time { get; private set; } = 1;
        internal bool FromIcon { get; private set; }
        internal bool ToIcon => !_open;
        // What is seen now.
        internal float Width { get; private set; }
        internal float Height { get; private set; }
        internal float Rise { get; private set; }
        // How high it will be, by the last layout.
        private float Goal => _open ? Known((_room ?? _body).layout.height) : PanelFrame.Icon;

        // It is a step further, or there.
        internal event Action Moved;

        // Open, it fills the room if it has one. Otherwise its body says how high it is.
        internal PanelSlide(VisualElement panel, VisualElement body, VisualElement room = null)
        {
            (_panel, _body, _room) = (panel, body, room);
            _window.AddToClassList("frame-window");
            panel.Insert(panel.IndexOf(body), _window);
            _window.Add(body);
            _glide = new Glide(panel, Draw);
        }

        public void Dispose()
        {
            _glide.Stop();
            _window.RemoveFromHierarchy();
        }

        // Fast at first, and slow as it arrives.
        internal static float Ease(float time)
        {
            var left = 1 - Mathf.Clamp01(time);
            return 1 - left * left * left;
        }

        // To the icon, or open to this width with or without a tab. True if it sets out for there now.
        internal bool Go(bool open, float width, bool tab, bool atOnce)
        {
            var rise = tab ? Tab : 0;
            var same = _placed && open == _open && rise == _tab && width == _width;
            if (same && (!Moves || !atOnce))
            {
                return false;
            }
            var seen = Moves ? (Width, Height, Rise) : (Known(_panel.layout.width), Known(_panel.layout.height), _tab);
            (_open, _width, _tab, _placed) = (open, width, rise, true);
            if (atOnce || UiMotion.Reduced || !(seen.Item1 > 0) || _panel.resolvedStyle.display == DisplayStyle.None)
            {
                _glide.Stay(1);
                return false;
            }
            _from = seen;
            FromIcon = seen.Item1 <= PanelFrame.Icon + 0.5f;
            Moves = true;
            _panel.AddToClassList(Moving);
            _glide.Restart(UiMotion.Middle);
            return true;
        }

#if UNITY_EDITOR
        internal void Pass(double seconds)
        {
            _glide.Pass(seconds);
        }
#endif

        private void Draw(float at)
        {
            if (_glide.Running)
            {
                // The glide slows by itself, and this has its own way to do so.
                Time = 1 - Mathf.Sqrt(1 - at);
                Shape();
            }
            else
            {
                Rest();
            }
            Moved?.Invoke();
        }

        private void Shape()
        {
            var size = Ease(ToIcon ? (Time - RowWaits) / (1 - RowWaits) : Time);
            var tab = ToIcon ? Ease(Time / TabSinks) : FromIcon ? Ease((Time - TabWaits) / (1 - TabWaits)) : size;
            Width = Mathf.Lerp(_from.Width, _open ? _width : PanelFrame.Icon, size);
            Height = Mathf.Lerp(_from.Height, Goal, size);
            Rise = Mathf.Min(Mathf.Lerp(_from.Rise, _tab, tab), FaceShape.Highest(Width - TabStart, Corner));
            _panel.style.width = Width;
            _panel.style.height = Height;
            _window.style.top = -Rise;
            _body.style.width = _width;
            if (_room != null)
            {
                _body.style.height = Known(_room.layout.height);
            }
            ClayFaces.Shape(_panel, new FaceShape(TabStart, Rise));
        }

        private void Rest()
        {
            (Moves, Time, Rise) = (false, 1, _tab);
            _panel.RemoveFromClassList(Moving);
            _panel.style.width = _panel.style.height = _window.style.top = _body.style.width = _body.style.height = StyleKeyword.Null;
            ClayFaces.Shape(_panel, _tab > 0 ? new FaceShape(TabStart, _tab) : null);
        }

        // Nothing before the first layout.
        private static float Known(float length)
        {
            return length > 0 ? length : 0;
        }
    }
}
