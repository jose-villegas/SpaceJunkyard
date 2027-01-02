using System;
using System.IO;
using System.Text.RegularExpressions;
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

    // The player's design as it was listed, from disk or from a save still being written.
    internal sealed class ShipFile
    {
        // Longer than any name the game saves.
        private const int MostName = 64;
        private static readonly Regex VersionText = new("\"Version\"\\s*:\\s*([0-9]{1,9})");
        private static readonly Regex NameText = new("\"Name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        private static readonly Regex Breaks = new("[\\p{Cc}\\p{Zl}\\p{Zp}]");

        internal string Path { get; }
        internal ShipFault Fault { get; }
        // On one line. Null if it cannot be read.
        internal string Name { get; }
        internal DateTime Saved { get; }
        internal string Snapshot { get; }
        internal bool Deletable => Fault != ShipFault.Busy;

        private ShipFile(string path, ShipCatalog catalog)
        {
            Path = path;
            Fault = Inspect(path, catalog, out var name);
            Name = name;
            Saved = WrittenAt(path);
        }

        internal ShipFile(string path, string name, DateTime saved, string snapshot)
        {
            (Path, Name, Saved, Snapshot) = (path, OneLine(name), saved, snapshot);
        }

        // Null if nothing is saved. Read anew each time, as another program may hold it only for a moment.
        internal static ShipFile Find(string path, ShipCatalog catalog)
        {
            return File.Exists(path) ? new ShipFile(path, catalog) : null;
        }

        // Leaves a file alone that is not what the player saw any more. The list then shows what it is now.
        internal bool TryDelete(ShipCatalog catalog, out string error)
        {
            error = null;
            try
            {
                // A save that stopped before the swap may only have written the recovery file.
                if (Snapshot != null && !ShipBlueprintFile.TryRecover(Path, out error))
                {
                    return false;
                }
                if (Deletable && Matches(catalog))
                {
                    ShipBlueprintFile.Delete(Path);
                }
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        private bool Matches(ShipCatalog catalog)
        {
            // A pending row knows the bytes sent to the writer, rather than the time the disk gives them.
            if (Snapshot != null)
            {
                return File.Exists(Path) && ShipBlueprintFile.ReadStart(Path, out var whole) == Snapshot && whole;
            }
            return Inspect(Path, catalog, out var name) == Fault && name == Name && File.GetLastWriteTime(Path) == Saved;
        }

        private static ShipFault Inspect(string path, ShipCatalog catalog, out string name)
        {
            try
            {
                return Judge(path, catalog, out name);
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

        private static ShipFault Judge(string path, ShipCatalog catalog, out string name)
        {
            var text = ShipBlueprintFile.ReadStart(path, out var whole);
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
            return name == null ? null : Breaks.Replace(name, " ");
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
