using System;
using System.Collections.Generic;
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

    // One ship of the player on the disk, as it was when listed.
    internal sealed class ShipFile
    {
        // Longer than any name the game saves.
        private const int MostName = 64;
        private static readonly Regex VersionText = new("\"Version\"\\s*:\\s*([0-9]{1,9})");
        private static readonly Regex NameText = new("\"Name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        private static readonly Regex Breaks = new("[\\p{Cc}\\p{Zl}\\p{Zp}]");

        internal string Path { get; }
        // Moved aside by a save, not the file that saves write.
        internal bool Kept { get; }
        internal ShipFault Fault { get; }
        // On one line. Null if it cannot be read.
        internal string Name { get; }
        internal DateTime Saved { get; }
        // The player's only good save is not taken away here, nor one that may be good.
        internal bool Deletable => Fault != ShipFault.Busy && (Kept || Fault != ShipFault.None);

        private ShipFile(string path, bool kept, ShipCatalog catalog)
        {
            Path = path;
            Kept = kept;
            Fault = Inspect(path, catalog, out var name);
            Name = name;
            Saved = WrittenAt(path);
        }

        // The file that saves write, then the copies they kept. Read anew each time: a later version of the game may open
        // what this one does not.
        internal static List<ShipFile> List(string path, ShipCatalog catalog)
        {
            var files = new List<ShipFile>();
            if (File.Exists(path))
            {
                files.Add(new ShipFile(path, false, catalog));
            }
            foreach (var copy in ShipBlueprintFile.Copies(path))
            {
                files.Add(new ShipFile(copy, true, catalog));
            }
            return files;
        }

        // Leaves a file alone that is not what the player saw any more. A new list then shows what it is now.
        internal bool TryDelete(ShipCatalog catalog, out string error)
        {
            error = null;
            try
            {
                if (Deletable && Inspect(Path, catalog, out var name) == Fault && name == Name &&
                    File.GetLastWriteTime(Path) == Saved)
                {
                    File.Delete(Path);
                }
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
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
                // Such as too little memory. The others must still be listed, and nothing says that this ship is broken.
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
