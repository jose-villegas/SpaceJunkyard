using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // Why a saved ship, or a game with its ships, does not open.
    internal enum ShipFault
    {
        None,
        // Saved by a later version of the game.
        Newer,
        UnknownPart,
        Damaged,
        // Out of reach for now, such as while another program holds it, or this game failed at it. The ship may be fine.
        Busy
    }

    internal enum DesignFault
    {
        None, Blank, TooLong, Control, Used, Busy, Damaged, Newer, UnknownPart, Changed, WriteFailed
    }

    internal readonly struct DesignResult
    {
        internal readonly DesignFault Fault;
        internal readonly ShipFile File;
        internal readonly ShipBlueprint Ship;
        internal readonly string Error;

        internal DesignResult(DesignFault fault, ShipFile file = null, ShipBlueprint ship = null, string error = null)
        {
            (Fault, File, Ship, Error) = (fault, file, ship, error);
        }
    }

    // Mutations run in DesignWrites' single queue. A listing may run alongside it, but must never clean a live temp.
    internal sealed class DesignLibrary
    {
        internal const string BuiltIn = "Mochi";
        private const string Extension = ".json";
        private const string Pattern = "*" + Extension;
        private static readonly object Installing = new();
        private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        private static readonly Regex Number = new("\\s+[0-9]+$");
        private readonly string _folder;
        private readonly ShipCatalog _catalog;

        internal DesignLibrary(string folder, ShipCatalog catalog)
        {
            (_folder, _catalog) = (folder, catalog);
        }

        internal string NewPath() => Path.Combine(_folder, $"{Guid.NewGuid():N}{Extension}");

        // Keep the immediate response for a nearly empty yard. Larger scans finish on a worker.
        internal Task<List<DesignEntry>> ListAsync()
        {
            return Directory.Exists(_folder) && Directory.EnumerateFiles(_folder, Pattern).Skip(2).Any()
                ? Task.Run(List) : Task.FromResult(List());
        }

        internal List<DesignEntry> List()
        {
            return Entries().OrderBy(file => file.Name == null).ThenBy(file => file.Name, StringComparer.CurrentCulture)
                .ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        }

        internal string Propose(string name) => Propose(Entries(), name);

        internal static bool IsBuiltIn(string name) => Names.Equals(name, BuiltIn);

        internal static DesignEntry Find(List<DesignEntry> files, string name) => files.Find(file => Names.Equals(file.Name, name));

        internal static bool IsTaken(List<DesignEntry> files, string name) => IsBuiltIn(name) || Find(files, name) != null;

        private List<DesignEntry> Entries()
        {
            if (!Directory.Exists(_folder))
            {
                return new List<DesignEntry>();
            }
            Clean();
            return Directory.EnumerateFiles(_folder, Pattern).Where(Owns)
                .Select(path => new DesignEntry(path, _catalog)).ToList();
        }

        // The next free number after the name, without the number that it may have already.
        internal static string Propose(List<DesignEntry> files, string name)
        {
            var used = new HashSet<string>(files.Select(file => file.Name), Names);
            var stem = Normalize(name, out var clean) == DesignFault.None ? Number.Replace(clean, string.Empty) : BuiltIn;
            for (var number = 2; ; number++)
            {
                var candidate = Numbered(stem, number);
                if (!used.Contains(candidate))
                {
                    return candidate;
                }
            }
        }

        private static string Numbered(string stem, int number)
        {
            var tail = $" {number}";
            while (Encoding.UTF8.GetByteCount(stem) + tail.Length > FixedString64Bytes.UTF8MaxLengthInBytes)
            {
                // Never half a character.
                stem = stem[..^(char.IsLowSurrogate(stem[^1]) ? 2 : 1)];
            }
            return stem.TrimEnd() + tail;
        }

        internal DesignResult Load(ShipFile file, bool latest = false)
        {
            var current = Current(file.Path);
            if (current == null || (!latest && file.Deletable && current.Deletable && !file.Matches(current)))
            {
                return new DesignResult(DesignFault.Changed);
            }
            return Read(current);
        }

        internal DesignResult SaveNew(string path, ShipBlueprint ship, bool propose = false)
        {
            return Store(path, ship, ship.Name, null, propose);
        }

        // The name in the file stays, whatever the bench calls the ship. Only Rename changes it, perhaps just before this.
        internal DesignResult Save(string path, ShipBlueprint ship, bool propose = false, ShipFile confirmed = null)
        {
            var current = Current(path);
            if (current == null || current.Fault != ShipFault.None)
            {
                return Failure(current);
            }
            return Store(path, ship, current.Name, confirmed ?? current, propose);
        }

        internal DesignResult Rename(ShipFile file, string name)
        {
            if (!file.Deletable)
            {
                return Failure(file);
            }
            var loaded = Load(file);
            return loaded.Fault == DesignFault.None ? Store(file.Path, loaded.Ship, name, file) : loaded;
        }

        internal DesignResult Replace(ShipFile target, ShipBlueprint ship)
        {
            return target.Deletable ? Store(target.Path, ship, target.Name, target) : Failure(target);
        }

        internal DesignResult Delete(ShipFile file)
        {
            var check = Confirm(file, Current(file.Path));
            if (check.Fault != DesignFault.None)
            {
                return check;
            }
            try
            {
                lock (Installing)
                {
                    ShipBlueprintFile.Delete(file.Path);
                }
                return check;
            }
            catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
            {
                return new DesignResult(DesignFault.WriteFailed, error: problem.Message);
            }
        }

        internal static DesignFault Normalize(string input, out string name)
        {
            name = string.Empty;
            if (string.IsNullOrWhiteSpace(input))
            {
                return DesignFault.Blank;
            }
            if (ShipFile.Breaks.IsMatch(input))
            {
                return DesignFault.Control;
            }
            try
            {
                name = input.Trim().Normalize(NormalizationForm.FormC);
            }
            catch (ArgumentException)
            {
                return DesignFault.Control;
            }
            return Encoding.UTF8.GetByteCount(name) > FixedString64Bytes.UTF8MaxLengthInBytes
                ? DesignFault.TooLong : DesignFault.None;
        }

        private void Clean()
        {
            if (!Monitor.TryEnter(Installing))
            {
                return;
            }
            try
            {
                foreach (var path in Directory.EnumerateFiles(_folder, Pattern + ShipBlueprintFile.DraftSuffix))
                {
                    ShipBlueprintFile.Clean(path);
                }
            }
            finally
            {
                Monitor.Exit(Installing);
            }
        }

        private bool Owns(string path)
        {
            return Path.GetDirectoryName(path) == _folder && Path.GetExtension(path) == Extension;
        }

        private ShipFile Current(string path) => Owns(path) ? ShipFile.Find(path, _catalog) : null;

        private static DesignResult Confirm(ShipFile file, ShipFile current)
        {
            if (!file.Deletable || current?.Fault == ShipFault.Busy)
            {
                return new DesignResult(DesignFault.Busy);
            }
            return new DesignResult(file.Matches(current) ? DesignFault.None : DesignFault.Changed, current);
        }

        private static DesignResult Read(ShipFile file)
        {
            return file.Fault == ShipFault.None
                ? new DesignResult(DesignFault.None, file, ShipBlueprintFile.Read(file.Snapshot))
                : Failure(file);
        }

        private static DesignResult Failure(ShipFile file)
        {
            return new DesignResult(file?.Fault switch
            {
                ShipFault.Busy => DesignFault.Busy,
                ShipFault.Damaged => DesignFault.Damaged,
                ShipFault.Newer => DesignFault.Newer,
                ShipFault.UnknownPart => DesignFault.UnknownPart,
                _ => DesignFault.Changed
            }, file);
        }

        private DesignResult Store(string path, ShipBlueprint ship, string input, ShipFile expected, bool propose = false)
        {
            var files = Entries();
            var current = files.Find(file => file.Path == path);
            if (expected != null)
            {
                var check = Confirm(expected, current?.Inspect());
                if (check.Fault != DesignFault.None)
                {
                    return check;
                }
            }
            else if (!Owns(path) || current != null)
            {
                return new DesignResult(DesignFault.Changed);
            }
            var checkName = CheckName(files, current, input, propose, out var name);
            if (checkName.Fault != DesignFault.None)
            {
                return checkName;
            }
            return Write(path, ship, name);
        }

        private static DesignResult CheckName(List<DesignEntry> files, DesignEntry current, string input, bool propose, out string name)
        {
            var fault = Normalize(input, out name);
            if (fault != DesignFault.None)
            {
                return new DesignResult(fault);
            }
            var clean = name;
            var taken = files.Find(file => file != current && Names.Equals(file.Name, clean));
            if (taken != null || Names.Equals(name, BuiltIn))
            {
                if (!propose)
                {
                    return new DesignResult(DesignFault.Used, taken?.Inspect());
                }
                name = current?.Name is { } saved && !Names.Equals(saved, BuiltIn) ? saved : Propose(files, name);
            }
            // Until a busy file can be read, only an existing name is known to be safe.
            if (!Names.Equals(current?.Name, name) && files.Exists(file => file.Busy))
            {
                return new DesignResult(DesignFault.Busy);
            }
            return default;
        }

        private DesignResult Write(string path, ShipBlueprint ship, string name)
        {
            var copy = ShipBlueprintFile.Read(JsonUtility.ToJson(ship));
            copy.Name = name;
            if (!copy.TryDerive(_catalog, out _, out var reason))
            {
                var fault = copy.Version > ShipBlueprint.CurrentVersion ? DesignFault.Newer :
                    ShipFile.HasUnknownPart(copy, _catalog) ? DesignFault.UnknownPart : DesignFault.Damaged;
                return new DesignResult(fault, error: reason);
            }
            var snapshot = JsonUtility.ToJson(copy, true);
            lock (Installing)
            {
                if (!ShipBlueprintFile.TryWrite(path, snapshot, out var error))
                {
                    return new DesignResult(DesignFault.WriteFailed, error: error);
                }
            }
            return new DesignResult(DesignFault.None, ShipFile.Find(path, _catalog), copy);
        }
    }

    // The writer puts Name just after Version. Only a file with an unusual layout needs a longer read.
    internal sealed class DesignEntry
    {
        private const int HeaderBytes = 512;
        private readonly ShipCatalog _catalog;

        internal string Path { get; }
        internal string Name { get; }
        internal bool Busy { get; }

        internal DesignEntry(string path, ShipCatalog catalog)
        {
            (Path, _catalog) = (path, catalog);
            try
            {
                var header = ShipBlueprintFile.ReadStart(path, out var whole, HeaderBytes);
                Name = ShipFile.WrittenName(header);
                if (!whole && Name == null)
                {
                    Name = ShipFile.WrittenName(ShipBlueprintFile.ReadStart(path, out _));
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Busy = true;
            }
        }

        // Only visible rows and the target of an operation need parts, fault details and the exact revision.
        internal ShipFile Inspect() => new(Path, _catalog);
    }

    // The committed revision as it was shown.
    internal sealed class ShipFile
    {
        // Longer than any name the game saves.
        private const int MostName = 64;
        private const string Space = " ";
        private static readonly Regex VersionText = new("\"Version\"\\s*:\\s*([0-9]{1,9})");
        private static readonly Regex NameText = new("\"Name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        internal static readonly Regex Breaks = new("[\\p{Cc}\\p{Zl}\\p{Zp}]");

        internal string Path { get; }
        internal ShipFault Fault { get; }
        // On one line. Null if it cannot be read.
        internal string Name { get; }
        internal DateTime Saved { get; }
        internal string Snapshot { get; }
        private long Length { get; }
        internal bool Deletable => Fault != ShipFault.Busy;

        internal ShipFile(string path, ShipCatalog catalog)
        {
            Path = path;
            Fault = Inspect(path, catalog, out var name, out var snapshot, out var length);
            Name = name;
            Snapshot = snapshot;
            Length = length;
            Saved = WrittenAt(path);
        }

        internal bool Matches(ShipFile current)
        {
            return current != null && current.Path == Path && current.Fault == Fault && current.Saved == Saved &&
                   current.Length == Length && current.Snapshot == Snapshot;
        }

        // Null if nothing is saved. Read anew each time, as another program may hold it only for a moment.
        internal static ShipFile Find(string path, ShipCatalog catalog)
        {
            return File.Exists(path) ? new ShipFile(path, catalog) : null;
        }

        private static ShipFault Inspect(string path, ShipCatalog catalog, out string name, out string snapshot, out long length)
        {
            snapshot = null;
            length = 0;
            try
            {
                length = new FileInfo(path).Length;
                snapshot = ShipBlueprintFile.ReadStart(path, out var whole);
                return Judge(snapshot, whole, catalog, out name);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                name = null;
                return ShipFault.Busy;
            }
            catch (Exception failure)
            {
                // Such as too little memory. The list must still open, and nothing says that this ship is broken.
                Debug.LogWarning($"Could not make sense of {path}: {failure}");
                name = null;
                return ShipFault.Busy;
            }
        }

        private static ShipFault Judge(string text, bool whole, ShipCatalog catalog, out string name)
        {
            if (whole && ShipBlueprintFile.TryParse(text, catalog, out var ship, out _))
            {
                name = OneLine(ship.Name);
                return ShipFault.None;
            }
            name = WrittenName(text);
            var version = VersionText.Match(text);
            if (version.Success && int.Parse(version.Groups[1].Value) > ShipBlueprint.CurrentVersion)
            {
                return ShipFault.Newer;
            }
            return HasUnknownPart(Parse(text), catalog) ? ShipFault.UnknownPart : ShipFault.Damaged;
        }

        // Even a file cut short may still say whose it is.
        internal static string WrittenName(string text)
        {
            var match = NameText.Match(text);
            var name = match.Success ? OneLine(Parse("{\"Name\":\"" + match.Groups[1].Value + "\"}")?.Name) : null;
            return string.IsNullOrWhiteSpace(name) || name.Length > MostName ? null : name;
        }

        // An edited file may have line breaks and the like in a name.
        private static string OneLine(string name)
        {
            return name == null ? null : Breaks.Replace(name, Space).Trim().Normalize();
        }

        private static DateTime WrittenAt(string path)
        {
            try
            {
                return File.GetLastWriteTime(path);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return default;
            }
        }

        internal static bool HasUnknownPart(ShipBlueprint ship, ShipCatalog catalog)
        {
            return ship?.Parts is { } parts &&
                   parts.Exists(part => !string.IsNullOrEmpty(part?.Id) && !catalog.TryFind(part.Id, out _));
        }

        private static ShipBlueprint Parse(string json)
        {
            try
            {
                return ShipBlueprintFile.Read(json);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }
}
