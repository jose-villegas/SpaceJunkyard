using System.IO;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    [CustomEditor(typeof(YardImporter))]
    internal sealed class YardImporterEditor : ScriptedImporterEditor
    {
        private const string PreviewLabel = "Preview";
        private const string BakeLabel = "Bake";
        private const string TrialLabel = "20-second GPU trial";
        private const string LowShareLabel = "Lower GPU share";
        private const string CancelLabel = "Cancel";
        private const string CardLabel = "Graphics card";
        private static readonly string[] Views = { "Dock", "Whole hall" };
        private static readonly string[] PreviewFiles = { YardBake.Dock, YardBake.Around };
        private readonly Texture2D[] _previews = new Texture2D[2];
        private readonly long[] _versions = new long[2];
        private int _view;
        private bool _lowShare;

        public override bool showImportedObject => false;
        protected override bool needsApplyRevert => false;

        public override void OnEnable()
        {
            base.OnEnable();
            EditorApplication.update += Refresh;
        }

        public override void OnDisable()
        {
            EditorApplication.update -= Refresh;
            foreach (var preview in _previews)
            {
                DestroyImmediate(preview);
            }
            base.OnDisable();
        }

        public override void OnInspectorGUI()
        {
            var asset = ((AssetImporter)target).assetPath;
            EditorGUILayout.LabelField(CardLabel, SystemInfo.graphicsDeviceName);
            using (new EditorGUI.DisabledScope(YardBake.Busy || YardBake.ScriptsUnready))
            {
                _lowShare = EditorGUILayout.Toggle(LowShareLabel, _lowShare);
                if (GUILayout.Button(PreviewLabel))
                {
                    YardBake.Start(asset, true, _lowShare);
                }
                using (new EditorGUI.DisabledScope(asset != YardImporter.Bay))
                {
                    if (GUILayout.Button(TrialLabel))
                    {
                        YardBake.Start(asset, false, _lowShare, trial: true);
                    }
                    if (GUILayout.Button(BakeLabel))
                    {
                        YardBake.Start(asset, false, _lowShare);
                    }
                }
            }
            if (YardBake.Busy && GUILayout.Button(CancelLabel))
            {
                YardBake.Cancel();
            }
            if (!string.IsNullOrEmpty(YardBake.Status))
            {
                EditorGUILayout.HelpBox(YardBake.Status, MessageType.Info);
            }
            if (_previews[0] != null)
            {
                _view = GUILayout.Toolbar(_view, Views);
                if (_previews[_view] is { } preview)
                {
                    var area = GUILayoutUtility.GetAspectRect((float)preview.width / preview.height);
                    GUI.DrawTexture(area, preview, ScaleMode.ScaleToFit);
                }
            }
        }

        private void Refresh()
        {
            if (YardBake.Busy)
            {
                Repaint();
                return;
            }
            for (var i = 0; i < PreviewFiles.Length; ++i)
            {
                var path = Path.Combine(YardBake.PreviewDirectory(((AssetImporter)target).assetPath), PreviewFiles[i]);
                var version = File.GetLastWriteTimeUtc(path).Ticks;
                if (version == _versions[i] || !File.Exists(path))
                {
                    continue;
                }
                _versions[i] = version;
                DestroyImmediate(_previews[i]);
                _previews[i] = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
                _previews[i].LoadImage(File.ReadAllBytes(path));
                Repaint();
            }
        }
    }
}
