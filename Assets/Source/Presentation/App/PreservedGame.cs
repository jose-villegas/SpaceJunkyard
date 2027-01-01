using System;
using System.Threading.Tasks;
using Shared.Persistence;
using SpaceJunkyard.World.Saves;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // The automatic slot still holds this game until its own write has been confirmed.
    internal sealed class PreservedGame
    {
        private readonly OwnSaves _own;
        private readonly GameSave _old;
        private readonly int _slot;
        private Task<SaveAnswer<GameSave>> _write;
        private Task<bool> _receipt;
        private bool _delayed;
        private double _retryAt;

        internal bool Failed { get; private set; }
        internal bool Writing => _write is { IsCompleted: false };
        internal bool Confirmed => _receipt is { IsCompletedSuccessfully: true } && _receipt.Result;
        internal event Action FailedChanged;

        internal PreservedGame(OwnSaves own, GameSave old, int slot)
        {
            (_own, _old, _slot) = (own, old, slot);
        }

        internal void Start(double now)
        {
            _retryAt = now + SaveRhythm.Soon;
            _write = null;
            _delayed = Debug.isDebugBuild && LoadingSteps.Chosen(LoadingStep.OwnSave) != LoadingEffect.None;
            _receipt = Write();
        }

        internal bool Ready(double now, bool flush)
        {
            if (Stored(flush))
            {
                return true;
            }
            if (_receipt == null || _receipt.IsCompleted && (flush || now >= _retryAt))
            {
                Start(now);
                return Stored(flush);
            }
            return false;
        }

        private bool Stored(bool flush)
        {
            if (flush)
            {
                _own.Flush();
            }
            return Confirmed ||
                flush && !_delayed && _write is { IsCompletedSuccessfully: true } && _write.Result.Status == SaveStatus.Done;
        }

        private async Task<bool> Write()
        {
            var stored = false;
            try
            {
                stored = await LoadingWork.Save(true, () => LoadingSteps.Write(LoadingStep.OwnSave, Store, false), answer => answer);
            }
            catch (Exception problem) when (problem is not OperationCanceledException)
            {
                Debug.LogWarning($"The game could not be saved: {problem.Message}");
            }
            if (Failed != !stored)
            {
                Failed = !stored;
                FailedChanged?.Invoke();
            }
            return stored;
        }

        private async Task<bool> Store()
        {
            _write = _own.Enqueue(_old, _slot);
            var answer = await _write;
            if (answer.Status != SaveStatus.Done)
            {
                Debug.LogWarning($"The game could not be saved: {answer.Status}: {answer.Detail}");
            }
            return answer.Status == SaveStatus.Done;
        }
    }
}
