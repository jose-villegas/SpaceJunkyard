using System;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.World.Saves;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation
{
    // A new game takes the automatic save from the one before. If the player has not saved that one, it asks first.
    internal sealed partial class Launcher
    {
        private QuestionBox _question;
        private VisualElement _card;
        private Button _save;
        private Button _anyway;
        // Until the stored game is known, and whether it is saved.
        private Task _finding = Task.CompletedTask;
        private bool _unsaved;
        private OwnSaveResult _result;

        private void EnterQuestion(VisualElement root)
        {
            var dim = root.Q("question");
            _card = dim.Q("question-card");
            _save = dim.Q<Button>("question-save");
            _anyway = dim.Q<Button>("question-anyway");
            _question = new QuestionBox(dim, dim.Q<Button>("question-back"), _home);
            _save.clicked += SaveFirst;
            _anyway.clicked += OpenYard;
        }

        private void LeaveQuestion()
        {
            _question.Dispose();
            _save.clicked -= SaveFirst;
            _anyway.clicked -= OpenYard;
        }

        private async Task CheckSaved()
        {
            _unsaved = _stored.Loadable;
            _unsaved = _unsaved && !await GameStore.Own.HoldsAsync(_stored.Save, _catalog);
        }

        // What was tapped before the stored game is known waits for it.
        private async void Play()
        {
            _menu.SetEnabled(false);
            await _finding;
            if (this == null || !isActiveAndEnabled)
            {
                return;
            }
            if (!_unsaved)
            {
                OpenYard();
                return;
            }
            _menu.SetEnabled(true);
            _play.Focus();
            _result = OwnSaveResult.Done;
            ShowQuestion();
            _question.Open();
        }

        private async void SaveFirst()
        {
            _card.SetEnabled(false);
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
            _card.SetEnabled(true);
            _unsaved = _result != OwnSaveResult.Done;
            // Sent away while it was saving: the player stays here.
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
            _question.FocusBack();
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
            _card.Q<Label>("question-ask").text = text.Get(_result == OwnSaveResult.Done ? "menu.saveFirst" : "menu.notSaved");
            var note = text.Get("menu.saveLoses");
            _card.Q<Label>("question-note").text = full ? $"{text.Format("menu.savesFull", "n", OwnSaves.Most)}\n{note}" : note;
            _card.Q<Button>("question-back").text = text.Get("menu.back");
            _anyway.text = text.Get("menu.goOnAnyway");
            _save.text = text.Get("menu.saveAndGoOn");
            // Trying again would change nothing.
            _save.style.display = full ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void OpenYard()
        {
            _question.Close();
            _menu.SetEnabled(false);
            SceneManager.LoadSceneAsync("Shipyard");
        }
    }
}
