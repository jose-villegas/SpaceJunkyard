using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // The disk sees operations in tap order. The UI sees the last change while its receipt is pending.
    internal static class DesignWrites
    {
        private const string SaveFailed = "yard.saveFailed";
        private const string DeleteFailed = "yard.deleteFailed";
        private static Session _session = new();
        internal static Func<Func<string>, Task<string>> Worker { private get; set; } = Work;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Flush();
            _session = new Session();
            Worker = Work;
        }

        internal static bool Find(string path, out ShipFile file, out string snapshot)
        {
            var found = _session.Pending.TryGetValue(path, out var change);
            file = change?.File;
            snapshot = change?.Snapshot;
            return found;
        }

        internal static Task<string> Save(string path, ShipBlueprint blueprint)
        {
            var change = new Change(new ShipFile(path, blueprint.Name, DateTime.Now), JsonUtility.ToJson(blueprint, true));
            return Apply(path, change, LoadingStep.Design, () =>
                ShipBlueprintFile.TryWrite(path, change.Snapshot, out var error) ? null : error);
        }

        internal static Task<string> Delete(ShipFile file, ShipCatalog catalog)
        {
            return Apply(file.Path, new Change(null, null), LoadingStep.Delete, () =>
                file.TryDelete(catalog, out var error) ? null : error);
        }

        internal static bool Writing(string path) => _session.Disk.TryGetValue(path, out var write) && !write.IsCompleted;

        internal static void Flush()
        {
            foreach (var write in _session.Disk.Values)
            {
                write.GetAwaiter().GetResult();
            }
        }

        internal static void Deliver(ScreenToast toast)
        {
            var queue = _session.Failures;
            if (queue.TryPeek(out var key) && LocalizerHost.Current is { } text &&
                toast.Say(MessageLevel.Error, text.Get(key)))
            {
                queue.Dequeue();
            }
        }

        private static async Task<string> Apply(string path, Change change, LoadingStep step, Func<string> write)
        {
            var session = _session;
            var exit = Application.exitCancellationToken;
            session.Pending.TryGetValue(path, out var previous);
            change.Before = previous;
            session.Pending[path] = change;
            string error = null;
            try
            {
                error = await LoadingSign.Save(step == LoadingStep.Design,
                    () => LoadingSteps.Write(step, () => Queue(session, path, write), LoadingSteps.RefusedWrite), error => error == null);
                if (error != null && session == _session)
                {
                    ReportFailure(session, step, error);
                }
                return error;
            }
            catch (OperationCanceledException) when (exit.IsCancellationRequested || session != _session)
            {
                return null;
            }
            finally
            {
                change.Done = true;
                if (session.Pending.GetValueOrDefault(path) == change)
                {
                    Restore(session.Pending, path, error == null ? null : change.Before);
                }
            }
        }

        private static void ReportFailure(Session session, LoadingStep step, string error)
        {
            var saving = step == LoadingStep.Design;
            var key = saving ? SaveFailed : DeleteFailed;
            Debug.LogWarning(saving ? $"Could not save the draft: {error}" : $"Could not delete the draft: {error}");
            if (!session.Failures.Contains(key))
            {
                session.Failures.Enqueue(key);
            }
        }

        private static async Task<string> Queue(Session session, string path, Func<string> write)
        {
            var disk = session.Disk;
            var worker = Worker;
            disk.TryGetValue(path, out var previous);
            var next = Task.Run(async () =>
            {
                if (previous != null)
                {
                    await previous.ConfigureAwait(false);
                }
                try
                {
                    return await worker(write).ConfigureAwait(false);
                }
                catch (Exception problem)
                {
                    return problem.Message;
                }
            });
            disk[path] = next;
            try
            {
                return await next;
            }
            finally
            {
                if (disk.GetValueOrDefault(path) == next)
                {
                    disk.Remove(path);
                }
            }
        }

        private static Task<string> Work(Func<string> write) => Task.FromResult(write());

        private static void Restore(Dictionary<string, Change> pending, string path, Change previous)
        {
            while (previous is { Done: true })
            {
                previous = previous.Before;
            }
            if (previous != null)
            {
                pending[path] = previous;
            }
            else
            {
                pending.Remove(path);
            }
        }

        private sealed class Session
        {
            internal readonly Dictionary<string, Change> Pending = new();
            internal readonly Dictionary<string, Task<string>> Disk = new();
            internal readonly Queue<string> Failures = new();
        }

        private sealed class Change
        {
            internal ShipFile File { get; }
            internal string Snapshot { get; }
            internal Change Before { get; set; }
            internal bool Done { get; set; }

            internal Change(ShipFile file, string snapshot)
            {
                (File, Snapshot) = (file, snapshot);
            }
        }
    }
}
