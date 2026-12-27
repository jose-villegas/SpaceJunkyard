using System;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // What a question says. Asked for again whenever something of it changes, also the language.
    internal struct QuestionText
    {
        internal MessageLevel Level;
        // Gets the name, perhaps without its end.
        internal Func<string, string> Title;
        internal string Name;
        internal string Reason;
        internal string Cancel;
        internal string Do;
    }

    // The card of a question on a dimmed screen: a sign for how serious it is, what is asked, what happens then, and the
    // answers, Cancel before the one that does it. The caller gives words and a role, never a colour. It is built here, so that
    // every screen can have one; its look is in Question.uss. QuestionBox has the keys and the taps.
    internal sealed class Question : IDisposable
    {
        // A second tap of the finger that asked must not answer.
        internal const float SettleSeconds = 0.3f;
        private const float FadeSeconds = 0.15f;
        // More than two lines of the title, and less than three.
        private const float MostLines = 2.5f;
        // The words are laid out a little narrower than their box, less than half a point, and measured without that.
        private const float Rounding = 1;

        private readonly VisualElement _dim = new() { name = "ask-dim" };
        private readonly VisualElement _card = new();
        private readonly RoleText _title = new() { name = "ask-title" };
        private readonly RoleText _reason = new() { name = "ask-reason" };
        private readonly Button _cancel = new() { name = "ask-no" };
        private readonly Button _do = new() { name = "ask-do" };
        private readonly QuestionBox _box;
        private Func<QuestionText> _text;
        private Action _chosen;

        // The screen behind has no fingers and no keys as long as this is so.
        internal event Action<bool> Covers;

        internal bool IsOpen => _box.IsOpen;

        // The role is that of the answer that does it, known from the start, so that its face is there when the card first comes.
        internal Question(VisualElement root, string role)
        {
            _dim.AddToClassList("question");
            var area = new SafeArea();
            area.AddToClassList("question-area");
            _card.AddToClassList("question-card");
            var heading = new VisualElement();
            heading.AddToClassList("question-heading");
            var sign = new VisualElement();
            sign.AddToClassList("question-sign");
            _title.AddToClassList("question-title");
            _reason.AddToClassList("question-reason");
            var answers = new VisualElement();
            answers.AddToClassList("question-answers");
            heading.Add(sign);
            heading.Add(_title);
            answers.Add(_cancel);
            answers.Add(_do);
            _card.Add(heading);
            _card.Add(_reason);
            _card.Add(answers);
            area.Add(_card);
            _dim.Add(area);
            root.Add(_dim);
            ButtonRole.Give(_cancel, ButtonRole.Plain);
            ButtonRole.Give(_do, role);
            ClayFaces.Dress(_dim);
            _box = new QuestionBox(_dim, _cancel, SettleSeconds, FadeSeconds);
            _box.Closed += Uncover;
            _do.clicked += Do;
            // Another screen has another width for the title, and another language may have another font, which comes later
            // than its words.
            _title.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (IsOpen)
                {
                    SayTitle(_text());
                }
            });
        }

        public void Dispose()
        {
            _box.Dispose();
            _box.Closed -= Uncover;
            _do.clicked -= Do;
            _dim.RemoveFromHierarchy();
        }

        internal void Ask(Func<QuestionText> text, Action chosen)
        {
            if (IsOpen)
            {
                return;
            }
            _text = text;
            _chosen = chosen;
            _box.Open();
            Refresh();
            Covers?.Invoke(true);
        }

        // Something of what it says is different now.
        internal void Refresh()
        {
            if (!IsOpen)
            {
                return;
            }
            var text = _text();
            foreach (var (level, look) in MessageLevels.Looks)
            {
                _card.EnableInClassList(look, level == text.Level);
            }
            _reason.Say(text.Reason);
            _cancel.text = text.Cancel;
            _do.text = text.Do;
            SayTitle(text);
        }

        // What it asks is no longer the same, so no tap on its way may answer it.
        internal void Settle()
        {
            _box.Settle();
        }

        internal void Close()
        {
            _box.Close();
        }

        // On two lines at most, so that the answers stay on a small phone. A longer name loses its end, never the question.
        private void SayTitle(in QuestionText text)
        {
            var name = text.Name;
            _title.Say(text.Title(RoleText.Literal(name)));
            var width = _title.contentRect.width - Rounding;
            if (!(width > 0))
            {
                return;
            }
            var most = MostLines * Height("A", width);
            for (var length = name.Length - 1; length > 0 && Height(_title.text, width) > most; length--)
            {
                // Never half a character.
                if (!char.IsHighSurrogate(name[length - 1]))
                {
                    _title.Say(text.Title(RoleText.Literal(name[..length].TrimEnd()) + "\u2026"));
                }
            }
        }

        private float Height(string words, float width)
        {
            return _title.MeasureTextSize(words, width, VisualElement.MeasureMode.AtMost, 0, VisualElement.MeasureMode.Undefined).y;
        }

        private void Do()
        {
            var chosen = _chosen;
            _box.Close();
            chosen();
        }

        private void Uncover()
        {
            Covers?.Invoke(false);
        }
    }
}
