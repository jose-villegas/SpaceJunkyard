using System;
using System.Collections.Generic;
using System.Globalization;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Ships;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // Open lists built-in Mochi first, then the player's own design with its bin. A broken design is grey and says why;
    // a file in use keeps its open button and has no bin.
    internal sealed class DesignList
    {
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
        // In place of Cancel where the panel is small: in the title row.
        private readonly Button _close;
        // Gives the keys to the yard once the list is gone.
        private readonly VisualElement _yard;
        // Names an icon for whoever asks, and presses it otherwise.
        private readonly Action<Button, Action> _connect;
        private ILocalizer _text;
        // Null if the player has saved none.
        private ShipFile _file;
        // The bin the keys are being returned to.
        private Button _returned;
        private bool _focusFirst;

        internal bool IsOpen => _design.ClassListContains("choosing");

        internal event Action<ShipFile> Opened;
        // With the name the player knows it by.
        internal event Action<ShipFile, string> Deleting;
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
            _choices.RegisterCallback<GeometryChangedEvent>(_ => FocusFirst());
            root.Q<Button>("designs-cancel").clicked += () => GameSound.Press(Close);
            _close = root.Q<Button>("designs-close");
            connect(_close, Close);
            root.Q<Button>("design-mochi").clicked += Close;
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            _close.tooltip = text.Get("menu.cancel");
            if (IsOpen)
            {
                Fill();
            }
        }

        // Shown again while it is open, after the file is gone, it stays where it is.
        internal void Show(string mochi, ShipFile file, bool returnFocus)
        {
            _mochi.text = mochi;
            _file = file;
            Fill();
            if (IsOpen)
            {
                if (returnFocus)
                {
                    // Once the new rows have a place to scroll to.
                    _choices.schedule.Execute(Focus);
                }
                return;
            }
            _design.AddToClassList("choosing");
            _choices.scrollOffset = Vector2.zero;
            // Until the new visibility is resolved, Unity won't focus anything in the list.
            _focusFirst = true;
            FocusFirst();
        }

        internal void Close()
        {
            if (IsOpen)
            {
                _focusFirst = false;
                _design.RemoveFromClassList("choosing");
                // Unless the keys are elsewhere, as on Launch.
                if (_design.focusController.focusedElement is not VisualElement focused || _list.Contains(focused))
                {
                    _yard.Focus();
                }
                Closed?.Invoke();
            }
        }

        // The keys go back to the design that was asked about, or to Mochi if it is gone.
        internal void Focus()
        {
            var row = _rows.childCount > 0 ? _rows[0] : _choices.Q("design-mochi");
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

        private void FocusFirst()
        {
            if (!_focusFirst || _list.resolvedStyle.visibility != Visibility.Visible)
            {
                return;
            }
            _focusFirst = false;
            _choices.Q("design-mochi").Focus();
        }

        private void Fill()
        {
            _rows.Clear();
            if (_file != null)
            {
                AddRow(_file);
            }
        }

        private void AddRow(ShipFile file)
        {
            var row = new VisualElement();
            row.AddToClassList("design-line");
            var open = new Button { name = "design-saved" };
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
            open.Add(Words(file));
            row.Add(open);
            if (file.Fault is not (ShipFault.None or ShipFault.Busy))
            {
                row.AddToClassList("faulty");
                open.SetEnabled(false);
            }
            if (file.Deletable)
            {
                AddBin(row, file);
            }
            _rows.Add(row);
            ClayFaces.Dress(row);
        }

        private VisualElement Words(ShipFile file)
        {
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList("design-words");
            words.Add(Line("design-saved-name", "design-name", file.Name ?? Written(file, "yyyy-MM-dd")));
            if (file.Name == null)
            {
                words.Add(Line("design-saved-time", "design-time", Written(file, "HH:mm")));
            }
            if (file.Fault != ShipFault.None)
            {
                words.Add(Line("design-saved-note", "design-note", _text.Get(Reasons[file.Fault])));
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

        private void AddBin(VisualElement row, ShipFile file)
        {
            var bin = new Button { name = "design-saved-delete", tooltip = _text.Get("yard.delete") };
            bin.AddToClassList("glyph");
            bin.AddToClassList(ButtonRole.TakeLight);
            bin.AddToClassList("bin");
            _connect(bin, () => Deleting?.Invoke(file, file.Name ?? Written(file, "yyyy-MM-dd HH:mm")));
            row.Add(bin);
        }
    }
}
