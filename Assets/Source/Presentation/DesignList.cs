using System;
using System.Collections.Generic;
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
        private static readonly Dictionary<ShipFault, string> Reasons = new()
        {
            [ShipFault.Newer] = "yard.needsNewer", [ShipFault.UnknownPart] = "yard.unknownPart",
            [ShipFault.Damaged] = "yard.damaged", [ShipFault.Busy] = "yard.notNow"
        };

        private readonly VisualElement _design;
        private readonly ScrollView _choices;
        private readonly VisualElement _rows;
        private readonly Label _mochi;
        // Gives the keys to the yard once the list is gone.
        private readonly VisualElement _yard;
        // Names an icon for whoever asks, and presses it otherwise.
        private readonly Action<Button, Action> _connect;
        private ILocalizer _text;
        private IReadOnlyList<ShipFile> _files;
        // The row whose bin was pressed last. The keys return there.
        private int _asked;

        internal bool IsOpen => _design.ClassListContains("choosing");

        internal event Action<ShipFile> Opened;
        // With the name the player knows it by.
        internal event Action<ShipFile, string> Deleting;

        internal DesignList(VisualElement root, VisualElement yard, Action<Button, Action> connect)
        {
            _design = root.Q("design");
            _choices = root.Q<ScrollView>("choices");
            _rows = root.Q("design-files");
            _mochi = root.Q<Label>("design-mochi-name");
            _yard = yard;
            _connect = connect;
            EdgeFades.Watch(_choices);
            root.Q<Button>("designs-cancel").clicked += () => GameSound.Press(Close);
            root.Q<Button>("design-mochi").clicked += Close;
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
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
                if (_design.focusController.focusedElement is not VisualElement focused || _choices.Contains(focused))
                {
                    _yard.Focus();
                }
            }
        }

        // The keys go back to the row that was asked about, or to the one now in its place.
        internal void Focus()
        {
            var row = _rows.childCount > 0 ? _rows[Mathf.Min(_asked, _rows.childCount - 1)] : _choices.Q("design-mochi");
            (row.Query<Button>().Last() ?? row).Focus();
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
            var known = file.Name ?? file.Saved.ToString("yyyy-MM-dd");
            var open = new Button { name = name };
            open.AddToClassList("design-row");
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
            open.Add(Words(file, name, known));
            row.Add(open);
            if (file.Fault is not (ShipFault.None or ShipFault.Busy))
            {
                row.AddToClassList("faulty");
                open.SetEnabled(false);
            }
            if (file.Deletable)
            {
                AddBin(row, file, name, known);
            }
            _rows.Add(row);
        }

        private VisualElement Words(ShipFile file, string name, string known)
        {
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("design-words");
            words.Add(Line($"{name}-name", "design-name", known));
            if (file.Fault != ShipFault.None)
            {
                words.Add(Line($"{name}-note", "design-note", _text.Get(Reasons[file.Fault])));
            }
            else if (file.Kept)
            {
                // It may have the name of the design saved last.
                words.Add(Line($"{name}-note", "design-note", file.Saved.ToString("yyyy-MM-dd")));
            }
            return words;
        }

        private static Label Line(string name, string style, string text)
        {
            // A name from a file is only ever text.
            var line = new Label(text) { name = name, enableRichText = false, pickingMode = PickingMode.Ignore };
            line.AddToClassList(style);
            return line;
        }

        private void AddBin(VisualElement row, ShipFile file, string name, string known)
        {
            var bin = new Button { name = $"{name}-delete", tooltip = _text.Get("yard.delete") };
            bin.AddToClassList("glyph");
            bin.AddToClassList("takes");
            bin.AddToClassList("bin");
            _connect(bin, () =>
            {
                _asked = _rows.IndexOf(row);
                Deleting?.Invoke(file, known);
            });
            row.Add(bin);
        }
    }
}
