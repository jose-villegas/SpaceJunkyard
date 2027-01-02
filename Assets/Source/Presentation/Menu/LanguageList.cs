using System;
using System.Collections.Generic;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // The languages in a pop-up over Settings: Auto first, then each in its own name and script. The button in Settings
    // opens it and shows the choice.
    internal sealed class LanguageList : IDisposable
    {
        // A column of the list where the pop-up is slim, margins included, in points: two fit, and the longest names take
        // two lines.
        private const float SlimColumn = 200;
        // Several languages to a row where the screen is wide, but no more than the eye takes in at once.
        private const int MostColumns = 4;
        private const string Automatic = "auto";

        private readonly VisualElement _sheet;
        private readonly Button _choice;
        private readonly ScrollView _choices;
        private readonly ScrollViewCarousel _carousel;
        private readonly EdgeFades _fades;
        private readonly VisualElement _safe;
        private readonly IVisualElementScheduledItem _refit;
        private readonly Button _close;
        private readonly Button _automatic;
        // Which layout the pop-up's words were last measured in: usual, compact or slim.
        private int _measuredIn = -1;
        private bool _open;
        // Where Cancel arrives while the pop-up is open: the panel's root, as when nothing has focus.
        private VisualElement _keys;

        internal VisualElement Popup { get; }

        internal LanguageList(VisualElement popup, VisualElement sheet)
        {
            Popup = popup;
            _sheet = sheet;
            _choice = sheet.Q<Button>("language-choice");
            _choices = popup.Q<ScrollView>("choices");
            _safe = popup.Q("language-safe");
            _carousel = new ScrollViewCarousel(_choices) { MostColumns = MostColumns };
            _close = popup.Q<Button>("language-close");
            // The same tree enabled again opens closed.
            popup.style.display = DisplayStyle.None;
            sheet.SetEnabled(true);
            sheet.style.opacity = StyleKeyword.Null;
            _refit = _safe.schedule.Execute(Refit);
            _refit.Pause();
            // The carousel brings a focused language to the middle itself.
            _fades = EdgeFades.Watch(_choices, false);
            _choice.clicked += Open;
            popup.RegisterCallback<ClickEvent>(CloseOnDim);
            _close.clicked += Close;
            _safe.RegisterCallback<GeometryChangedEvent>(FitColumns);
            _automatic = AddChoice(null);
        }

        public void Dispose()
        {
            _carousel.Dispose();
            _choices.Clear();
            _choice.clicked -= Open;
            Popup.UnregisterCallback<ClickEvent>(CloseOnDim);
            _close.clicked -= Close;
            ForgetKeys();
            _refit.Pause();
            _safe.UnregisterCallback<GeometryChangedEvent>(FitColumns);
        }

        // Once the words are there, as the languages come with them.
        internal void Fill()
        {
            var entries = new List<VisualElement> { _automatic };
            foreach (var language in GameLanguage.Selection.Languages)
            {
                var button = AddChoice(language);
                button.text = language.Name;
                GameLanguage.ApplyFont(button, language);
                entries.Add(button);
            }
            _carousel.SetEntries(entries);
            ClayFaces.Dress(_choices);
            MarkSelection();
        }

        internal void Translate(ILocalizer text)
        {
            Popup.Q<Label>("language-title").text = text.Get("menu.language");
            _close.text = text.Get("menu.back");
            _automatic.text = text.Get("menu.auto");
            MarkSelection();
            // Auto in another language takes another width, and the list may regroup and reach further.
            _carousel.Relayout();
            _fades.Refresh();
        }

        private Button AddChoice(Language language)
        {
            var button = new Button(() => Choose(language)) { name = language?.Code ?? Automatic, userData = language };
            button.AddToClassList(ButtonRole.Choice);
            return button;
        }

        // A tap on a language picks it and closes the pop-up.
        private void Choose(Language language)
        {
            var selection = GameLanguage.Selection;
            selection.Choose(language);
            selection.Save();
            // Auto and the explicit device language can have identical text.
            MarkSelection();
            Close();
        }

        // Over Settings, with the choice across the middle and focused, so that keys go on from it.
        private void Open()
        {
            _open = true;
            Popup.style.display = DisplayStyle.Flex;
            // Keys stay in the pop-up, and Settings doesn't show through around it. Clear rather than hidden, so that the
            // language button can take the keys back the moment the pop-up closes.
            ButtonLock.Set(_sheet, false);
            _sheet.style.opacity = 0;
            ForgetKeys();
            _keys = Popup.panel.visualTree;
            _keys.RegisterCallback<NavigationCancelEvent>(CloseOnCancel);
            var chosen = Chosen();
            _carousel.Centre(chosen);
            _carousel.Entries[chosen].Focus();
            _fades.Refresh();
        }

        private void Close()
        {
            if (!_open)
            {
                return;
            }
            _open = false;
            ForgetKeys();
            Popup.style.display = DisplayStyle.None;
            ButtonLock.Set(_sheet, true);
            _sheet.style.opacity = StyleKeyword.Null;
            _choice.Focus();
        }

        // Only a tap on the dim itself, not on the languages or between them.
        private void CloseOnDim(ClickEvent evt)
        {
            if (evt.target == Popup)
            {
                Close();
            }
        }

        // Cancel, from a language or from the root once a tap between languages has taken the focus away.
        private void CloseOnCancel(NavigationCancelEvent evt)
        {
            if (!_open)
            {
                return;
            }
            Close();
            evt.StopPropagation();
        }

        private void ForgetKeys()
        {
            _keys?.UnregisterCallback<NavigationCancelEvent>(CloseOnCancel);
            _keys = null;
        }

        // The safe area marks itself compact or slim once laid out, as on a phone or at a larger size, where the languages
        // take smaller words. They are measured again once those words are styled.
        private void FitColumns(GeometryChangedEvent evt)
        {
            var layout = _safe.ClassListContains("slim") ? 2 : _safe.ClassListContains("compact") ? 1 : 0;
            if (layout == _measuredIn)
            {
                return;
            }
            _measuredIn = layout;
            // Once, after however many changes this frame.
            _refit.ExecuteLater(0);
        }

        private void Refit()
        {
            _carousel.EntryWidth = _measuredIn == 2 ? SlimColumn : 0;
            _carousel.Relayout();
        }

        private int Chosen()
        {
            var entries = _carousel.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].userData == GameLanguage.Selection.Choice)
                {
                    return i;
                }
            }
            return 0;
        }

        // The chosen language is marked in the list, and its button in Settings shows it in its own name and script.
        private void MarkSelection()
        {
            // The first translation comes before the languages are listed.
            if (_carousel.Entries.Count == 0)
            {
                return;
            }
            var choice = GameLanguage.Selection.Choice;
            foreach (var button in _carousel.Entries)
            {
                ButtonRole.Mark(button, "selected", button.userData == choice);
            }
            _choice.text = ((TextElement)_carousel.Entries[Chosen()]).text;
            if (choice == null)
            {
                // Auto reads in the language of the menu.
                _choice.style.unityFontDefinition = StyleKeyword.Null;
            }
            else
            {
                GameLanguage.ApplyFont(_choice, choice);
            }
        }
    }
}
