using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    internal static class ShipBlueprintFile
    {
        private const int MaxBytes = 64 * 1024;

        // A failed save leaves the previous file as it was. One that does not load may still hold a ship, for a newer build or
        // a repair, so it is never written over: kept is where it went, or null.
        internal static bool TrySave(string path, ShipBlueprint blueprint, ShipCatalog catalog, out string kept,
            out string error)
        {
            kept = null;
            if (!blueprint.TryDerive(catalog, out _, out error))
            {
                return false;
            }
            var draft = path + ".tmp";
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
                else if (TryLoad(path, catalog, out _, out _))
                {
                    File.Replace(draft, path, null);
                }
                else
                {
                    var aside = FreeName(path);
                    // Renames the old file, and names it back if the new one cannot take its place.
                    File.Replace(draft, path, aside);
                    kept = aside;
                }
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
                if (new FileInfo(path).Length > MaxBytes)
                {
                    error = "The blueprint file is too large.";
                    return false;
                }
                return TryParse(File.ReadAllText(path), catalog, out blueprint, out error);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                error = failure.Message;
                return false;
            }
        }

        internal static bool TryParse(string json, ShipCatalog catalog, out ShipBlueprint blueprint, out string error)
        {
            blueprint = null;
            ShipBlueprint candidate;
            try
            {
                candidate = JsonUtility.FromJson<ShipBlueprint>(json);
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

        // Replacing a file would write over an earlier copy, so every copy gets the next number.
        private static string FreeName(string path)
        {
            var stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
            var number = 1;
            string name;
            do
            {
                name = $"{stem}.unreadable-{number++}{Path.GetExtension(path)}";
            }
            while (File.Exists(name));
            return name;
        }
    }
}
