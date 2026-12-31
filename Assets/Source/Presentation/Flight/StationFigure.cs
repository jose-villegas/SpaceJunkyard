using System;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // A number with the sign of its kind before it, both in the colour of that kind.
    internal sealed class StationFigure : VisualElement
    {
        // Longer than any trip, and as wide as a figure may get.
        private const double LongestSeconds = 999 * 60 + 59;

        private readonly Label _words = new() { pickingMode = PickingMode.Ignore };
        private string _kind;

        internal string Words => _words.text;

        internal StationFigure(string kind)
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("station-figure");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("icon");
            Add(sign);
            Add(_words);
            Show(kind, "");
        }

        internal void Show(string words)
        {
            Show(_kind, words);
        }

        // The class of its kind in Signs.uss. Without words there is no sign either, but its place stays.
        internal void Show(string kind, string words)
        {
            if (_kind != kind)
            {
                if (_kind != null)
                {
                    RemoveFromClassList(_kind);
                }
                AddToClassList(kind);
                _kind = kind;
            }
            if (_words.text != words)
            {
                _words.text = words;
            }
            // Never visible by itself, or it would stay when all around it is hidden.
            style.visibility = words.Length > 0 ? StyleKeyword.Null : Visibility.Hidden;
        }

        // Of one percent of a full tank.
        internal static string Rate(double dollars)
        {
            return $"${dollars:0.00} / 1%";
        }

        // Minutes and seconds, rounded up: nobody is there before that.
        internal static string Clock(double seconds)
        {
            if (!(seconds <= LongestSeconds))
            {
                return "–";
            }
            var whole = (int)Math.Ceiling(Math.Max(0, seconds));
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}