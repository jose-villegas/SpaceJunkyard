using System;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Menu
{
    // A new game takes the automatic save from the one before. If the player has not saved that one, or if nobody knows what
    // is stored, it asks first.
    internal sealed partial class Launcher
    {
        private Question _question;
        // Until the stored game is known, and whether it is saved.
        private Task _finding = Task.CompletedTask;
        private bool _unsaved;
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

        private async Task CheckSaved()
        {
            _unsaved = _stored.Loadable && !_refused;
            _unsaved = _unsaved && !await GameStore.Own.HoldsAsync(_stored.Save, _catalog);
        }

        // What was tapped before the stored game is known waits for it.
        private async void Play()
        {
            var keyboard = InputInUse.UsedKeys(_play);
            if (!await AwaitGame())
            {
                return;
            }
            if (_unread)
            {
                // It may only have been in use for a moment.
                _finding = FindGame();
                if (!await AwaitGame())
                {
                    return;
                }
            }
            if (!_unsaved && !_unread)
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
            _question.Ask(_play, NewGameQuestion, OpenYard, SaveFirst, keyboard: keyboard, holdForAction: true);
            _question.Busy(_saving);
        }

        // False if the player has left by then.
        private async Task<bool> AwaitGame()
        {
            if (_finding.IsCompleted)
            {
                return true;
            }
            ButtonLock.Set(_menu, false);
            await _finding;
            if (this == null || !isActiveAndEnabled)
            {
                return false;
            }
            ButtonLock.Set(_menu, true);
            return true;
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
                result = await GameStore.Own.SaveAsync(stored.Save, _catalog);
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
            var note = text.Get(_unread ? "menu.staysStored" : "menu.saveLoses");
            return new QuestionText
            {
                Level = _unread || _result != OwnSaveResult.Done ? MessageLevel.Error : MessageLevel.Warning,
                Title = _ => text.Get(_unread ? "menu.notLoaded" : _result == OwnSaveResult.Done ? "menu.saveFirst" : "menu.notSaved"),
                Reason = full ? $"{text.Format("menu.savesFull", "n", OwnSaves.Most)}\n{note}" : note,
                Do = text.Get(_unread ? "menu.newGame" : "menu.dontSave"),
                Role = _unread ? ButtonRole.Plain : ButtonRole.Take,
                Sign = Question.Onward,
                Save = full || _unread ? null : text.Get("menu.save")
            };
        }

        private void OpenYard()
        {
            _question.KeepCovered();
            ButtonLock.Set(_menu, false);
            GameStore.Auto.GiveUp();
            SceneManager.LoadSceneAsync(SceneNames.Shipyard);
        }
    }
}
