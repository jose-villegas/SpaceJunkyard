using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
        None, Blank, TooLong, Control, Used, Full, Busy, Damaged, Newer, UnknownPart, Changed, WriteFailed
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
        private const int Limit = 24;
        private const string Extension = ".json";
        private const string Pattern = "*" + Extension;
        private static readonly object Installing = new();
        private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        private readonly string _folder;
        private readonly ShipCatalog _catalog;

        internal DesignLibrary(string folder, ShipCatalog catalog)
        {
            (_folder, _catalog) = (folder, catalog);
        }

        internal string NewPath() => Path.Combine(_folder, $"{Guid.NewGuid():N}{Extension}");

        internal List<ShipFile> List()
        {
            if (!Directory.Exists(_folder))
            {
                return new List<ShipFile>();
            }
            Clean();
            return Directory.EnumerateFiles(_folder, Pattern).Take(Limit)
                .Select(path => ShipFile.Find(path, _catalog)).Where(file => file != null)
                .OrderBy(file => file.Name == null).ThenBy(file => file.Name, StringComparer.CurrentCulture)
                .ThenBy(file => file.Path, StringComparer.Ordinal).ToList();
        }

        internal string Propose(string name)
        {
            var files = List();
            var stem = Normalize(name, out var clean) == DesignFault.None ? clean : BuiltIn;
            for (var number = 2; ; number++)
            {
                var candidate = $"{stem} {number}";
                if (Normalize(candidate, out _) != DesignFault.None)
                {
                    stem = BuiltIn;
                    number = 1;
                }
                else if (!files.Exists(file => Names.Equals(file.Name, candidate)))
                {
                    return candidate;
                }
            }
        }

        internal DesignResult Load(ShipFile file)
        {
            var current = ShipFile.Find(file.Path, _catalog);
            if (current == null || (file.Deletable && current.Deletable && !file.Matches(current)))
            {
                return new DesignResult(DesignFault.Changed);
            }
            return Read(current);
        }

        internal DesignResult SaveNew(string path, ShipBlueprint ship)
        {
            return Store(path, ship, ship.Name, true);
        }

        internal DesignResult Save(string path, ShipBlueprint ship)
        {
            var current = ShipFile.Find(path, _catalog);
            if (current == null || current.Fault != ShipFault.None)
            {
                return Failure(current);
            }
            return Store(path, ship, ship.Name, false);
        }

        internal DesignResult Rename(ShipFile file, string name)
        {
            var loaded = Load(file);
            return loaded.Fault == DesignFault.None && file.Deletable
                ? Store(file.Path, loaded.Ship, name, false)
                : Failure(file, loaded);
        }

        internal DesignResult Replace(ShipFile target, ShipBlueprint ship)
        {
            var check = Confirm(target);
            return check.Fault == DesignFault.None ? Store(target.Path, ship, target.Name, false) : check;
        }

        internal DesignResult Delete(ShipFile file)
        {
            var check = Confirm(file);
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

        private DesignResult Confirm(ShipFile file)
        {
            var current = ShipFile.Find(file.Path, _catalog);
            if (!file.Deletable || current?.Fault == ShipFault.Busy)
            {
                return new DesignResult(DesignFault.Busy);
            }
            return new DesignResult(file.Matches(current) ? DesignFault.None : DesignFault.Changed, current);
        }

        private DesignResult Read(ShipFile file)
        {
            return file.Fault == ShipFault.None
                ? new DesignResult(DesignFault.None, file, ShipBlueprintFile.Read(file.Snapshot))
                : Failure(file);
        }

        private static DesignResult Failure(ShipFile file, DesignResult prior = default)
        {
            return prior.Fault != DesignFault.None ? prior : new DesignResult(file?.Fault switch
            {
                ShipFault.Busy => DesignFault.Busy,
                ShipFault.Damaged => DesignFault.Damaged,
                ShipFault.Newer => DesignFault.Newer,
                ShipFault.UnknownPart => DesignFault.UnknownPart,
                _ => DesignFault.Changed
            }, file);
        }

        private DesignResult Store(string path, ShipBlueprint ship, string input, bool creating)
        {
            var fault = Normalize(input, out var name);
            if (fault != DesignFault.None)
            {
                return new DesignResult(fault);
            }
            var files = List();
            var taken = files.Find(file => file.Path != path && Names.Equals(file.Name, name));
            if (taken != null || Names.Equals(name, BuiltIn))
            {
                return new DesignResult(DesignFault.Used, taken);
            }
            if (creating && files.Count >= Limit)
            {
                return new DesignResult(DesignFault.Full);
            }
            if (Path.GetDirectoryName(path) != _folder || File.Exists(path) == creating)
            {
                return new DesignResult(DesignFault.Changed);
            }
            var copy = ShipBlueprintFile.Read(JsonUtility.ToJson(ship));
            copy.Name = name;
            if (!copy.TryDerive(_catalog, out _, out var reason))
            {
                return new DesignResult(DesignFault.Damaged, error: reason);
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

    // The committed revision as it was listed.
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

        private ShipFile(string path, ShipCatalog catalog)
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
            return HasUnknownPart(text, catalog) ? ShipFault.UnknownPart : ShipFault.Damaged;
        }

        // Even a file cut short may still say whose it is.
        private static string WrittenName(string text)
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

        private static bool HasUnknownPart(string text, ShipCatalog catalog)
        {
            return Parse(text)?.Parts is { } parts &&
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
