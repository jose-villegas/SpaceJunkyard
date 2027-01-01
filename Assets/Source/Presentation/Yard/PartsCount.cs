using System;
using System.Globalization;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // How many of a part there are around the ship. Once one was tapped on the ship this is about that, and another count changes it at
    // once. Until then, also right after one was placed, it is about the next part, and the count chosen again goes back to one. The
    // chain sets copies free.
    internal sealed class PartsCount
    {
        internal const string Chain = "copies-chain";
        private const string ChainSign = "chain-open";
        private static readonly int[] Counts = { 1, 2, 3, 4, 6 };

        private readonly TrayChoice _choice;
        private readonly Button _chain;
        private readonly Action<int> _counted;
        private ILocalizer _text;
        // How many places there are for the part that was tapped on the ship, or 0 without one.
        private int _there;
        // One of them is free.
        private bool _gap;
        private int _last = 1;

        // Of the parts still to come.
        internal int Now { get; private set; } = 1;
        internal bool OfOne => _there > 0;
        private int Shown => OfOne ? _there : Now;

        internal PartsCount(TrayChoice choice, Action<int> counted, Action unlinked)
        {
            _choice = choice;
            _counted = counted;
            foreach (var count in Counts)
            {
                _choice.Add(SignOf(count), SignOf(count), _ => Select(count));
            }
            _chain = _choice.Add(Chain, ChainSign, _ =>
            {
                _choice.Close(true);
                unlinked();
            });
            Show();
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            for (var i = 0; i < Counts.Length; i++)
            {
                TrayChoice.Name(_choice.Buttons[i], Counts[i].ToString(CultureInfo.InvariantCulture));
            }
            TrayChoice.Name(_chain, _text.Get("yard.unlink"));
            Name();
        }

        internal void Show(int there, bool gap)
        {
            if ((there, gap) != (_there, _gap))
            {
                (_there, _gap) = (there, gap);
                Show();
            }
        }

        // An old design may have a ring of any count. About a part on the ship the button is always mint, as the name there.
        private void Show()
        {
            var known = Array.IndexOf(Counts, Shown);
            _choice.Choose(known < 0 ? null : _choice.Buttons[known], !OfOne && Now == 1, SignOf(known < 0 ? 1 : Shown), Shown.CompareTo(_last));
            _last = Shown;
            ButtonLock.Set(_chain, _there > 1);
            Name();
        }

        private static string SignOf(int count)
        {
            return "copies-" + count.ToString(CultureInfo.InvariantCulture);
        }

        private void Select(int count)
        {
            _choice.Close(true);
            if (!OfOne)
            {
                Now = count == Now ? 1 : count;
                Show();
                _counted(Now);
            }
            else if (count != _there || _gap)
            {
                _counted(count);
            }
        }

        private void Name()
        {
            if (_text != null)
            {
                _choice.Handle.tooltip = _text.Format("yard.symmetry", "count", Shown.ToString(CultureInfo.InvariantCulture));
            }
        }
    }
}
