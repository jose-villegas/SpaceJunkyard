using System;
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
        private bool _saving;
        private int _questionVisit;
        private OwnSaveResult _result;

        private void EnterQuestion(VisualElement root)
        {
            _question = new Question(root);
            _saving = false;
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
            if (_unread && !_retried)
            {
                // It may only have been in use for a moment.
                _retried = true;
                _wanted = Way.NewGame;
                FindGame();
                return;
            }
            _keeps = _unread || (_stored == null && _mayHold);
            if (!_unsaved && !_keeps)
            {
                OpenYard();
                return;
            }
            if (_question.IsOpen)
            {
                return;
            }
            _questionVisit++;
            _result = OwnSaveResult.Done;
            _question.Ask(_play, NewGameQuestion, OpenYard, SaveFirst, keyboard: _keyboard, holdForAction: true);
            _question.Busy(_saving);
        }

        private async void SaveFirst()
        {
            var question = _question;
            var visit = _questionVisit;
            var stored = _stored;
            _saving = true;
            question.Busy(true);
            OwnSaveResult result;
            try
            {
                result = await LoadingSign.Save(true, () => LoadingSteps.Write(LoadingStep.OwnSave,
                    () => GameStore.Own.SaveAsync(stored.Save, _catalog), OwnSaveResult.Failed), answer => answer == OwnSaveResult.Done);
            }
            catch (Exception problem)
            {
                Debug.LogException(problem, this);
                result = OwnSaveResult.Failed;
            }
            if (this == null || !isActiveAndEnabled || _question != question)
            {
                return;
            }
            _saving = false;
            if (_stored == stored)
            {
                _unsaved = result != OwnSaveResult.Done;
            }
            if (!question.IsOpen || visit != _questionVisit)
            {
                question.Busy(false);
                return;
            }
            _result = result;
            if (_result == OwnSaveResult.Done)
            {
                OpenYard();
                return;
            }
            if (_result == OwnSaveResult.Failed)
            {
                Debug.LogWarning($"The game could not be saved: {GameStore.Own.Problem}", this);
            }
            question.Settle();
            question.Refresh();
            question.Busy(false);
        }

        // First whether to save, then why that did not work.
        private QuestionText NewGameQuestion()
        {
            var text = LocalizerHost.Current;
            var full = _result == OwnSaveResult.Full;
            var note = text.Get(_keeps ? "menu.staysStored" : "menu.saveLoses");
            return new QuestionText
            {
                Level = _keeps || _result != OwnSaveResult.Done ? MessageLevel.Error : MessageLevel.Warning,
                Title = _ => text.Get(_keeps ? "menu.notLoaded" : _result == OwnSaveResult.Done ? "menu.saveFirst" : "menu.notSaved"),
                Reason = full ? $"{text.Format("menu.savesFull", "n", OwnSaves.Most)}\n{note}" : note,
                Do = text.Get(_keeps ? "menu.newGame" : "menu.dontSave"),
                Role = _keeps ? ButtonRole.Plain : ButtonRole.Take,
                Sign = Question.Onward,
                Save = full || _keeps ? null : text.Get("menu.save")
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
