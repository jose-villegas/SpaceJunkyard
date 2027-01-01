using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Yard;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    internal static class YardBake
    {
        internal const string PreviewFolder = "Library/YardBake";
        private const string SourceFolder = "Assets/Source/Presentation/Editor/";
        private const string ClayFolder = "Assets/Art/Clay/";
        private const string ShaderPath = SourceFolder + "YardTrace.compute";
        private const string Impressions = ClayFolder + "Impressions.png";
        private const string PartCompiler = SourceFolder + "PartBake.cs";
        internal const string Dock = "Dock.png";
        internal const string Around = "Dock around.png";
        internal const string Lamp = "Dock lamp.png";
        internal const string Overhead = "Dock overhead.png";
        private const string Stamp = "yard-bake:";
        private const string PreviewArg = "-yardPreview";
        private const string TrialArg = "-yardTrial";
        private const string LowShareArg = "-yardLowShare";
        private const string FullShareArg = "-yardFullShare";
        // How long a bake without rests keeps the editor from handling events.
        private const int FullTurnMilliseconds = 100;
        private const string QuitArg = "-quit";
        private const string TrialStarting = "Starting the yard GPU trial.";
        private const string Preparing = "Preparing the yard.";
        private const string Canceled = "Yard bake canceled. Completed tiles are saved.";
        private const int TrialSeconds = 20;
        private const string PreviewTitle = "Preview";
        private const string YardTitle = "Yard";
        private const string PngSuffix = ".png";
        private const string PendingSuffix = ".pending";
        private const string BackupSuffix = ".previous";
        private const string CheckpointName = "Checkpoint";
        private const string RawName = "Raw";
        private const string NoRaw = "There are no raw pictures of this very yard and baker. Bake the yard first.";
        private const string PreviewCheckpointName = "PreviewCheckpoint";
        private const string MarkSuffix = ".stamp";
        private static readonly Vector2Int PreviewSize = new(1024, 512);
        private static readonly Vector2Int GameSize = new(4096, 2048);
        private static readonly Vector2Int TrialSize = new(512, 256);
        private static readonly Vector2 TrialCenter = new(-5, -1.7f);
        private static readonly string[] Pictures = { Dock, Around, Lamp };
        private static readonly string[] NoShares = { };
        private static readonly string[] PicturesWithOverhead = { Dock, Around, Lamp, Overhead };
        private static readonly string[] Sources =
        {
            ShaderPath, SourceFolder + "YardTrace.hlsl", SourceFolder + "YardAir.hlsl", SourceFolder + "YardClay.hlsl", SourceFolder + "YardFinish.hlsl", Impressions, PartCompiler,
            SourceFolder + "YardBake.cs", SourceFolder + "YardBuffers.cs", SourceFolder + "YardPictureBake.cs", SourceFolder + "YardDenoiser.cs",
            SourceFolder + "YardGpuPacer.cs", SourceFolder + "YardGpuCard.cs", SourceFolder + "YardTileCheckpoint.cs", SourceFolder + "YardSlowStep.cs",
            SourceFolder + "YardCheck.cs", SourceFolder + "YardDefinition.cs", SourceFolder + "YardImporter.cs",
            SourceFolder + "PartDefinition.cs", SourceFolder + "PartImporter.cs", SourceFolder + "DefinitionImporter.cs",
            SourceFolder + "DefinitionFields.cs", SourceFolder + "DefinitionChecks.cs",
            "Assets/Source/Presentation/Clay/BakedPart.cs", "Assets/Source/Presentation/Yard/YardDock.cs"
        };

        private static readonly Stopwatch TrialClock = new();
        private static IEnumerator<YardGpuWork> _work;
        private static YardGpuPacer _pacer;
        private static bool _stopping, _batch, _trial;
        private static int _exitCode;
        internal static bool Busy => _work != null;
        internal static bool ScriptsUnready => EditorApplication.isCompiling || EditorUtility.scriptCompilationFailed;
        internal static string Status { get; private set; }

        internal static string PreviewDirectory(string asset) =>
            asset == YardImporter.Bay ? PreviewFolder : Path.Combine(PreviewFolder, AssetDatabase.AssetPathToGUID(asset));

        internal static void Start(string asset, bool preview, YardGpuShare share, bool trial = false, bool batch = false)
        {
            if (Busy)
            {
                return;
            }
            (_batch, _trial, _stopping, _exitCode) = (batch, trial, false, 0);
            _pacer = new YardGpuPacer(share);
            TrialClock.Reset();
            _work = Render(asset, preview, trial, _pacer).GetEnumerator();
            Status = trial ? TrialStarting : Preparing;
            EditorApplication.LockReloadAssemblies();
            EditorApplication.update += Update;
            EditorApplication.quitting += Quitting;
        }

        internal static void Cancel()
        {
            Status = Canceled;
            _stopping = true;
        }

        private static void Quitting()
        {
            _batch = false;
            Cancel();
        }

        private static void Finish()
        {
            var report = $"Longest yard compute dispatch (submit to readback): {_pacer.Longest:F1} ms. By stage: {_pacer.Report}.";
            if (_trial)
            {
                report = $"Yard GPU trial: {TrialClock.Elapsed.TotalSeconds:F1}s, {_pacer.FinishedPaths:N0} completed paths. {report}";
                if (!_stopping)
                {
                    if (_pacer.FinishedPaths > 0)
                    {
                        var fullPaths = (long)GameSize.x * GameSize.y * (Pictures.Length - 1) * YardPictureBake.AverageSamples;
                        var estimate = TrialClock.Elapsed.TotalMinutes * fullPaths / _pacer.FinishedPaths;
                        report += $" At this crop's rate: about {estimate:F0} min for both maps, before checkpoints and full-scene variation.";
                    }
                    Status = report;
                }
            }
            Debug.Log(report);
            var batch = _batch;
            var result = _exitCode;
            _work?.Dispose();
            _work = null;
            EditorApplication.update -= Update;
            EditorApplication.quitting -= Quitting;
            EditorApplication.UnlockReloadAssemblies();
            if (batch)
            {
                EditorApplication.Exit(result);
            }
        }

        // The asynchronous editor pump owns the batch session and exits it when the operation ends.
        public static void Batch()
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Contains(QuitArg) || (args.Contains(PreviewArg) && args.Contains(TrialArg)))
            {
                throw new ArgumentException("The asynchronous yard batch needs no -quit and accepts only one of -yardTrial and -yardPreview.");
            }
            var share = args.Contains(FullShareArg) ? YardGpuShare.Full : args.Contains(LowShareArg) ? YardGpuShare.Low : YardGpuShare.Normal;
            Start(YardImporter.Bay, args.Contains(PreviewArg), share, args.Contains(TrialArg), true);
        }

        // Puts the last bake into the game as it was before the denoiser. Needs no card.
        public static void UseRaw()
        {
            var asset = YardImporter.Bay;
            var parts = YardCheck.AllParts();
            var yard = YardDefinition.Load(asset, parts);
            var source = Source(asset, yard, parts);
            var folder = Path.Combine(PreviewDirectory(asset), RawName);
            var images = new Dictionary<string, byte[]>();
            if (!Resume(folder, source, Dock, Shares(yard), images) || !Resume(folder, source, Around, NoShares, images))
            {
                throw new InvalidOperationException(NoRaw);
            }
            Save(asset, yard, images, source, false);
        }

        internal static string FreshnessProblem(string asset)
        {
            var parts = YardCheck.AllParts();
            var yard = YardDefinition.Read(File.ReadAllText(asset));
            var source = Source(asset, yard, parts);
            foreach (var name in yard.Overhead == null ? Pictures : PicturesWithOverhead)
            {
                var file = ClayFolder + name;
                if (!File.Exists(file) || AssetImporter.GetAtPath(file)?.userData != Mark(source, File.ReadAllBytes(file)))
                {
                    return $"{name} does not match the yard inputs or its recorded pixels; bake the yard again.";
                }
            }
            return YardImporter.LightOnShipProblem(yard);
        }

        private static void Update()
        {
            var turn = Stopwatch.StartNew();
            try
            {
                do
                {
                    Advance();
                }
                while (Busy && !_stopping && !_pacer.Rests && _pacer.CanSubmit && turn.ElapsedMilliseconds < FullTurnMilliseconds);
            }
            catch (Exception problem)
            {
                Status = problem.Message;
                Debug.LogException(problem);
                _exitCode = 1;
                _stopping = true;
            }
        }

        private static void Advance()
        {
            if (_stopping)
            {
                Finish();
                return;
            }
            if (_trial && TrialClock.Elapsed.TotalSeconds >= TrialSeconds)
            {
                Finish();
                return;
            }
            if (!_pacer.CanSubmit)
            {
                return;
            }
            if (!_work.MoveNext())
            {
                Finish();
                return;
            }
            if (_trial && !TrialClock.IsRunning && _work.Current.Stage != YardGpuStage.Warm)
            {
                TrialClock.Start();
            }
            // One request at a time, and none is left on the card when this returns.
            _pacer.Complete(_work.Current);
        }

        private static IEnumerable<YardGpuWork> Render(string asset, bool preview, bool trial, YardGpuPacer pacer)
        {
            RequireDevice();
            if (!preview && asset != YardImporter.Bay)
            {
                throw new InvalidOperationException("The game uses the bay yard. Other yards can be previewed.");
            }
            var timer = Stopwatch.StartNew();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            // The pictures are stamped with the scripts on disk, so those have to be the ones that run.
            if (ScriptsUnready)
            {
                throw new InvalidOperationException("The scripts are compiling or have errors. Start the yard bake again once they are compiled.");
            }
            var parts = YardCheck.AllParts();
            var input = File.ReadAllText(asset);
            var yard = preview ? YardDefinition.Read(input) : YardDefinition.Load(asset, parts);
            var source = Source(asset, yard, parts);
            if (File.ReadAllText(asset) != input)
            {
                throw new InvalidOperationException("The yard changed while it was being read. Start the bake again.");
            }
            using var buffers = new YardBuffers(yard, parts);
            var media = new YardMedia(yard);
            var shader = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath));
            var prints = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                LoadPrints(prints);
                if (trial)
                {
                    foreach (var request in Trial(shader, buffers, prints, media, pacer))
                    {
                        yield return request;
                    }
                    yield break;
                }
                var windows = new[] { new Vector4(0, 0, YardDock.Size.x, YardDock.Size.y), YardImporter.BoundsOf(yard) };
                var images = new Dictionary<string, byte[]>();
                var size = preview ? PreviewSize : GameSize;
                var checkpoint = Path.Combine(PreviewDirectory(asset), preview ? PreviewCheckpointName : CheckpointName);
                var raw = Path.Combine(PreviewDirectory(asset), RawName);
                var slowStep = new YardSlowStep(checkpoint, source);
                pacer.Remember(slowStep);
                foreach (var request in RenderPictures(windows, preview ? NoShares : Shares(yard), images, shader, buffers, prints, media, size, preview, checkpoint, raw, source, pacer, timer))
                {
                    yield return request;
                }
                if (Source(asset, YardDefinition.Read(File.ReadAllText(asset)), YardCheck.AllParts()) != source)
                {
                    throw new InvalidOperationException("Yard inputs changed during the bake. Bake the yard again.");
                }
                Save(asset, yard, images, source, preview);
                ClearCheckpoint(checkpoint);
                slowStep.Clear();
                Status = $"{(preview ? PreviewTitle : YardTitle)} baked in {timer.Elapsed.TotalSeconds:F1}s on {SystemInfo.graphicsDeviceName}.";
                Debug.Log(Status);
            }
            finally
            {
                Object.DestroyImmediate(prints);
                Object.DestroyImmediate(shader);
            }
        }

        private static IEnumerable<YardGpuWork> Trial(ComputeShader shader, YardBuffers buffers, Texture prints, YardMedia media,
            YardGpuPacer pacer)
        {
            var window = new Vector4(TrialCenter.x, TrialCenter.y,
                YardDock.Size.x * TrialSize.x / GameSize.x, YardDock.Size.y * TrialSize.y / GameSize.y);
            while (true)
            {
                using var picture = new YardPictureBake(shader, buffers, prints, media, window, TrialSize, false, true, pacer, null);
                foreach (var request in picture.Render())
                {
                    yield return request;
                }
            }
        }

        private static IEnumerable<YardGpuWork> RenderPictures(Vector4[] windows, string[] shares, Dictionary<string, byte[]> images,
            ComputeShader shader, YardBuffers buffers, Texture prints, YardMedia media, Vector2Int size, bool preview,
            string checkpoint, string raw, string source, YardGpuPacer pacer, Stopwatch timer)
        {
            for (var i = 0; i < windows.Length; ++i)
            {
                var name = Pictures[i];
                var kept = i == 0 ? shares : NoShares;
                if (Resume(checkpoint, source, name, kept, images))
                {
                    Debug.Log($"Resuming yard bake with the completed {name}.");
                    continue;
                }
                Status = $"Baking {name}";
                Debug.Log(Status);
                var tiles = checkpoint == null ? null : YardPictureBake.Checkpoint(checkpoint, source, name);
                using var picture = new YardPictureBake(shader, buffers, prints, media, windows[i], size, preview, kept.Length > 0, pacer, tiles);
                foreach (var request in picture.Render())
                {
                    yield return request;
                }
                KeepFile(raw, source, name, picture.RawColor);
                KeepFile(raw, source, Lamp, picture.RawKey);
                KeepFile(raw, source, Overhead, picture.RawOver);
                KeepPicture(images, checkpoint, source, name, picture.Color);
                KeepPicture(images, checkpoint, source, Lamp, picture.Key);
                KeepPicture(images, checkpoint, source, Overhead, picture.Over);
                tiles?.Clear(picture.TileCount);
                Debug.Log($"{name} baked at {timer.Elapsed.TotalSeconds:F1}s. The bright-dot limiter took {picture.Lost:P3} of its light.");
            }
        }

        private static string Source(string asset, YardDefinition yard, IReadOnlyDictionary<string, BakedPart> parts)
        {
            var paths = new SortedSet<string>(Sources, StringComparer.Ordinal) { asset };
            foreach (var entry in yard.Parts ?? Array.Empty<YardPart>())
            {
                if (!parts.TryGetValue(entry.Id, out var part))
                {
                    throw new FormatException($"The yard needs the missing part {entry.Id}. Bake the yard again after importing it.");
                }
                paths.Add(AssetDatabase.GetAssetPath(part));
            }
            var text = new StringBuilder();
            foreach (var file in paths)
            {
                var png = file.EndsWith(PngSuffix, StringComparison.Ordinal);
                var bytes = png ? File.ReadAllBytes(file) : Encoding.UTF8.GetBytes(File.ReadAllText(file).Replace("\r\n", "\n"));
                text.Append(file).Append('\n').Append(Fingerprint.Digest(bytes)).Append('\n');
            }
            return Fingerprint.Digest(Encoding.UTF8.GetBytes(text.ToString()));
        }

        // The maps that come with the sharp picture.
        private static string[] Shares(YardDefinition yard) => yard.Overhead == null ? new[] { Lamp } : new[] { Lamp, Overhead };

        private static string Mark(string source, byte[] png) => $"{Stamp}{source}:{Fingerprint.Digest(png)}";

        private static bool Resume(string folder, string source, string name, string[] shares, Dictionary<string, byte[]> images)
        {
            if (folder == null)
            {
                return false;
            }
            var names = shares.Prepend(name).ToArray();
            var found = Array.ConvertAll(names, each => ReadCheckpoint(folder, source, each));
            if (Array.IndexOf(found, null) >= 0)
            {
                return false;
            }
            for (var i = 0; i < names.Length; i++)
            {
                images.Add(names[i], found[i]);
            }
            return true;
        }

        private static byte[] ReadCheckpoint(string folder, string source, string name)
        {
            var file = Path.Combine(folder, name);
            var stamp = file + MarkSuffix;
            if (!File.Exists(file) || !File.Exists(stamp))
            {
                return null;
            }
            var bytes = File.ReadAllBytes(file);
            return File.ReadAllText(stamp) == Mark(source, bytes) ? bytes : null;
        }

        private static void KeepPicture(Dictionary<string, byte[]> images, string folder, string source, string name, byte[] bytes)
        {
            if (bytes == null)
            {
                return;
            }
            images.Add(name, bytes);
            KeepFile(folder, source, name, bytes);
        }

        private static void KeepFile(string folder, string source, string name, byte[] bytes)
        {
            if (folder == null || bytes == null)
            {
                return;
            }
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, name);
            File.WriteAllBytes(file, bytes);
            File.WriteAllText(file + MarkSuffix, Mark(source, bytes));
        }

        private static void ClearCheckpoint(string folder)
        {
            if (folder == null)
            {
                return;
            }
            foreach (var name in PicturesWithOverhead)
            {
                var file = Path.Combine(folder, name);
                File.Delete(file);
                File.Delete(file + MarkSuffix);
            }
        }

        private static void Save(string asset, YardDefinition yard, Dictionary<string, byte[]> images, string source, bool preview)
        {
            var folder = PreviewDirectory(asset);
            Directory.CreateDirectory(folder);
            if (preview)
            {
                foreach (var (name, png) in images)
                {
                    File.WriteAllBytes(Path.Combine(folder, name), png);
                }
                return;
            }
            // Only replace the textures after both sights rendered and inputs were rechecked.
            foreach (var (name, png) in images)
            {
                File.WriteAllBytes(Path.Combine(folder, name + PendingSuffix), png);
            }
            ReplacePictures(folder, images.Keys);
            foreach (var (name, png) in images)
            {
                var file = ClayFolder + name;
                AssetDatabase.ImportAsset(file, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(file);
                importer.userData = Mark(source, png);
                importer.SaveAndReimport();
            }
            YardImporter.ApplyPictures(yard);
        }

        private static void ReplacePictures(string folder, IEnumerable<string> names)
        {
            var replaced = new List<(string File, string Previous)>();
            try
            {
                foreach (var name in names)
                {
                    var file = ClayFolder + name;
                    var pending = Path.Combine(folder, name + PendingSuffix);
                    var previous = File.Exists(file) ? Path.Combine(folder, name + BackupSuffix) : null;
                    if (previous != null)
                    {
                        File.Replace(pending, file, previous);
                    }
                    else
                    {
                        File.Move(pending, file);
                    }
                    replaced.Add((file, previous));
                }
            }
            catch
            {
                foreach (var (file, previous) in replaced)
                {
                    if (previous == null)
                    {
                        File.Delete(file);
                    }
                    else
                    {
                        File.Replace(previous, file, null);
                    }
                }
                throw;
            }
            foreach (var (_, previous) in replaced)
            {
                if (previous != null)
                {
                    File.Delete(previous);
                }
            }
        }

        private static void LoadPrints(Texture2D prints)
        {
            if (!prints.LoadImage(File.ReadAllBytes(Impressions), true) ||
                prints.width != prints.height || (prints.width & (prints.width - 1)) != 0)
            {
                throw new FormatException("The yard fingerprints must be a square, power-of-two PNG.");
            }
        }

        internal static void RequireDevice()
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D12 ||
                !SystemInfo.supportsInlineRayTracing || !SystemInfo.supportsAsyncGPUReadback)
            {
                throw new NotSupportedException("The yard baker needs Direct3D 12 and a card that traces rays. Start Unity with -force-d3d12 and without -nographics.");
            }
            YardGpuCard.Require();
            if (AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath) == null)
            {
                throw new InvalidOperationException($"Import {ShaderPath} before baking the yard.");
            }
        }

    }
}
