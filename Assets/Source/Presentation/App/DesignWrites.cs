using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SpaceJunkyard.World.Ships;
using UnityEngine;

namespace SpaceJunkyard.Presentation.App
{
    // All IDs share the names and slots. Queue the checks too, and let receipts finish independently.
    internal static class DesignWrites
    {
        private const string SaveFailed = "yard.saveFailed";
        private const string DeleteFailed = "yard.deleteFailed";
        private static Session _session = new();
        internal static Func<Func<DesignResult>, Task<DesignResult>> Worker { private get; set; } = Work;
        internal static string NextFailure => _session.Failures.TryPeek(out var key) ? key : null;
        internal static bool Pending => _session.Pending > 0;
        internal static bool Writing => !_session.Disk.IsCompleted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Flush();
            _session = new Session();
            Worker = Work;
        }

        internal static Task<DesignResult> Save(DesignLibrary library, string path, ShipBlueprint blueprint, bool creating,
            bool propose = false)
        {
            var copy = ShipBlueprintFile.Read(JsonUtility.ToJson(blueprint));
            return Apply(LoadingStep.Design, () =>
            {
                var result = creating ? library.SaveNew(path, copy) : library.Save(path, copy);
                if (propose && result.Fault == DesignFault.Used)
                {
                    copy.Name = library.Propose(copy.Name);
                    return creating ? library.SaveNew(path, copy) : library.Save(path, copy);
                }
                return result;
            });
        }

        internal static Task<DesignResult> Replace(DesignLibrary library, ShipFile target, ShipBlueprint blueprint)
        {
            var copy = ShipBlueprintFile.Read(JsonUtility.ToJson(blueprint));
            return Apply(LoadingStep.Design, () => library.Replace(target, copy));
        }

        internal static Task<DesignResult> Rename(DesignLibrary library, ShipFile file, string name)
        {
            return Apply(LoadingStep.Design, () => library.Rename(file, name));
        }

        internal static Task<DesignResult> Delete(DesignLibrary library, ShipFile file)
        {
            return Apply(LoadingStep.Delete, () => library.Delete(file));
        }

        internal static void Flush() => _session.Disk.GetAwaiter().GetResult();

        internal static void AcceptFailure() => _session.Failures.Dequeue();

        private static async Task<DesignResult> Apply(LoadingStep step, Func<DesignResult> write)
        {
            var session = _session;
            var exit = Application.exitCancellationToken;
            session.Pending++;
            var refused = new DesignResult(DesignFault.WriteFailed, error: LoadingSteps.RefusedWrite);
            try
            {
                var result = await LoadingWork.Save(step == LoadingStep.Design,
                    () => LoadingSteps.Write(step, () => Queue(session, write), refused), answer => answer.Fault == DesignFault.None);
                if (result.Fault != DesignFault.None && session == _session)
                {
                    ReportFailure(session, step, result.Error ?? result.Fault.ToString());
                }
                return result;
            }
            catch (OperationCanceledException) when (exit.IsCancellationRequested || session != _session)
            {
                return refused;
            }
            finally
            {
                session.Pending--;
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

        private static Task<DesignResult> Queue(Session session, Func<DesignResult> write)
        {
            var worker = Worker;
            var previous = session.Disk;
            var next = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                try
                {
                    return await worker(write).ConfigureAwait(false);
                }
                catch (Exception problem)
                {
                    return new DesignResult(DesignFault.WriteFailed, error: problem.Message);
                }
            });
            session.Disk = next;
            return next;
        }

        private static Task<DesignResult> Work(Func<DesignResult> write) => Task.FromResult(write());

        private sealed class Session
        {
            internal readonly Queue<string> Failures = new();
            internal Task Disk = Task.CompletedTask;
            internal int Pending;
        }
    }
}
