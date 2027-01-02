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

        // A failed save leaves the previous file as it was. Whether that one may go is for the caller to know.
        internal static bool TrySave(string path, ShipBlueprint blueprint, ShipCatalog catalog, out string error)
        {
            if (!blueprint.TryDerive(catalog, out _, out error))
            {
                return false;
            }
            return TryWrite(path, JsonUtility.ToJson(blueprint, true), out error);
        }

        internal static bool TryWrite(string path, string snapshot, out string error)
        {
            error = null;
            var draft = path + DraftSuffix;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                using (var stream = new FileStream(draft, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(Encoding.UTF8.GetBytes(snapshot));
                    // Reach the disk before the swap, so a power cut cannot leave an empty save.
                    stream.Flush(true);
                }
                if (File.Exists(path))
                {
                    File.Replace(draft, path, null);
                }
                else
                {
                    File.Move(draft, path);
                }
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        // A crash during a save can leave its ship only in the draft, with no file at the path. Finishes that save, whether
        // or not it loads. A draft beside a file is from a save that never counted.
        internal static bool TryRecover(string path, out string error)
        {
            error = null;
            var draft = path + DraftSuffix;
            if (File.Exists(path) || !File.Exists(draft))
            {
                return true;
            }
            try
            {
                File.Move(draft, path);
                return true;
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        internal static void Delete(string path)
        {
            // Remove the ignored draft first so it cannot take the deleted file's place on the next Open.
            File.Delete(path + DraftSuffix);
            File.Delete(path);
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
    }
}
