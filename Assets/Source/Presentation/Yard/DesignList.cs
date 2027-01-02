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
    // Open lists built-in Mochi first, then the player's designs. The one on the bench is marked. One that does not open is grey
    // and says why; a file in use has no bin either.
    internal sealed class DesignList
    {
        internal const string MochiRow = "design-mochi";
        internal const string Row = "design-saved";
        internal const string Bin = "design-saved-delete";
        // In place of a path. No file has it.
        internal const string BuiltInPath = "";
        private const string OnBench = "yard.onBench";
        private const string BuiltIn = "yard.builtIn";
        private const string Chosen = "chosen";
        private const string Leaving = "leaving";
        private const string Faulty = "faulty";
        private const string WordsStyle = "design-words";
        private const string Dated = "design-date";
        private const string NameLabel = "design-saved-name";
        private const string Date = "yyyy-MM-dd";
        private const string Note = "design-saved-note";
        private const string DateAndTime = "yyyy-MM-dd HH:mm";
        private const int Milliseconds = 1000;
        private static readonly Dictionary<ShipFault, string> Reasons = new()
        {
            [ShipFault.Newer] = "yard.needsNewer", [ShipFault.UnknownPart] = "yard.unknownPart",
            [ShipFault.Damaged] = "yard.damaged", [ShipFault.Busy] = "yard.notNow"
        };

        private readonly VisualElement _design;
        private readonly VisualElement _list;
        private readonly VisualElement _head;
        private readonly ScrollView _choices;
        private readonly VisualElement _rows;
        private readonly Button _example;
        private readonly Label _mochi;
        private readonly Label _mochiNote;
        // Gives the keys to the yard once the list is gone.
        private readonly VisualElement _yard;
        // Names an icon for whoever asks, and presses it otherwise.
        private readonly Action<Button, Action> _connect;
        private ILocalizer _text;
        private IReadOnlyList<DesignEntry> _files;
        private int _first;
        // The path of the design on the bench.
        private string _onBench;
        // The design that was asked about, its place in the list, or -1 for the built-in one, and whether its bin was pressed.
        private (string Path, int Index, bool Bin) _asked = (null, -1, false);
        private bool _focusFirst;
        // On the way to the design on the bench, which waits for the layout.
        private bool _leading;

        internal bool IsOpen => _design.ClassListContains("choosing");
        // From one row to the next, as Mochi has it.
        private float Pitch => _example.resolvedStyle.height + _example.resolvedStyle.marginBottom;

        // Null is the built-in one.
        internal event Action<ShipFile> Opened;
        // With the name the player knows it by.
        internal event Action<ShipFile, string> Deleting;
        internal event Action Closed;

        internal DesignList(VisualElement root, VisualElement yard, Action<Button, Action> connect)
        {
            _design = root.Q("design");
            _list = root.Q("designs");
            _head = root.Q("designs-head");
            _choices = root.Q<ScrollView>("choices");
            _rows = root.Q("design-files");
            _example = root.Q<Button>(MochiRow);
            _mochi = root.Q<Label>("design-mochi-name");
            _mochiNote = root.Q<Label>("design-built-in");
            _yard = yard;
            _connect = connect;
            EdgeFades.Watch(_choices);
            _choices.RegisterCallback<GeometryChangedEvent>(_ => FocusFirst());
            _choices.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => FollowScroll());
            _example.RegisterCallback<GeometryChangedEvent>(_ => FollowScroll());
            _choices.verticalScroller.valueChanged += _ => FollowScroll();
            _choices.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => _choices.schedule.Execute(LeadToBench));
            connect(_example, () => Ask(null));
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            if (IsOpen)
            {
                Fill();
            }
        }

        // Shown again while it is open, after the file is gone, it stays where it is. Opening ends once all files are read.
        internal void Show(string mochi, IReadOnlyList<DesignEntry> files, string onBench, bool opening, bool takesKeys)
        {
            _mochi.text = mochi;
            (_files, _onBench) = (files, onBench);
            if (!IsOpen)
            {
                _choices.scrollOffset = Vector2.zero;
            }
            Fill();
            if (IsOpen)
            {
                if (opening && takesKeys)
                {
                    _focusFirst = true;
                    FocusFirst();
                }
                else if (takesKeys)
                {
                    // Once the new rows have a place to scroll to.
                    _choices.schedule.Execute(Focus);
                }
                return;
            }
            _design.AddToClassList("choosing");
            // Until the new visibility is resolved, Unity won't focus anything in the list.
            _focusFirst = true;
            FocusFirst();
        }

        internal void Close()
        {
            if (IsOpen)
            {
                _focusFirst = _leading = false;
                _design.RemoveFromClassList("choosing");
                // Unless the keys are elsewhere, as on Launch.
                if (_design.focusController.focusedElement is not VisualElement focused || _list.Contains(focused) || _head.Contains(focused))
                {
                    _yard.Focus();
                }
                Closed?.Invoke();
            }
        }

        // What was pressed last. If that design is gone, the nearest one that is left.
        internal Button Asked()
        {
            var row = Find(_asked.Path);
            if (row == null && _asked.Index >= 0 && _rows.childCount > 0)
            {
                row = _rows[Mathf.Clamp(_asked.Index - _first, 0, _rows.childCount - 1)];
            }
            return row == null ? _example : _asked.Bin ? row.Query<Button>().Last() : row.Q<Button>();
        }

        internal void Focus()
        {
            var asked = Asked();
            // One that does not open takes no keys, but its bin does.
            var target = asked.enabledInHierarchy ? asked : asked.parent.Q<Button>(Bin);
            (target ?? _example).Focus();
        }

        // One that does not open was tapped, so its file is looked at again.
        internal void Touched(VisualElement open)
        {
            SetAsked((string)open.parent.userData, false);
        }

        private void SetAsked(string path, bool bin)
        {
            _focusFirst = _leading = false;
            _asked = (path, Index(path), bin);
        }

        private void FocusFirst()
        {
            if (!_focusFirst || _list.resolvedStyle.visibility != Visibility.Visible)
            {
                return;
            }
            SetAsked(_onBench, false);
            if (_asked.Index < 0)
            {
                _example.Focus();
                return;
            }
            _leading = true;
            LeadToBench();
        }

        // Once the space for the rows before it is laid out. Whatever is pressed meanwhile ends it.
        private void LeadToBench()
        {
            if (!_leading || !(Pitch > 0))
            {
                return;
            }
            // The last ones cannot come to the top.
            var all = (_files.Count + 1) * Pitch - _example.resolvedStyle.marginBottom;
            var goal = Mathf.Clamp(all - _choices.contentViewport.layout.height, 0, _asked.Index * Pitch);
            if (_choices.contentContainer.layout.height < all - 1)
            {
                return;
            }
            _leading = false;
            _choices.scrollOffset = new Vector2(0, goal);
            ShowWindow();
            _choices.schedule.Execute(() =>
            {
                Focus();
                // A row with a long reason is higher than the others.
                _choices.ScrollTo(Asked());
            });
        }

        private int Index(string path)
        {
            for (var i = 0; i < _files.Count; i++)
            {
                if (_files[i].Path == path)
                {
                    return i;
                }
            }
            return -1;
        }

        // The row closes before the list is read anew.
        internal void Drop(string path, Action gone)
        {
            if (!IsOpen || Find(path) is not { } row || UiMotion.Reduced)
            {
                gone();
                return;
            }
            row.Query<Button>().ForEach(button => button.pickingMode = PickingMode.Ignore);
            row.style.height = row.layout.height;
            row.AddToClassList(Leaving);
            row.schedule.Execute(() => row.style.height = 0);
            _rows.schedule.Execute(gone).StartingIn((long)(Milliseconds * UiMotion.Middle));
        }

        private VisualElement Find(string path)
        {
            if (path == null)
            {
                return null;
            }
            foreach (var row in _rows.Children())
            {
                if ((string)row.userData == path)
                {
                    return row;
                }
            }
            return null;
        }

        // The keys may still be on a row that closes.
        private static void Press(VisualElement row, Action act)
        {
            if (!row.ClassListContains(Leaving))
            {
                act();
            }
        }

        private void Ask(ShipFile file)
        {
            SetAsked(file?.Path, false);
            Opened?.Invoke(file);
        }

        private void Fill()
        {
            _rows.Clear();
            _first = 0;
            MarkExample();
            ShowWindow();
        }

        // Another ship came to the bench, or this one was changed. The rows stay where they are.
        internal void MarkOnBench(string path)
        {
            if (path == _onBench)
            {
                return;
            }
            _onBench = path;
            MarkExample();
            foreach (var row in _rows.Children())
            {
                if (!row.ClassListContains(Faulty))
                {
                    var words = row.Q(className: WordsStyle);
                    var chosen = (string)row.userData == path;
                    ButtonRole.Mark(row.Q<Button>(Row), Chosen, chosen);
                    words.Q(Note)?.RemoveFromHierarchy();
                    if (chosen)
                    {
                        words.Add(OnBenchNote());
                    }
                }
            }
        }

        private void MarkExample()
        {
            var chosen = _onBench == BuiltInPath;
            _mochiNote.text = _text.Get(chosen ? OnBench : BuiltIn);
            ButtonRole.Mark(_example, Chosen, chosen);
        }

        private Label OnBenchNote() => Line(Note, "design-note", _text.Get(OnBench));

        private void FollowScroll()
        {
            if (IsOpen && _files.Count > 2)
            {
                ShowWindow();
            }
        }

        // Reserve space for unseen rows using Mochi's height and gap. Keep a neighbour for keyboard navigation.
        private void ShowWindow()
        {
            const int ExtraRows = 4;
            var pitch = Pitch;
            var height = _choices.contentViewport.layout.height;
            var ready = pitch > 0 && height > 0;
            var start = ready ? Mathf.FloorToInt(_choices.scrollOffset.y / pitch) - 2 : 0;
            var count = ready ? Mathf.CeilToInt(height / pitch) + ExtraRows : 2;
            var first = Mathf.Clamp(start, 0, Mathf.Max(0, _files.Count - count));
            var end = Mathf.Min(_files.Count, first + count);
            _rows.style.paddingTop = first == 0 ? 0 : first * pitch;
            _rows.style.paddingBottom = ready ? (_files.Count - end) * pitch : 0;
            Trim(first, end);
            while (_first > first)
            {
                InsertRow(_files[--_first].Inspect(), 0);
            }
            while (_first + _rows.childCount < end)
            {
                AddRow(_files[_first + _rows.childCount].Inspect());
            }
        }

        private void Trim(int first, int end)
        {
            while (_rows.childCount > 0 && _first < first)
            {
                _rows.RemoveAt(0);
                _first++;
            }
            while (_rows.childCount > 0 && _first + _rows.childCount > end)
            {
                _rows.RemoveAt(_rows.childCount - 1);
            }
            if (_rows.childCount == 0)
            {
                _first = first;
            }
        }

        private void AddRow(ShipFile file) => InsertRow(file, _rows.childCount);

        private void InsertRow(ShipFile file, int index)
        {
            var row = new VisualElement { userData = file.Path };
            var chosen = file.Path == _onBench && file.Fault == ShipFault.None;
            row.AddToClassList("design-line");
            var open = new Button { name = Row };
            open.AddToClassList("design-row");
            open.AddToClassList(ButtonRole.Choice);
            ButtonRole.Mark(open, Chosen, chosen);
            _connect(open, () => Press(row, () => Ask(file)));
            if (file.Fault != ShipFault.None)
            {
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList("mark");
                open.Add(mark);
            }
            open.Add(Words(file, chosen));
            row.Add(open);
            if (file.Fault != ShipFault.None)
            {
                row.AddToClassList(Faulty);
                open.SetEnabled(false);
            }
            if (file.Deletable)
            {
                AddBin(row, file);
            }
            NameIfCut(open);
            _rows.Insert(index, row);
            ClayFaces.Dress(row);
        }

        // The full name of one that does not fit, for whoever asks.
        private static void NameIfCut(Button open)
        {
            var name = open.Q<Label>(className: "design-name");
            name.RegisterCallback<GeometryChangedEvent>(_ =>
                open.tooltip = RoleText.SizeOf(name, name.text).x > name.contentRect.width + 1 ? name.text : null);
        }

        private VisualElement Words(ShipFile file, bool chosen)
        {
            var words = new VisualElement { pickingMode = PickingMode.Ignore };
            words.AddToClassList(WordsStyle);
            var name = Line(NameLabel, "design-name", file.Name ?? Written(file, Date));
            name.EnableInClassList(Dated, file.Name == null);
            words.Add(name);
            if (file.Name == null)
            {
                words.Add(Line("design-saved-time", "design-time", Written(file, "HH:mm")));
            }
            if (file.Fault != ShipFault.None)
            {
                words.Add(Line(Note, "design-note", _text.Get(Reasons[file.Fault])));
            }
            else if (chosen)
            {
                words.Add(OnBenchNote());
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
            var bin = new Button { name = Bin, tooltip = _text.Get("yard.delete") };
            bin.AddToClassList("glyph");
            bin.AddToClassList(ButtonRole.TakeLight);
            bin.AddToClassList("bin");
            _connect(bin, () => Press(row, () =>
            {
                SetAsked(file.Path, true);
                Deleting?.Invoke(file, file.Name ?? Written(file, DateAndTime));
            }));
            row.Add(bin);
        }
    }
}
