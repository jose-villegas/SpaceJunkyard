using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    internal static class ShipBlueprintFile
    {
        private const int MaxBytes = 64 * 1024;

        // A failed save leaves the previous file as it was.
        internal static bool TrySave(string path, ShipBlueprint blueprint, ShipCatalog catalog, out string error)
        {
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
    }
}
