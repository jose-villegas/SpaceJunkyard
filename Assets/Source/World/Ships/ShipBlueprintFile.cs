using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    internal static class ShipBlueprintFile
    {
        // A full ship takes about half of it.
        private const int MaxBytes = 128 * 1024;
        // Far more than a ship has. Deeper ones could use up the parser's stack.
        private const int MaxDepth = 64;
        // Added to the name of the file while a save is being written.
        private const string DraftSuffix = ".tmp";

        // A failed save leaves the previous file as it was. One that does not load may still hold a ship, for a newer build or
        // a repair, so it is never written over: kept is where it went, or null. With keep, neither is one that loads.
        internal static bool TrySave(string path, ShipBlueprint blueprint, ShipCatalog catalog, out string kept,
            out string error, bool keep = false)
        {
            kept = null;
            if (!blueprint.TryDerive(catalog, out _, out error))
            {
                return false;
            }
            // Writing the draft would destroy the ship of a save that was cut short.
            if (!TryRecover(path, catalog, out var damaged, out error))
            {
                return false;
            }
            var draft = path + DraftSuffix;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                using (var stream = new FileStream(draft, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(Encoding.UTF8.GetBytes(JsonUtility.ToJson(blueprint, true)));
                    // Reach the disk before the swap, so a power cut cannot leave an empty save.
                    stream.Flush(true);
                }
                if (!File.Exists(path))
                {
                    File.Move(draft, path);
                }
                else
                {
                    var aside = keep || !TryLoad(path, catalog, out _, out _) ? FreeName(path) : null;
                    // Renames the old file if it gets a name, and names it back if the new one cannot take its place.
                    File.Replace(draft, path, aside);
                    damaged ??= aside;
                }
                kept = damaged;
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        // A crash during a save can leave its ship only in the draft, with no file at the path. Finishes that save, or keeps a
        // draft that does not load like any other unreadable file. A draft beside a file is from a save that never counted.
        internal static bool TryRecover(string path, ShipCatalog catalog, out string kept, out string error)
        {
            kept = error = null;
            var draft = path + DraftSuffix;
            if (File.Exists(path) || !File.Exists(draft))
            {
                return true;
            }
            var aside = TryLoad(draft, catalog, out _, out _) ? null : FreeName(path);
            try
            {
                File.Move(draft, aside ?? path);
                kept = aside;
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        internal static bool TryLoad(string path, ShipCatalog catalog, out ShipBlueprint blueprint, out string error)
        {
            blueprint = null;
            try
            {
                var text = ReadStart(path, out var whole);
                if (!whole)
                {
                    error = "The blueprint file is too large.";
                    return false;
                }
                return TryParse(text, catalog, out blueprint, out error);
            }
            // Whatever it is, those who open and save must hear of it.
            catch (Exception failure)
            {
                blueprint = null;
                error = failure.Message;
                return false;
            }
        }

        // The whole file, or as much of one that is too large as a ship may take.
        internal static string ReadStart(string path, out bool whole)
        {
            whole = new FileInfo(path).Length <= MaxBytes;
            if (whole)
            {
                return File.ReadAllText(path);
            }
            using var reader = new StreamReader(path);
            var start = new char[MaxBytes];
            return new string(start, 0, reader.ReadBlock(start, 0, start.Length));
        }

        internal static bool TryParse(string json, ShipCatalog catalog, out ShipBlueprint blueprint, out string error)
        {
            blueprint = null;
            ShipBlueprint candidate;
            try
            {
                candidate = Read(json);
            }
            catch (ArgumentException failure)
            {
                error = failure.Message;
                return false;
            }
            if (candidate == null)
            {
                error = "The blueprint is empty.";
                return false;
            }
            candidate.Upgrade(catalog);
            if (!candidate.TryDerive(catalog, out _, out error))
            {
                return false;
            }
            blueprint = candidate;
            return true;
        }

        // Nothing but the text itself is checked. Throws for what is no JSON or goes too deep.
        internal static ShipBlueprint Read(string json)
        {
            var depth = 0;
            var quoted = false;
            for (var i = 0; i < json.Length; i++)
            {
                switch (json[i])
                {
                    case '\\' when quoted:
                        i++;
                        break;
                    case '"':
                        quoted = !quoted;
                        break;
                    // Comments and single quotes are no JSON, and could hide a double quote from this count.
                    case '/' or '\'' when !quoted:
                        throw new ArgumentException("The blueprint is no JSON.");
                    case '[' or '{' when !quoted && ++depth > MaxDepth:
                        throw new ArgumentException("The blueprint is nested too deeply.");
                    case ']' or '}' when !quoted:
                        depth--;
                        break;
                }
            }
            return JsonUtility.FromJson<ShipBlueprint>(json);
        }

        // The files that saves moved aside, oldest number first.
        internal static string[] Copies(string path)
        {
            var folder = Path.GetDirectoryName(path);
            if (!Directory.Exists(folder))
            {
                return Array.Empty<string>();
            }
            try
            {
                var copies = Directory.GetFiles(folder, Path.GetFileName(CopyName(path, "*")));
                Array.Sort(copies, (a, b) => a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal(a, b));
                return copies;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }

        // Replacing a file would write over an earlier copy, so every copy gets the next number.
        private static string FreeName(string path)
        {
            var number = 1;
            string name;
            do
            {
                name = CopyName(path, $"{number++}");
            }
            while (File.Exists(name));
            return name;
        }

        private static string CopyName(string path, string number)
        {
            return Path.Combine(Path.GetDirectoryName(path),
                $"{Path.GetFileNameWithoutExtension(path)}.unreadable-{number}{Path.GetExtension(path)}");
        }
    }
}
