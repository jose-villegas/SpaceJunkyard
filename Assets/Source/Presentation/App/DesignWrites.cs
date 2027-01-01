using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // The disk sees operations in tap order. The UI sees the last change while its receipt is pending.
    internal static class DesignWrites
    {
        private static readonly Dictionary<string, Change> Pending = new();
        private static readonly Dictionary<string, Task<string>> Disk = new();

        internal static bool Find(string path, out ShipFile file, out string snapshot)
        {
            var found = Pending.TryGetValue(path, out var change);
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

        internal static bool Writing(string path) => Disk.TryGetValue(path, out var write) && !write.IsCompleted;

        internal static void Flush()
        {
            foreach (var write in Disk.Values)
            {
                write.GetAwaiter().GetResult();
            }
        }

        private static async Task<string> Apply(string path, Change change, LoadingStep step, Func<string> write)
        {
            Pending.TryGetValue(path, out var previous);
            change.Before = previous;
            Pending[path] = change;
            string error = null;
            try
            {
                error = await LoadingSign.Save(step == LoadingStep.Design,
                    () => LoadingSteps.Write(step, () => Queue(path, write), LoadingSteps.RefusedWrite), error => error == null);
                return error;
            }
            finally
            {
                change.Done = true;
                if (Pending.GetValueOrDefault(path) == change)
                {
                    Restore(path, error == null ? null : change.Before);
                }
            }
        }

        private static async Task<string> Queue(string path, Func<string> write)
        {
            Disk.TryGetValue(path, out var previous);
            var next = Task.Run(async () =>
            {
                if (previous != null)
                {
                    await previous.ConfigureAwait(false);
                }
                try
                {
                    return write();
                }
                catch (Exception problem)
                {
                    return problem.Message;
                }
            });
            Disk[path] = next;
            try
            {
                return await next;
            }
            finally
            {
                if (Disk.GetValueOrDefault(path) == next)
                {
                    Disk.Remove(path);
                }
            }
        }

        private static void Restore(string path, Change previous)
        {
            while (previous is { Done: true })
            {
                previous = previous.Before;
            }
            if (previous != null)
            {
                Pending[path] = previous;
            }
            else
            {
                Pending.Remove(path);
            }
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
