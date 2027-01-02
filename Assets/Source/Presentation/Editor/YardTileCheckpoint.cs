using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Mathematics;

namespace SpaceJunkyard.Presentation.Editor
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct YardSavedPixel
    {
        internal float4 Light;
        internal float Key, SquaredLight;
        internal uint Seed;
        internal float Lost, Transport;
        internal float3 Emission, Paint, Face;
        internal float Over;
    }

    internal sealed class YardTileCheckpoint
    {
        private const string TileSuffix = ".tile";
        private const string TemporarySuffix = ".writing";
        internal const string FolderName = "Tiles";
        private const string Pilot = "pilot";
        private const string Final = "final";
        private static readonly int DigestLength = Fingerprint.Digest(Array.Empty<byte>()).Length;
        private readonly string _folder;
        private readonly int _pixels;
        private readonly int _bytes;

        internal YardTileCheckpoint(string root, string source, string picture, int pixels)
        {
            _folder = Path.Combine(root, FolderName, source, picture);
            _pixels = pixels;
            _bytes = pixels * Marshal.SizeOf<YardSavedPixel>();
        }

        private string Tile(bool pilot, int index) => Path.Combine(_folder, $"{(pilot ? Pilot : Final)}-{index}{TileSuffix}");

        internal YardSavedPixel[] Read(bool pilot, int index, int samples)
        {
            var path = Tile(pilot, index);
            if (!File.Exists(path))
            {
                return null;
            }
            var record = File.ReadAllBytes(path);
            if (record.Length != _bytes + DigestLength + sizeof(int) ||
                BitConverter.ToInt32(record, _bytes + DigestLength) != samples)
            {
                return null;
            }
            var bytes = record.AsSpan(0, _bytes).ToArray();
            var digest = Encoding.ASCII.GetString(record, _bytes, DigestLength);
            return digest == Fingerprint.Digest(bytes) ? MemoryMarshal.Cast<byte, YardSavedPixel>(bytes.AsSpan()).ToArray() : null;
        }

        internal void Save(bool pilot, int index, int samples, YardSavedPixel[] pixels)
        {
            if (pixels.Length != _pixels)
            {
                throw new InvalidOperationException("The yard tile checkpoint has the wrong size.");
            }
            // Every traced pixel has a seed that is never 0. A lost device can answer with zeros instead of an error.
            if (Array.Exists(pixels, pixel => pixel.Seed == 0))
            {
                throw new InvalidOperationException("The GPU returned an empty yard tile. It was not saved; earlier tiles are.");
            }
            Directory.CreateDirectory(_folder);
            var path = Tile(pilot, index);
            var pending = path + TemporarySuffix;
            var bytes = MemoryMarshal.AsBytes(pixels.AsSpan()).ToArray();
            using (var file = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Write(Encoding.ASCII.GetBytes(Fingerprint.Digest(bytes)));
                file.Write(BitConverter.GetBytes(samples));
                file.Flush(true);
            }
            if (File.Exists(path))
            {
                File.Replace(pending, path, null);
            }
            else
            {
                File.Move(pending, path);
            }
        }

        internal void Clear(int tiles)
        {
            for (var index = 0; index < tiles; ++index)
            {
                File.Delete(Tile(true, index));
                File.Delete(Tile(false, index));
                File.Delete(Tile(true, index) + TemporarySuffix);
                File.Delete(Tile(false, index) + TemporarySuffix);
            }
        }
    }
}
