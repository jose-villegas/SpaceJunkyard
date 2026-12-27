using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Shared.Localization;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // The designs Open lists over the figures: Mochi first, built in, then the player's own, and last those that do not
    // open. These are grey, say why, and can only be deleted.
    internal sealed class DesignList
    {
        private const string Moment = "yyyy-MM-dd HH:mm";
        private static readonly Dictionary<ShipFault, string> Reasons = new()
        {
            [ShipFault.Newer] = "yard.needsNewer", [ShipFault.UnknownPart] = "yard.unknownPart",
            [ShipFault.Damaged] = "yard.damaged", [ShipFault.Busy] = "yard.notNow"
        };

        private readonly VisualElement _design;
        private readonly VisualElement _list;
        private readonly ScrollView _choices;
        private readonly VisualElement _rows;
        private readonly Label _mochi;
        // In place of Cancel where the panel is small: beside the list, so it takes no room from the rows.
        private readonly Button _close;
        // Gives the keys to the yard once the list is gone.
        private readonly VisualElement _yard;
        // Names an icon for whoever asks, and presses it otherwise.
        private readonly Action<Button, Action> _connect;
        private ILocalizer _text;
        private IReadOnlyList<ShipFile> _files;
        // The row whose bin was pressed last. The keys return there.
        private int _asked;
        // The bin the keys are being returned to.
        private Button _returned;

        internal bool IsOpen => _design.ClassListContains("choosing");

        internal event Action<ShipFile> Opened;
        // With the name the player knows it by, and the time of a copy that may share its name.
        internal event Action<ShipFile, string, string> Deleting;
        internal event Action Closed;

        internal DesignList(VisualElement root, VisualElement yard, Action<Button, Action> connect)
        {
            _design = root.Q("design");
            _list = root.Q("designs");
            _choices = root.Q<ScrollView>("choices");
            _rows = root.Q("design-files");
            _mochi = root.Q<Label>("design-mochi-name");
            _yard = yard;
            _connect = connect;
            EdgeFades.Watch(_choices);
            root.Q<Button>("designs-cancel").clicked += () => GameSound.Press(Close);
            _close = root.Q<Button>("designs-close");
            connect(_close, Close);
            root.Q<Button>("design-mochi").clicked += Close;
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _close.tooltip = text.Get("yard.dismiss");
            if (IsOpen)
            {
                Fill();
            }
        }

        // Shown again while it is open, after a file is gone, it stays where it is.
        internal void Show(string mochi, IReadOnlyList<ShipFile> files)
        {
            _mochi.text = mochi;
            _files = files;
            Fill();
            if (IsOpen)
            {
                // Once the new rows have a place to scroll to.
                _choices.schedule.Execute(Focus);
                return;
            }
            _design.AddToClassList("choosing");
            _choices.Q("design-mochi").Focus();
            _choices.scrollOffset = Vector2.zero;
        }

        internal void Close()
        {
            if (IsOpen)
            {
                _design.RemoveFromClassList("choosing");
                // Unless the keys are elsewhere, as on Launch.
                if (_design.focusController.focusedElement is not VisualElement focused || _list.Contains(focused))
                {
                    _yard.Focus();
                }
                Closed?.Invoke();
            }
        }

        // The keys go back to the row that was asked about, or to the one now in its place.
        internal void Focus()
        {
            var row = _rows.childCount > 0 ? _rows[Mathf.Min(_asked, _rows.childCount - 1)] : _choices.Q("design-mochi");
            _returned = row.Query<Button>().Last();
            (_returned ?? row).Focus();
        }

        // True once for a button that got the keys back. The player just used it, so it need not be named.
        internal bool GotBack(Button button)
        {
            var back = _returned == button;
            _returned = null;
            return back;
        }

        private void Fill()
        {
            _rows.Clear();
            var copies = 0;
            foreach (var file in _files.OrderBy(file => file.Fault != ShipFault.None))
            {
                AddRow(file, file.Kept ? $"design-kept-{++copies}" : "design-saved");
            }
        }

        private void AddRow(ShipFile file, string name)
        {
            var row = new VisualElement();
            row.AddToClassList("design-line");
            var open = new Button { name = name };
            open.AddToClassList("design-row");
            open.AddToClassList(ButtonRole.Plain);
            open.clicked += () =>
            {
                Close();
                GameSound.Press(() => Opened?.Invoke(file));
            };
            if (file.Fault != ShipFault.None)
            {
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList("mark");
                open.Add(mark);
            }
            open.Add(Words(file, name));
            row.Add(open);
            if (file.Fault is not (ShipFault.None or ShipFault.Busy))
            {
                row.AddToClassList("faulty");
                open.SetEnabled(false);
            }
            if (file.Deletable)
            {
                AddBin(row, file, name);
            }
            _rows.Add(row);
            ClayFaces.Dress(row);
        }

        private VisualElement Words(ShipFile file, string name)
        {
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("design-words");
            words.Add(Line($"{name}-name", "design-name", file.Name ?? Written(file, "yyyy-MM-dd")));
            // Copies often share the name of the design saved last.
            if (file.Name == null || file.Kept)
            {
                words.Add(Line($"{name}-time", "design-time", Written(file, file.Name == null ? "HH:mm" : Moment)));
            }
            if (file.Fault != ShipFault.None)
            {
                words.Add(Line($"{name}-note", "design-note", _text.Get(Reasons[file.Fault])));
            }
            return words;
        }

        // The same everywhere, whatever calendar the device follows.
        private static string Written(ShipFile file, string format)
        {
            return file.Saved.ToString(format, CultureInfo.InvariantCulture);
        }

        private static Label Line(string name, string style, string text)
        {
            // A name from a file is only ever text.
            var line = new Label(text) { name = name, enableRichText = false, pickingMode = PickingMode.Ignore };
            line.AddToClassList(style);
            return line;
        }

        private void AddBin(VisualElement row, ShipFile file, string name)
        {
            var bin = new Button { name = $"{name}-delete", tooltip = _text.Get("yard.delete") };
            bin.AddToClassList("glyph");
            bin.AddToClassList(ButtonRole.TakeLight);
            bin.AddToClassList("bin");
            var written = Written(file, Moment);
            var time = file.Name != null && file.Kept ? written : null;
            _connect(bin, () =>
            {
                _asked = _rows.IndexOf(row);
                Deleting?.Invoke(file, file.Name ?? written, time);
            });
            row.Add(bin);
        }
    }
}
