using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // Exchanges two pictures inside the same box. If another arrives, the one coming in leaves from where it is.
    internal sealed class SignFold
    {
        private const float HalfHeightPercent = 50;
        private readonly string[] _pictures;
        private VisualElement _incoming;
        private VisualElement _outgoing;
        private int _state = -1;
        private int _leaving = -1;
        private float _height = 1;
        private float _leavingHeight;

        internal SignFold(VisualElement row, string[] pictures)
        {
            _pictures = pictures;
            var box = Picture();
            box.AddToClassList("state-fold");
            row.Add(box);
            _outgoing = Layer(box);
            _incoming = Layer(box);
        }

        internal static VisualElement Picture()
        {
            var picture = new VisualElement { pickingMode = PickingMode.Ignore };
            picture.AddToClassList("state-picture");
            return picture;
        }

        internal void Show(int state)
        {
            if (_leaving >= 0)
            {
                _outgoing.RemoveFromClassList(_pictures[_leaving]);
            }
            (_incoming, _outgoing) = (_outgoing, _incoming);
            _leaving = _state;
            _leavingHeight = _height;
            _state = state;
            _incoming.AddToClassList(_pictures[_state]);
            _incoming.BringToFront();
        }

        internal void Pass(float share)
        {
            _height = share;
            var remaining = _leavingHeight * (1 - share);
            Paint(_outgoing, remaining, Mathf.Lerp(1 - _leavingHeight, -1, share));
            Paint(_incoming, share, 1 - share);
        }

        private static VisualElement Layer(VisualElement box)
        {
            var layer = Picture();
            layer.usageHints = UsageHints.DynamicTransform;
            layer.style.position = Position.Absolute;
            box.Add(layer);
            return layer;
        }

        private static void Paint(VisualElement item, float height, float offset)
        {
            item.style.scale = new Scale(new Vector2(1, height));
            item.style.translate = new Translate(0, Length.Percent(offset * HalfHeightPercent), 0);
            item.style.opacity = Mathf.Sqrt(height);
        }
    }
}
