using System;
using System.IO;
using SpaceJunkyard.Presentation.Clay;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // Shows how the selected part stands, below the numbers of its file. Drag to turn it.
    [CustomEditor(typeof(PartImporter))]
    internal sealed class PartImporterEditor : ScriptedImporterEditor
    {
        private const int MostPixels = 768;
        private const float LineHeight = 18;

        private readonly Texture2D[] _pictures = new Texture2D[2];
        private Vector2 _turned;
        private PartStage.Spot _spot;
        // What the pictures were taken of.
        private string _drawn;
        private string _words = "";

        public override bool showImportedObject => false;
        protected override bool needsApplyRevert => false;
        // Or the preview would be that of the baked part, which has none.
        protected override bool useAssetDrawPreview => false;

        private string AssetPath => ((AssetImporter)target).assetPath;

        public override void OnDisable()
        {
            Forget();
            base.OnDisable();
        }

        public override void OnInspectorGUI()
        {
            if (Trouble(out var stand) is { } trouble)
            {
                EditorGUILayout.HelpBox(trouble, MessageType.Info);
                return;
            }
            foreach (var line in PartStage.Numbers(stand))
            {
                EditorGUILayout.LabelField(line);
            }
        }

        public override bool HasPreviewGUI()
        {
            return true;
        }

        public override void OnPreviewSettings()
        {
            _spot = (PartStage.Spot)GUILayout.Toolbar((int)_spot, Enum.GetNames(typeof(PartStage.Spot)), EditorStyles.toolbarButton);
        }

        public override void OnPreviewGUI(Rect area, GUIStyle background)
        {
            Show(area, false);
        }

        public override void OnInteractivePreviewGUI(Rect area, GUIStyle background)
        {
            Show(area, Turn(area));
        }

        // Rougher while it turns, so it follows the mouse.
        private void Show(Rect area, bool turning)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }
            var trouble = Trouble(out _);
            var stage = trouble == null ? PartStage.Shared(Repaint) : null;
            if (stage == null)
            {
                EditorGUI.DropShadowLabel(area, trouble ?? "Setting up the stage");
                return;
            }
            var side = Mathf.Floor(Mathf.Min(area.width / 2, area.height - LineHeight));
            if (side < 1)
            {
                return;
            }
            Draw(stage, Mathf.Clamp((int)(side * EditorGUIUtility.pixelsPerPoint), 32, MostPixels), turning ? 1 : 2);
            for (var i = 0; i < 2; i++)
            {
                GUI.DrawTexture(new Rect(area.center.x + (i - 1) * side, area.y, side, side), _pictures[i], ScaleMode.ScaleToFit, true);
            }
            GUI.Label(new Rect(area.x, area.y + side, area.width, LineHeight), _words, EditorStyles.centeredGreyMiniLabel);
        }

        private void Draw(PartStage stage, int pixels, int supersampling)
        {
            var id = Path.GetFileNameWithoutExtension(AssetPath);
            var version = AssetDatabase.GetAssetDependencyHash(AssetPath).ToString();
            var now = $"{id} {version} {_turned} {_spot} {pixels} {supersampling}";
            if (now == _drawn && _pictures[0] != null)
            {
                return;
            }
            Forget();
            _pictures[0] = stage.Alone(id, version, _turned, pixels, supersampling);
            _pictures[1] = stage.OnShip(id, version, _spot, _turned, pixels, out _words, supersampling);
            _drawn = now;
        }

        // True while the mouse turns it.
        private bool Turn(Rect area)
        {
            var id = GUIUtility.GetControlID(FocusType.Passive);
            var input = Event.current;
            switch (input.GetTypeForControl(id))
            {
                case EventType.MouseDown when input.button == 0 && area.Contains(input.mousePosition):
                    GUIUtility.hotControl = id;
                    input.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    _turned += input.delta / 2;
                    input.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    input.Use();
                    Repaint();
                    break;
            }
            return GUIUtility.hotControl == id;
        }

        // Why there is nothing to show, or null.
        private string Trouble(out PartStand stand)
        {
            stand = default;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return "Not in Play Mode.";
            }
            var part = AssetDatabase.LoadAssetAtPath<BakedPart>(AssetPath);
            if (part == null)
            {
                return "This part could not be read. The Console says why.";
            }
            if (part.Hull)
            {
                return "The hull stands on nothing. All others stand on it.";
            }
            return PartLibrary.TryFindStand(part.name, out stand) ? null : "This part is not in the catalogue.";
        }

        private void Forget()
        {
            foreach (var picture in _pictures)
            {
                DestroyImmediate(picture);
            }
        }
    }
}
