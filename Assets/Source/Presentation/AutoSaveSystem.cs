using System;
using SpaceJunkyard.World.Garbage;
using SpaceJunkyard.World.Saves;
using SpaceJunkyard.World.Ships;
using Unity.Entities;
using UnityEngine;

namespace SpaceJunkyard.Presentation
{
    // Saves the running game by itself, once a step is over. Between money and goods it waits for the next step.
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    internal partial class AutoSaveSystem : SystemBase
    {
        private GameSnapshot _snapshot;
        private SaveRhythm _rhythm;
        private bool _preparing;

        // Why the last try came to nothing, or null.
        internal string Problem { get; private set; }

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

        protected override void OnUpdate()
        {
            var now = UnityEngine.Time.realtimeSinceStartupAsDouble;
            if (_preparing || !_rhythm.Looks(now) || !CanSave || !_rhythm.IsDue(now, _snapshot.Mark(), Elapsed))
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

        // The app may end without another word. Everything is on the disk when this returns, unless money and goods are still
        // apart: then the state before stays.
        internal void SaveNow()
        {
            if (SystemAPI.HasSingleton<Ledger>() && SystemAPI.HasSingleton<ShipSelection>() && CanSave && !_preparing &&
                GameStore.Auto.IsFree && _rhythm.HasNews(_snapshot.Mark(), Elapsed))
            {
                Save();
            }
            GameStore.Flush();
        }

        private async void Prepare()
        {
            _preparing = true;
            try
            {
                Report(await GameStore.Auto.PrepareAsync(GameStore.Catalog));
            }
            catch (Exception problem)
            {
                Report(problem.Message);
            }
            finally
            {
                _preparing = false;
            }
        }

        private async void Save()
        {
            if (_snapshot.TryTake(out var save) != SaveMoment.Ready)
            {
                return;
            }
            _rhythm.Saved(UnityEngine.Time.realtimeSinceStartupAsDouble, _snapshot.Mark(), save.Elapsed);
            try
            {
                Report(await GameStore.Auto.SaveAsync(save));
            }
            catch (Exception problem)
            {
                Report(problem.Message);
            }
        }

        private void Report(string problem)
        {
            if (problem != null)
            {
                _rhythm.Failed(UnityEngine.Time.realtimeSinceStartupAsDouble);
                if (Problem == null)
                {
                    Debug.LogWarning($"The game could not save itself: {problem}");
                }
            }
            Problem = problem;
        }
    }
}
