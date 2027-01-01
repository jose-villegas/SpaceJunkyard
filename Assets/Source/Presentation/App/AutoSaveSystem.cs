using System;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // Saves the running game by itself, once a step is over. Between money and goods it waits for the next step.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class AutoSaveSystem : SystemBase
    {
        // A file that somebody else has for a moment fails once.
        private const int Outage = 2;
        private const string ReadPending = "The automatic save read has not finished.";

        private GameSnapshot _snapshot;
        private SaveRhythm _rhythm;
        private bool _preparing;
        // Since the last save that worked.
        private int _failures;
        private double _counted;
        // Goes up when a flight ends. An answer that comes later says nothing about the next one.
        private int _flight;

        // Why the last try came to nothing, or null.
        internal string Problem { get; private set; }
        // The player loses what comes from now on. Not said of a game that is not saved on purpose.
        internal bool Failing { get; private set; }
        internal event Action FailingChanged;

        // In real time. A test need not wait for it.
        internal Func<double> Clock { private get; set; } = () => UnityEngine.Time.realtimeSinceStartupAsDouble;

        private double Elapsed => SystemAPI.GetSingleton<GameDynamics>().ElapsedTime;
        // A flight opened without a yard has no design to save, and a cheat must not write over the last honest state. A game
        // that failed to load may be there in part.
        private bool CanSave => GameStore.Catalog != null && !SystemAPI.GetSingleton<Ledger>().Cheated &&
            !SystemAPI.HasSingleton<ComingGame>() &&
            _snapshot.FindMoment() == SaveMoment.Ready;

        protected override void OnCreate()
        {
            _snapshot = new GameSnapshot(EntityManager);
            RequireForUpdate<Ledger>();
            RequireForUpdate<GameDynamics>();
            RequireForUpdate<ShipSelection>();
        }

        // The next flight starts without the trouble of this one.
        protected override void OnStopRunning()
        {
            _flight++;
            _failures = 0;
            Problem = null;
            Judge(false);
        }

        protected override void OnUpdate()
        {
            Judge(_failures >= Outage && !SystemAPI.GetSingleton<Ledger>().Cheated);
            var now = Clock();
            if (_preparing || !_rhythm.Looks(now) || !CanSave || !_rhythm.IsDue(now, _snapshot.Mark(), Elapsed))
            {
                return;
            }
            if (!CanWrite(now))
            {
                return;
            }
            if (GameStore.Auto.IsFree)
            {
                Save();
            }
            else
            {
                Prepare();
            }
        }

        // The app may end without another word. Flush real writes, but leave the previous state if the slot is not ready
        // or if money and goods are still apart.
        internal void SaveNow()
        {
            var now = Clock();
            if (SystemAPI.HasSingleton<Ledger>() && SystemAPI.HasSingleton<ShipSelection>() && CanSave && !_preparing &&
                _rhythm.HasNews(_snapshot.Mark(), Elapsed) && CanWrite(now, flush: true))
            {
                // There may be room again since the last try. The store on this device has its answer when this returns.
                if (!GameStore.Auto.IsFree)
                {
                    Prepare();
                }
                if (GameStore.Auto.IsFree)
                {
                    Save();
                }
            }
            GameStore.Flush();
        }

        private bool CanWrite(double now, bool flush = false)
        {
            if (GameStore.ReadingAuto)
            {
                Report(ReadPending, _flight);
                return false;
            }
            return GameStore.CanReplaceOldGame(now, flush);
        }

        private async void Prepare()
        {
            var flight = _flight;
            _preparing = true;
            try
            {
                // A free slot is no save yet.
                if (await GameStore.Auto.PrepareAsync(GameStore.Catalog) is { } problem)
                {
                    Report(problem, flight);
                }
            }
            catch (Exception problem)
            {
                Report(problem.Message, flight);
            }
            finally
            {
                _preparing = false;
            }
        }

        private void Judge(bool failing)
        {
            if (Failing != failing)
            {
                Failing = failing;
                FailingChanged?.Invoke();
            }
        }

        private async void Save()
        {
            if (_snapshot.TryTake(out var save) != SaveMoment.Ready)
            {
                return;
            }
            _rhythm.Saved(Clock(), _snapshot.Mark(), save.Elapsed);
            var flight = _flight;
            try
            {
                Report(await LoadingSign.Save(false, () => LoadingSteps.Write(LoadingStep.RunningGame,
                    () => GameStore.Auto.SaveAsync(save), LoadingSteps.RefusedWrite), problem => problem == null), flight);
            }
            catch (Exception problem)
            {
                Report(problem.Message, flight);
            }
        }

        private void Report(string problem, int flight)
        {
            if (problem != null && Problem == null)
            {
                Debug.LogWarning($"The game could not save itself: {problem}");
            }
            if (flight != _flight)
            {
                return;
            }
            if (problem != null)
            {
                var now = Clock();
                // Two saves may be under way when the disk refuses. That is one failure.
                if (_failures == 0 || now - _counted >= SaveRhythm.Soon)
                {
                    _failures++;
                    _counted = now;
                }
                _rhythm.Failed(now);
            }
            else
            {
                _failures = 0;
            }
            Problem = problem;
        }
    }
}
