using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI.Controls
{
    // What a question says. Asked for again whenever something of it changes, also the language.
    internal struct QuestionText
    {
        internal MessageLevel Level;
        // Gets the name, perhaps without its end.
        internal Func<string, string> Title;
        internal string Name;
        internal string Reason;
        internal string Do;
        internal string Role;
        internal string Sign;
        internal string Save;
    }

    // The card of a question on a dimmed screen: a sign for how serious it is, what is asked, what happens then, and the
    // answers, Cancel before the one that does it. The caller gives words and a role, never a colour. It is built here, so that
    // every screen can have one; its look is in Question.uss. Dialog has the keys and the taps.
    internal sealed class Question : IDisposable
    {
        internal const string Onward = "question-onward";
        internal const string Erase = "question-erase";
        internal const string Bin = "question-bin";
        internal const string Coins = "question-coins";
        internal const string Disk = "question-disk";

        // A repeated press must not answer a question that just opened or changed.
        internal const float SettleSeconds = 0.2f;

        // The words are laid out a little narrower than their box, less than half a point, and measured without that.
        private const float Rounding = 1;
        private const float CompactWidth = 320;
        private const float DesktopWidth = 360;
        private const float MaxShare = 0.94f;
        private const float TwoLines = 2.5f;

        private readonly VisualElement _dim = new() { name = "ask" };
        private readonly VisualElement _card = new() { name = "ask-box" };
        private readonly RoleText _title = new() { name = "ask-question", pickingMode = PickingMode.Ignore };
        private readonly RoleText _reason = new() { name = "ask-note", pickingMode = PickingMode.Ignore };
        private readonly Button _save = new() { name = "ask-save" };
        private readonly Button _cancel = new() { name = "ask-cancel" };
        private readonly Button _do = new() { name = "ask-yes" };
        private readonly Dialog _dialog;
        private readonly WaitingDots _waiting;
        private readonly SafeArea _area = new() { name = "ask-safe" };
        private Func<QuestionText> _text;
        private Action _chosen;
        private Action _keeping;
        private string _sign;
        private bool _holdForAction;

        internal event Action<bool> Covers
        {
            add => _dialog.Covers += value;
            remove => _dialog.Covers -= value;
        }

        internal bool IsOpen => _dialog.IsOpen;

        internal Question(VisualElement root, Func<double> now = null)
        {
            _dim.AddToClassList("question");
            _area.AddToClassList("question-area");
            _card.AddToClassList("question-card");
            var heading = new VisualElement { pickingMode = PickingMode.Ignore };
            heading.AddToClassList("question-heading");
            var sign = new VisualElement { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("question-sign");
            _title.AddToClassList("question-title");
            _reason.AddToClassList("question-reason");
            var answers = new VisualElement { pickingMode = PickingMode.Ignore };
            answers.AddToClassList("question-answers");
            heading.Add(sign);
            heading.Add(_title);
            answers.Add(_save);
            answers.Add(_cancel);
            answers.Add(_do);
            _card.Add(heading);
            _card.Add(_reason);
            _card.Add(answers);
            _area.Add(_card);
            _dim.Add(_area);
            root.Add(_dim);
            _save.AddToClassList("question-save");
            ButtonRole.Give(_cancel, ButtonRole.Plain);
            ButtonRole.Give(_save, ButtonRole.Go);
            _save.style.display = DisplayStyle.None;
            ButtonRole.Give(_do, ButtonRole.Plain);
            _waiting = new WaitingDots();
            _save.Add(_waiting);
            ClayFaces.Dress(_dim);
            _dialog = new Dialog(_dim, _card, _cancel, Cancel, now ?? (() => UnityEngine.Time.realtimeSinceStartupAsDouble));
            Answer(_save, () => _keeping());
            Answer(_cancel, Close);
            Answer(_do, Choose);
            // Another screen has another width for the title, and another language may have another font, which comes later
            // than its words.
            _title.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (IsOpen)
                {
                    SayTitle(_text());
                }
            });
            _reason.RegisterCallback<GeometryChangedEvent>(_ => FitReason());
            _area.RegisterCallback<GeometryChangedEvent>(_ => FitReason());
        }

        public void Dispose()
        {
            _dialog.Dispose();
        }

        internal void Ask(VisualElement opener, Func<QuestionText> text, Action chosen, Action keeping = null,
            Action returnFocus = null, bool? keyboard = null, bool holdForAction = false)
        {
            if (IsOpen)
            {
                return;
            }
            _text = text;
            _chosen = chosen;
            _keeping = keeping;
            _holdForAction = holdForAction;
            Busy(false);
            ShowText();
            _dialog.Open(opener, returnFocus, keyboard ?? InputInUse.UsedKeys(opener));
        }

        internal void Refresh(Language language = null)
        {
            if (language != null)
            {
                GameLanguage.ApplyFont(_dim, language);
            }
            if (IsOpen)
            {
                ShowText();
            }
        }

        internal void Busy(bool waiting)
        {
            ButtonLock.Set(_save, !waiting);
            ButtonLock.Set(_do, !waiting);
            _waiting.Waiting = waiting;
            _save.EnableInClassList("waiting", waiting);
            if (IsOpen)
            {
                _dialog.FocusCancel();
            }
        }

        internal void Settle()
        {
            _dialog.Invalidate();
        }

        internal void Close()
        {
            _waiting.Waiting = false;
            _dialog.Close();
        }

        internal void KeepCovered()
        {
            _waiting.Waiting = false;
            _dialog.KeepCovered();
        }

        private void ShowText()
        {
            var text = _text();
            foreach (var (level, look) in MessageLevels.Looks)
            {
                _card.EnableInClassList(look, level == text.Level);
            }
            _reason.Say(text.Reason);
            _cancel.text = LocalizerHost.Current.Get("menu.cancel");
            _do.text = text.Do;
            _save.text = text.Save;
            _save.style.display = text.Save == null ? DisplayStyle.None : DisplayStyle.Flex;
            _card.EnableInClassList("three-answers", text.Save != null);
            ButtonRole.Give(_do, text.Role);
            if (_sign != text.Sign)
            {
                if (_sign != null)
                {
                    _do.RemoveFromClassList(_sign);
                }
                _sign = text.Sign;
                if (_sign != null)
                {
                    _do.AddToClassList(_sign);
                }
                _do.EnableInClassList("signed", _sign != null);
            }
            SayTitle(text);
            FitReason();
        }

        private void FitReason()
        {
            if (!_dialog.IsOpen || !(_area.contentRect.width > 0))
            {
                return;
            }
            var normal = _area.Compact ? CompactWidth : DesktopWidth;
            var padding = _card.resolvedStyle.paddingLeft + _card.resolvedStyle.paddingRight;
            var width = Mathf.Min(normal, _area.contentRect.width * MaxShare) - padding;
            var line = RoleText.SizeOf(_reason, words: "A", width: width).y;
            _card.EnableInClassList("long-reason", RoleText.SizeOf(_reason, _reason.Words, width).y > TwoLines * line);
        }

        private void SayTitle(in QuestionText text)
        {
            if (text.Name == null)
            {
                _title.Say(text.Title(null));
                return;
            }
            _title.SayAbout(text.Title, text.Name, _title.contentRect.width - Rounding);
        }

        private void Answer(Button button, Action act)
        {
            // A captured release is delivered to its button even when it skips the dim's callbacks.
            button.RegisterCallback<PointerUpEvent>(_dialog.LiftOnAnswer, TrickleDown.TrickleDown);
            button.clicked += () =>
            {
                if (_dialog.Takes(button))
                {
                    GameSound.Press(act);
                }
            };
        }

        private void Cancel()
        {
            GameSound.Press(Close);
        }

        private void Choose()
        {
            if (!_holdForAction)
            {
                Close();
            }
            _chosen();
        }
    }
}
