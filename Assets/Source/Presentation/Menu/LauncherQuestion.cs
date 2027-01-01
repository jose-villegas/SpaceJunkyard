using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // A new game takes the automatic save from the one before. If the player has not saved that one, or if nobody knows what
    // is stored, it asks first.
    internal sealed partial class Launcher
    {
        private Question _question;
        private bool _unsaved;
        private bool _keyboard;
        // The store was asked once more after the last tap.
        private bool _retried;
        // The player was told that the stored game stays. That holds even if the store answers after all.
        private bool _keeps;
        private OwnSaveResult _destination;
        private int _ownSlot;

        private void EnterQuestion(VisualElement root)
        {
            _question = new Question(root, () => Clock());
        }

        private void LeaveQuestion()
        {
            _question.Dispose();
        }

        private void Play()
        {
            _keyboard = InputInUse.UsedKeys(_play);
            _retried = false;
            _wanted = Way.NewGame;
            GoOn();
        }

        private void StartNewGame()
        {
            if (PossibleGame && _unread && !_retried)
            {
                // It may only have been in use for a moment.
                _retried = true;
                _wanted = Way.NewGame;
                FindGame();
                return;
            }
            _keeps = PossibleGame && (_unread || _stored == null || _searching && _ownSlot == 0);
            if (!_unsaved && !_keeps)
            {
                OpenYard();
                return;
            }
            if (_question.IsOpen)
            {
                return;
            }
            _question.Ask(_play, NewGameQuestion, OpenYard, SaveFirst, keyboard: _keyboard, holdForAction: true);
        }

        private void SaveFirst()
        {
            if (!_leaving && _ownSlot > 0 && _stored?.Save is { } save)
            {
                GameStore.Preserve(save, _ownSlot);
                OpenYard();
            }
        }

        private QuestionText NewGameQuestion()
        {
            var text = LocalizerHost.Current;
            var full = _destination == OwnSaveResult.Full;
            var note = text.Get(_keeps ? "menu.staysStored" : "menu.saveLoses");
            return new QuestionText
            {
                Level = _keeps || _destination != OwnSaveResult.Done ? MessageLevel.Error : MessageLevel.Warning,
                Title = _ => text.Get(_keeps ? "menu.notLoaded" : _destination == OwnSaveResult.Done ? "menu.saveFirst" : "menu.notSaved"),
                Reason = full ? $"{text.Format("menu.savesFull", "n", OwnSaves.Most)}\n{note}" : note,
                Do = text.Get(_keeps ? "menu.newGame" : "menu.dontSave"),
                Role = _keeps ? ButtonRole.Plain : ButtonRole.Take,
                Sign = Question.Onward,
                Save = _ownSlot <= 0 || _keeps ? null : text.Get("menu.save")
            };
        }

        private void OpenYard()
        {
            EnterScene(SceneNames.Shipyard, () =>
            {
                _question.KeepCovered();
                if (_keeps)
                {
                    GameStore.Auto.Refuse();
                }
                else
                {
                    GameStore.Auto.GiveUp();
                }
            });
        }
    }
}
