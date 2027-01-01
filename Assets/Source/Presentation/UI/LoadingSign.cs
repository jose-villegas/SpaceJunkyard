using System;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.UI
{
    // One panel for the whole game. A screen or write reports the result without waiting for the picture.
    internal sealed class LoadingSign : MonoBehaviour
    {
        private const string Layout = "LoadingSign";
        private const string LoadingRow = "loading";
        private const string SavingRow = "saving";
        private const string LoadingWord = "sign.loading";
        private const string SavingWord = "sign.saving";
        private const float Row = 24;
        private const float BoxHeight = 48;
        private const float GlowWidth = 105;
        private const float GlowHeight = 119;
        private const float WordGlowWidth = 112;
        private const float IconDelay = 0.08f;
        private const float IconFade = UiMotion.Long - IconDelay;
        private const float CornerMove = 6;

        private static LoadingSign _current;

        private PanelSettings _settings;
        private VisualElement _root;
        private VisualElement _safe;
        private VisualElement _glow;
        private VisualElement _position;
        private WaitingDots _dots;
        private IDisposable _language;
        private WorkRow _loading;
        private WorkRow _saving;
        private Travel _rows;
        private Travel _width;

        private void Update()
        {
            var now = LoadingWork.Now;
            var fadeSeconds = UiMotion.Reduced ? 0 : UiMotion.Long;
            LoadingWork.Loading.Tick(now, fadeSeconds);
            LoadingWork.Saving.Tick(now, fadeSeconds);
            Draw(now);
        }

        private void OnDestroy()
        {
            _language?.Dispose();
            Destroy(_settings);
        }

        private void OnApplicationPause(bool paused) => LoadingWork.Pause(paused);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            SceneManager.sceneLoaded -= Mount;
            _current = null;
        }

        internal static void Begin()
        {
            SceneManager.sceneLoaded -= Mount;
            SceneManager.sceneLoaded += Mount;
            LoadingWork.Started -= Wake;
            LoadingWork.Started += Wake;
        }

        private static void Wake()
        {
            if (_current != null)
            {
                _current.enabled = true;
            }
        }

        private static void Mount(Scene scene, LoadSceneMode mode)
        {
            if (_current != null)
            {
                return;
            }
            foreach (var document in FindObjectsByType<UIDocument>(FindObjectsInactive.Exclude))
            {
                if (document.gameObject.scene == scene && document.panelSettings != null)
                {
                    var host = new GameObject(Layout) { hideFlags = HideFlags.HideInHierarchy };
                    DontDestroyOnLoad(host);
                    _current = host.AddComponent<LoadingSign>();
                    _current.Make(host, document.panelSettings);
                    return;
                }
            }
        }

        private void Make(GameObject host, PanelSettings source)
        {
            _settings = Instantiate(source);
            _settings.sortingOrder = short.MaxValue;
            _settings.targetTexture = null;
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = _settings;
            document.visualTreeAsset = Resources.Load<VisualTreeAsset>(Layout);
            _root = document.rootVisualElement;
            _root.pickingMode = PickingMode.Ignore;
            _root.RegisterCallback<AttachToPanelEvent>(evt => IgnorePanelRoot(evt.destinationPanel));
            IgnorePanelRoot(_root.panel);
            UiSize.Track(_settings, source);
            _root.Query<VisualElement>().ForEach(element => element.pickingMode = PickingMode.Ignore);
            _safe = _root.Q<SafeArea>();
            _position = _root.Q("sign-position");
            _glow = _root.Q("sign-glow");
            _dots = _root.Q<WaitingDots>();
            _loading = new WorkRow(_position.Q(LoadingRow), LoadingWork.Loading);
            _saving = new WorkRow(_position.Q(SavingRow), LoadingWork.Saving);
            _language = GameLanguage.Watch(text =>
            {
                Translate(_loading, LoadingWord, text);
                Translate(_saving, SavingWord, text);
            });
            Draw(LoadingWork.Now);
        }

        private static void Translate(WorkRow row, string key, Shared.Localization.ILocalizer text)
        {
            row.Word.text = text.Get(key);
            GameLanguage.ApplyFont(row.Word, text.Language);
        }

        private static void IgnorePanelRoot(IPanel panel)
        {
            if (panel != null)
            {
                panel.visualTree.pickingMode = PickingMode.Ignore;
            }
        }

        private void Draw(double now)
        {
            var visible = LoadingWork.Loading.Visible || LoadingWork.Saving.Visible;
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible)
            {
                _dots.Waiting = false;
                _rows = default;
                _width = default;
                enabled = LoadingWork.Loading.Pending > 0 || LoadingWork.Saving.Pending > 0;
                return;
            }
            var lower = _rows.To(LoadingWork.Loading.Visible && LoadingWork.Saving.Visible ? Row : 0, now);
            _loading.Draw(now, lower);
            _saving.Draw(now, 0);
            _position.style.height = BoxHeight + lower;
            var dots = Mathf.Max(_loading.Dots(now), _saving.Dots(now));
            var moving = dots > 0;
            if (_dots.Waiting != moving)
            {
                _dots.Waiting = moving;
            }
            _dots.style.opacity = dots;
            _dots.style.translate = new Translate(0, lower);
            _glow.style.opacity = Mathf.Max(_loading.Glow(now), _saving.Glow(now));
            var word = Mathf.Max(_loading.WordWidth(), _saving.WordWidth());
            _glow.style.width = GlowWidth + _width.To(word > 0 ? WordGlowWidth + word - GlowWidth : 0, now)
                + InsetOf(_safe.resolvedStyle.left);
            _glow.style.height = GlowHeight + lower + InsetOf(_safe.resolvedStyle.top);
        }

        private static float Progress(double elapsed, float duration) => Mathf.Clamp01((float)(elapsed / duration));
        private static float InsetOf(float value) => float.IsFinite(value) ? value : 0;

        private struct Travel
        {
            private float _from;
            private float _to;
            private double _since;

            internal float To(float target, double now)
            {
                var part = UiMotion.Reduced ? 1 : Progress(now - _since, UiMotion.Long);
                var place = Mathf.SmoothStep(_from, _to, part);
                if (_to == target)
                {
                    return place;
                }
                (_from, _to, _since) = (place, target, now);
                return UiMotion.Reduced ? target : place;
            }
        }

        private sealed class WorkRow
        {
            private readonly VisualElement _row;
            private readonly PanelBadge _badge;
            private readonly LoadingWork.Channel _work;
            internal Label Word { get; }

            internal WorkRow(VisualElement row, LoadingWork.Channel work)
            {
                (_row, _work) = (row, work);
                row.style.display = DisplayStyle.None;
                Word = row.Q<Label>();
                _badge = row.Q<PanelBadge>();
            }

            internal void Draw(double now, float lower)
            {
                _row.style.display = _work.Visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!_work.Visible)
                {
                    return;
                }
                var fade = Fade(now);
                var gone = _work.Failed ? 0 : CornerMove * fade;
                _row.style.translate = new Translate(-gone, -gone);
                _row.style.top = lower;
                _row.style.opacity = Coming(now, IconDelay, IconFade) * (1 - fade);
                Word.style.display = _work.WithWord ? DisplayStyle.Flex : DisplayStyle.None;
                var check = now >= _work.CheckedAt;
                _badge.Show(check ? MessageLevel.Info : null, BadgeSign.Well);
                if (check)
                {
                    var t = UiMotion.Reduced ? 1 : Progress(now - _work.CheckedAt, UiMotion.Middle);
                    _badge.style.scale = new Scale(Vector2.one * Mathf.LerpUnclamped(UiMotion.Small, 1, Back(t)));
                    _badge.style.opacity = UiMotion.Reduced ? 1 : Mathf.Min(1, t * 2);
                }
            }

            internal float Dots(double now)
            {
                if (!_work.Visible || now >= _work.FailedAt)
                {
                    return 0;
                }
                var fade = Progress(now - _work.CheckedAt - UiMotion.Middle, UiMotion.Short);
                return Coming(now, IconDelay, IconFade) * (1 - (UiMotion.Reduced && now >= _work.CheckedAt ? 1 : fade));
            }

            internal float Glow(double now) => _work.Visible ? Coming(now, 0, UiMotion.Long) * (1 - Fade(now)) : 0;

            internal float WordWidth()
            {
                return _work.Visible && _work.WithWord && float.IsFinite(Word.layout.width) ? Word.layout.width : 0;
            }

            private float Coming(double now, float delay, float duration) =>
                UiMotion.Reduced ? 1 : Progress(now - _work.ShownAt - delay, duration);

            private float Fade(double now)
            {
                var start = _work.FadeAt;
                return UiMotion.Reduced ? (now >= start ? 1 : 0) : Mathf.SmoothStep(0, 1, Progress(now - start, UiMotion.Long));
            }

            private static float Back(float t)
            {
                const float overshoot = 1.70158f;
                var rest = t - 1;
                return 1 + (overshoot + 1) * rest * rest * rest + overshoot * rest * rest;
            }
        }
    }
}
