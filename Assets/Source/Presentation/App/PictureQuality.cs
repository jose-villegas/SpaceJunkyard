using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SpaceJunkyard.Presentation.App
{
    // The size of the picture that the glow starts from.
    internal enum GlowSize
    {
        Off,
        Quarter,
        Half
    }

    internal enum EdgeSmoothing
    {
        Off,
        FXAA,
        SMAA
    }

    // Brings the dials to the render pipeline. As long as they ask for what the project's own settings hold, nothing is
    // touched. After that a copy takes their place, because the editor would save changes to the asset itself.
    internal static class PictureQuality
    {
        private const string ScreenCameraTag = "MainCamera";

        private static UniversalRenderPipelineAsset _original;
        private static UniversalRenderPipelineAsset _copy;
        private static VolumeProfile _look;
        // The project's quality level that the copy stands in.
        private static int _level;
        // The group whose pictures are halved, how often, in which quality level, and what the project's settings hold there.
        private static string _group;
        private static int _halvings;
        private static int _halvedLevel;
        private static TextureMipmapLimitSettings _limit;

        // Builds leave the shadow shaders out if no pipeline in them has shadows.
        internal static bool HasShadows => Current != null && Current.supportsMainLightShadows;
        private static UniversalRenderPipelineAsset Current => QualitySettings.renderPipeline as UniversalRenderPipelineAsset;

        internal static void Apply()
        {
            if (Application.isPlaying)
            {
                for (var index = 0; index < SceneManager.sceneCount; index++)
                {
                    ApplyEdges(SceneManager.GetSceneAt(index));
                }
            }
            var current = Current;
            if (current == null || current != _copy && Fits(current))
            {
                return;
            }
            if (current != _copy)
            {
                Release();
                Replace(current);
            }
            _copy.renderScale = Quality.Scale.Value;
            // At exactly half the size the automatic filter shows hard squares, but only in the editor. Builds leave it out.
            _copy.upscalingFilter = _copy.renderScale == 1 ? _original.upscalingFilter : UpscalingFilterSelection.Linear;
            var shadows = Quality.YardShadows.Value;
            _copy.shadowDistance = shadows > 0 ? _original.shadowDistance : 0;
            if (shadows > 0)
            {
                _copy.mainLightShadowmapResolution = shadows;
            }
            SetGlow(Quality.Glow.Value);
        }

        // Halves the sides of a group's pictures this often. They come from the same files: their largest mip levels are never
        // loaded. Has to be asked for with 0 at the end, which puts the project's own settings back. Knows one group at a time.
        internal static void Halve(string group, int times)
        {
            var level = QualitySettings.GetQualityLevel();
            if (_halvings == times && (times == 0 || _halvedLevel == level))
            {
                return;
            }
            Restore();
            if (times == 0 || !TextureMipmapLimitGroups.HasGroup(group))
            {
                return;
            }
            (_group, _halvings, _halvedLevel) = (group, times, level);
            _limit = QualitySettings.GetTextureMipmapLimitSettings(group);
            QualitySettings.SetTextureMipmapLimitSettings(group, new TextureMipmapLimitSettings
            {
                limitBiasMode = TextureMipmapLimitBiasMode.OffsetGlobalLimit, limitBias = times
            });
            ReleaseAtTheEnd();
        }

        // Puts the project's own settings back.
        internal static void Release()
        {
            Restore();
            if (_copy == null)
            {
                return;
            }
            var level = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(_level, false);
            QualitySettings.renderPipeline = _original;
            QualitySettings.SetQualityLevel(level, false);
            // At once, as a game that ends has no later.
            foreach (var component in _look.components)
            {
                Object.DestroyImmediate(component);
            }
            Object.DestroyImmediate(_look);
            Object.DestroyImmediate(_copy);
            _original = _copy = null;
            _look = null;
        }

        internal static int ShadowsOf(UniversalRenderPipelineAsset pipeline)
        {
            return pipeline.supportsMainLightShadows && pipeline.shadowDistance > 0 ? pipeline.mainLightShadowmapResolution : 0;
        }

        internal static GlowSize GlowOf(VolumeProfile look)
        {
            if (!look.TryGet(out Bloom bloom) || !bloom.active)
            {
                return GlowSize.Off;
            }
            return bloom.downscale.value == BloomDownscaleMode.Quarter ? GlowSize.Quarter : GlowSize.Half;
        }

        // A smaller start needs one step less to reach as wide.
        internal static int GlowSteps(GlowSize glow)
        {
            return glow == GlowSize.Quarter ? 3 : 4;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void WatchScreens()
        {
            SceneManager.sceneLoaded -= ScreenLoaded;
            SceneManager.sceneLoaded += ScreenLoaded;
        }

        private static void ScreenLoaded(Scene scene, LoadSceneMode mode)
        {
            ApplyEdges(scene);
        }

        private static void ApplyEdges(Scene scene)
        {
            if (!scene.isLoaded || scene.name is not (SceneNames.Launcher or SceneNames.Shipyard or
                SceneNames.SampleScene or SceneNames.ClayWorkshop))
            {
                return;
            }
            var mode = Quality.SmoothEdges.Value switch
            {
                EdgeSmoothing.FXAA => AntialiasingMode.FastApproximateAntialiasing,
                EdgeSmoothing.SMAA => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
                _ => AntialiasingMode.None
            };
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                {
                    if (camera.CompareTag(ScreenCameraTag) && camera.TryGetComponent(out UniversalAdditionalCameraData data))
                    {
                        data.antialiasing = mode;
                    }
                }
            }
        }

        private static bool Fits(UniversalRenderPipelineAsset pipeline)
        {
            return Mathf.Approximately(pipeline.renderScale, Quality.Scale.Value) &&
                ShadowsOf(pipeline) == Quality.YardShadows.Value && GlowOf(pipeline.volumeProfile) == Quality.Glow.Value;
        }

        private static void Replace(UniversalRenderPipelineAsset original)
        {
            _original = original;
            _level = QualitySettings.GetQualityLevel();
            _copy = Object.Instantiate(original);
            _copy.hideFlags = HideFlags.HideAndDontSave;
            // A copied profile would still share its parts with the asset.
            _look = ScriptableObject.CreateInstance<VolumeProfile>();
            _look.hideFlags = HideFlags.HideAndDontSave;
            foreach (var component in original.volumeProfile.components)
            {
                var part = Object.Instantiate(component);
                part.hideFlags = HideFlags.HideAndDontSave;
                _look.components.Add(part);
            }
            _copy.volumeProfile = _look;
            QualitySettings.renderPipeline = _copy;
            ReleaseAtTheEnd();
        }

        private static void Restore()
        {
            if (_halvings == 0)
            {
                return;
            }
            var level = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(_halvedLevel, false);
            QualitySettings.SetTextureMipmapLimitSettings(_group, _limit);
            QualitySettings.SetQualityLevel(level, false);
            _halvings = 0;
        }

        private static void ReleaseAtTheEnd()
        {
#if UNITY_EDITOR
            // The editor keeps the quality settings when a game ends, and forgets this class when scripts change.
            Application.quitting -= Release;
            Application.quitting += Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Release;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Release;
#endif
        }

        private static void SetGlow(GlowSize glow)
        {
            if (!_look.TryGet(out Bloom bloom))
            {
                return;
            }
            bloom.active = glow != GlowSize.Off;
            bloom.downscale.value = glow == GlowSize.Quarter ? BloomDownscaleMode.Quarter : BloomDownscaleMode.Half;
            bloom.maxIterations.value = GlowSteps(glow);
            // The pipeline reads the profile only when it starts.
            VolumeManager.instance.OnVolumeProfileChanged(_look);
        }
    }
}
