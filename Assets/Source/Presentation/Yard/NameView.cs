using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // What a tap does with the typed name.
    internal enum NameAct
    {
        // Only names the unsaved ship.
        Keep,
        Rename,
        Save
    }

    // The name of the design in place of its figures: one line to write on, what is wrong with it, and what becomes of it.
    // The system keyboard only writes. Nothing happens to the design before a button is pressed.
    internal sealed class NameView
    {
        // A ship in no file, its first Save, and one that has a file.
        internal const string Draft = "names-draft";
        internal const string First = "names-first";
        internal const string Saved = "names-saved";
        private const string SaveTitle = "yard.saveTitle";
        private const string NameTitle = "yard.nameTitle";
        private const string SaveCopy = "yard.saveNew";
        private const string SaveFirst = "yard.save";
        private const string NameDone = "yard.nameDone";
        private const string RenameWord = "yard.rename";
        private const string Open = "naming";
        internal const string KeepButton = "name-keep";
        internal const string RenameButton = "name-rename";
        internal const string SaveButton = "name-save";

        private readonly VisualElement _panel;
        private readonly TextField _field;
        private readonly VisualElement _problem;
        private readonly Label _reason;
        private string _mode = Draft;
        private string _wrong;
        private ILocalizer _text;
        private bool _focus;
        private int _left = -1;

        internal bool IsOpen => _panel.ClassListContains(Open);
        // The same press of Escape or Back arrives once more, and only closed the keyboard.
        internal bool LeftField => _left == Time.frameCount;
        internal string Title => _mode == First ? SaveTitle : NameTitle;
        private string SaveKey => _mode == Saved ? SaveCopy : SaveFirst;

        internal event Action<NameAct, string> Submitted;
        internal event Action Closed;

        internal NameView(VisualElement root, Action<Button, Action> connect)
        {
            _panel = root.Q("design");
            _field = root.Q<TextField>("ship-name");
            _problem = root.Q("name-problem");
            _reason = root.Q<Label>("name-reason");
            foreach (var (name, act) in new[] { (KeepButton, NameAct.Keep), (RenameButton, NameAct.Rename), (SaveButton, NameAct.Save) })
            {
                connect(root.Q<Button>(name), () =>
                {
                    Refuse(null);
                    Submitted?.Invoke(act, _field.text);
                });
            }
            EdgeFades.Watch(root.Q<ScrollView>("name-view"));
            _field.RegisterCallback<GeometryChangedEvent>(_ => TakeKeys());
            _field.RegisterCallback<KeyDownEvent>(LeaveField, TrickleDown.TrickleDown);
            _field.RegisterCallback<InputEvent>(_ => Refuse(null));
        }

        internal void Translate(ILocalizer text)
        {
            _text = text;
            foreach (var (name, key) in new[] { (KeepButton, NameDone), (RenameButton, RenameWord), (SaveButton, SaveKey) })
            {
                _panel.Q(name).Q<Label>().text = text.Get(key);
            }
            Refuse(_wrong);
        }

        internal void Show(string mode, string name)
        {
            _mode = mode;
            foreach (var each in new[] { Draft, First, Saved })
            {
                _panel.EnableInClassList(each, each == mode);
            }
            _wrong = null;
            Translate(_text);
            _panel.AddToClassList(Open);
            Propose(name);
        }

        internal void Propose(string name)
        {
            _field.SetValueWithoutNotify(name);
            Refuse(null);
            _focus = true;
            TakeKeys();
            // Until the view is laid out, nothing in it takes the keys.
            _field.schedule.Execute(TakeKeys);
        }

        // Null takes the reason away again.
        internal void Refuse(string key)
        {
            _wrong = key;
            _problem.EnableInClassList("shown", key != null);
            if (key != null)
            {
                _reason.text = _text.Get(key);
            }
        }

        internal void Close()
        {
            if (IsOpen)
            {
                _focus = false;
                _panel.RemoveFromClassList(Open);
                Closed?.Invoke();
            }
        }

        // First the keyboard, which keeps what was typed.
        internal bool Blur()
        {
            if (_field.focusController?.focusedElement is not VisualElement focused || !_field.Contains(focused) && focused != _field)
            {
                return false;
            }
            var typed = _field.text;
            _left = Time.frameCount;
            _field.Blur();
            focused.Blur();
            _field.SetValueWithoutNotify(typed);
            return true;
        }

        private void TakeKeys()
        {
            if (_focus && IsOpen && _field.resolvedStyle.visibility == Visibility.Visible && _field.layout.width > 0)
            {
                _focus = false;
                _field.Focus();
                _field.SelectAll();
            }
        }

        private void LeaveField(KeyDownEvent evt)
        {
            if (IsOpen && evt.keyCode is KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Escape && Blur())
            {
                evt.StopImmediatePropagation();
            }
        }
    }
}
