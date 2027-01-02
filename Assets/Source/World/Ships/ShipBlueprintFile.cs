using System;
using System.IO;
using System.Runtime.InteropServices;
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
        internal const string DraftSuffix = ".tmp";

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
                if (Encoding.UTF8.GetByteCount(snapshot) > MaxBytes)
                {
                    throw new IOException("The blueprint file is too large.");
                }
                EnsureFolder(Path.GetDirectoryName(Path.GetFullPath(path)));
                using (var stream = new FileStream(draft, FileMode.Create, FileAccess.Write))
                {
                    stream.Write(Encoding.UTF8.GetBytes(snapshot));
                    // Reach the disk before the swap, so a power cut cannot leave an empty save.
                    stream.Flush(true);
                }
                Install(draft, path);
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
            // A write-through rename commits removal even on Windows, where a directory cannot be flushed directly.
            Install(path, path + DraftSuffix);
            Clean(path + DraftSuffix);
        }

        internal static void Clean(string temporary)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // Retry on the next listing. A temporary file never becomes a design.
            }
        }

        private static void EnsureFolder(string folder)
        {
            if (!Directory.Exists(folder))
            {
                var parent = Path.GetDirectoryName(folder);
                if (parent == null)
                {
                    throw new DirectoryNotFoundException(folder);
                }
                EnsureFolder(parent);
                Directory.CreateDirectory(folder);
#if !UNITY_EDITOR_WIN && !UNITY_STANDALONE_WIN
                FlushDirectory(parent);
#endif
            }
        }

        private static void Install(string source, string destination)
        {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
            const int ReplaceExisting = 1;
            const int WriteThrough = 8;
            var installed = MoveFileExW(source, destination, ReplaceExisting | WriteThrough);
#else
            var installed = rename(source, destination) == 0;
#endif
            if (!installed)
            {
                throw new IOException($"Could not install design ({Marshal.GetLastWin32Error()}).");
            }
#if !UNITY_EDITOR_WIN && !UNITY_STANDALONE_WIN
            FlushDirectory(Path.GetDirectoryName(Path.GetFullPath(destination)));
#endif
        }

#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern bool MoveFileExW(string source, string destination, int flags);
#else
#if UNITY_IOS && !UNITY_EDITOR
        private const string SystemLibrary = "__Internal";
#else
        private const string SystemLibrary = "libc";
#endif
        [DllImport(SystemLibrary, SetLastError = true)]
        private static extern int rename(string source, string destination);
        [DllImport(SystemLibrary)]
        private static extern int open(string path, int flags);
        [DllImport(SystemLibrary)]
        private static extern int fsync(int descriptor);
        [DllImport(SystemLibrary)]
        private static extern int close(int descriptor);

        private static void FlushDirectory(string folder)
        {
            var descriptor = open(folder, 0);
            try
            {
                if (descriptor < 0 || fsync(descriptor) != 0)
                {
                    throw new IOException($"Could not flush directory {folder}.");
                }
            }
            finally
            {
                if (descriptor >= 0)
                {
                    close(descriptor);
                }
            }
        }
#endif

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
        internal static string ReadStart(string path, out bool whole, int limit = MaxBytes)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1);
            limit = Math.Min(limit, MaxBytes);
            whole = stream.Length <= limit;
            using var reader = new BinaryReader(stream);
            var content = reader.ReadBytes((int)Math.Min(stream.Length, limit));
            using var text = new StreamReader(new MemoryStream(content));
            return text.ReadToEnd();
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
