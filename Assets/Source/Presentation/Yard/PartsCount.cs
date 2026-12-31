using System;
using System.Globalization;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // How many of a part the list gives, all placed at once around the ship. The chosen count chosen again goes back to one. The
    // chain gives as many to the part that is chosen on the bench, or sets its copies free on one.
    internal sealed class PartsCount
    {
        private static readonly int[] Counts = { 1, 2, 3, 4, 6 };

        private readonly TrayChoice _choice;
        private readonly Button _one;
        private readonly Button _chain;
        private readonly FilterIcon _link;
        private readonly Action<int> _counted;
        private ILocalizer _text;
        // How many there are of the part that is chosen on the bench, or 0 without one.
        private int _there;
        // Where one was removed the chain can always even them out.
        private bool _gap;

        internal int Now { get; private set; } = 1;

        internal PartsCount(TrayChoice choice, Action<int> counted, Action linked)
        {
            _choice = choice;
            _counted = counted;
            foreach (var count in Counts)
            {
                _choice.Add(SignOf(count), SignOf(count), button => Select(button, count));
            }
            _one = _choice.Buttons[0];
            _chain = _choice.Add("copies-chain", "chain", _ =>
            {
                _choice.Close(true);
                linked();
            });
            _link = _chain.Q<FilterIcon>();
            _choice.Choose(_one, true, SignOf(1));
            Show(0, false);
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            for (var i = 0; i < Counts.Length; i++)
            {
                TrayChoice.Name(_choice.Buttons[i], Counts[i].ToString(CultureInfo.InvariantCulture));
            }
            Name();
        }

        internal void Show(int there, bool gap)
        {
            (_there, _gap) = (there, gap);
            _link.Show(Now == 1 ? "chain-open" : "chain");
            ButtonLock.Set(_chain, Differs());
        }

        private bool Differs()
        {
            return _there > 0 && (_gap || _there != Now);
        }

        private static string SignOf(int count)
        {
            return "copies-" + count.ToString(CultureInfo.InvariantCulture);
        }

        private void Select(Button choice, int count)
        {
            var usual = count == 1 || choice == _choice.Current;
            Now = usual ? 1 : count;
            _choice.Choose(usual ? _one : choice, usual, SignOf(Now));
            _counted(Now);
            Show(_there, _gap);
            Name();
            // The chain is next where it has something to do.
            if (!Differs())
            {
                _choice.Close(true);
            }
        }

        private void Name()
        {
            if (_text != null)
            {
                _choice.Handle.tooltip = _text.Format("yard.symmetry", "count", Now.ToString(CultureInfo.InvariantCulture));
                TrayChoice.Name(_chain, _text.Get(Now == 1 ? "yard.unlink" : "yard.link"));
            }
        }
    }
}
