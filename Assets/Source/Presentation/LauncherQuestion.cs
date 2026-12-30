using System;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A new game takes the automatic save from the one before. If the player has not saved that one, or if nobody knows what
    // is stored, it asks first.
    internal sealed partial class Launcher
    {
        private QuestionBox _question;
        private VisualElement _card;
        private Button _save;
        private Button _lose;
        // Until the stored game is known, and whether it is saved.
        private Task _finding = Task.CompletedTask;
        private bool _unsaved;
        private OwnSaveResult _result;

        private void EnterQuestion(VisualElement root)
        {
            var dim = root.Q("question");
            _card = dim.Q("question-card");
            _save = dim.Q<Button>("question-save");
            _lose = dim.Q<Button>("question-lose");
            _question = new QuestionBox(dim, dim.Q<Button>("question-cancel"));
            _save.clicked += SaveFirst;
            _lose.clicked += OpenYard;
        }

        private void LeaveQuestion()
        {
            _question.Dispose();
            _save.clicked -= SaveFirst;
            _lose.clicked -= OpenYard;
        }

        private async Task CheckSaved()
        {
            _unsaved = _stored.Loadable && !_refused;
            _unsaved = _unsaved && !await GameStore.Own.HoldsAsync(_stored.Save, _catalog);
        }

        // What was tapped before the stored game is known waits for it.
        private async void Play()
        {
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
            _play.Focus();
            _result = OwnSaveResult.Done;
            ShowQuestion();
            _question.Open();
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
            // Cancel still works, and then the player stays here.
            ButtonLock.Set(_save, false);
            ButtonLock.Set(_lose, false);
            try
            {
                _result = await GameStore.Own.SaveAsync(_stored.Save, _catalog);
            }
            catch (Exception problem)
            {
                Debug.LogException(problem, this);
                _result = OwnSaveResult.Failed;
            }
            if (this == null || !isActiveAndEnabled)
            {
                return;
            }
            ButtonLock.Set(_save, true);
            ButtonLock.Set(_lose, true);
            _unsaved = _result != OwnSaveResult.Done;
            if (!_question.IsOpen)
            {
                return;
            }
            if (!_unsaved)
            {
                OpenYard();
                return;
            }
            if (_result == OwnSaveResult.Failed)
            {
                Debug.LogWarning($"The game could not be saved: {GameStore.Own.Problem}", this);
            }
            ShowQuestion();
            _question.FocusCancel();
        }

        // First whether to save, then why that did not work.
        private void ShowQuestion()
        {
            var text = LocalizerHost.Current;
            if (text == null)
            {
                return;
            }
            var full = _result == OwnSaveResult.Full;
            _card.Q<Label>("question-ask").text =
                text.Get(_unread ? "menu.notLoaded" : _result == OwnSaveResult.Done ? "menu.saveFirst" : "menu.notSaved");
            var note = text.Get(_unread ? "menu.staysStored" : "menu.saveLoses");
            _card.Q<Label>("question-note").text = full ? $"{text.Format("menu.savesFull", "n", OwnSaves.Most)}\n{note}" : note;
            _card.Q<Button>("question-cancel").text = text.Get("menu.cancel");
            _lose.text = text.Get(_unread ? "menu.newGame" : "menu.dontSave");
            // What nobody could read stays stored, so nothing is lost.
            ButtonRole.Give(_lose, _unread ? ButtonRole.Plain : ButtonRole.Take);
            _save.text = text.Get("menu.save");
            // Trying again would change nothing, and what nobody could read cannot be saved.
            _save.style.display = full || _unread ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void OpenYard()
        {
            _question.Close();
            ButtonLock.Set(_menu, false);
            GameStore.Auto.GiveUp();
            SceneManager.LoadSceneAsync(SceneNames.Shipyard);
        }
    }
}
