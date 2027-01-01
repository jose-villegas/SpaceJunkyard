using System;
using System.Threading.Tasks;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.App
{
    // One panel for the whole game. A screen or write reports the result without waiting for the picture.
    internal sealed class LoadingSign : MonoBehaviour
    {
        private const string Layout = "LoadingSign";
        private const string LoadingRow = "loading";
        private const string SavingRow = "saving";
        private const string LoadingWord = "sign.loading";
        private const string SavingWord = "sign.saving";
        private const string LoadingKey = "sign.loading.seen";
        private const string SavingKey = "sign.saving.seen";
        private const float Row = 24;
        private const float BoxHeight = 48;
        private const float GlowWidth = 105;
        private const float GlowHeight = 119;
        private const float WordGlowWidth = 112;
        private const float ShowDelay = 0.4f;
        private const float SeeWord = 2.5f;
        private const float LeastDots = 0.6f;
        private const float HoldCheck = 1;
        private const float HoldWordCheck = 2;
        private const float IconDelay = 0.08f;
        private const float IconFade = UiMotion.Long - IconDelay;
        private const float CornerMove = 6;

        private static Channel Loading = new(LoadingKey);
        private static Channel Saving = new(SavingKey);
        private static LoadingSign _current;
        private static double _away;
        private static double? _pausedSince;

        private PanelSettings _settings;
        private VisualElement _root;
        private VisualElement _safe;
        private VisualElement _glow;
        private VisualElement _position;
        private WaitingDots _dots;
        private IDisposable _language;
        private Travel _rows;
        private Travel _width;

        internal static bool SavingNow => Saving.Pending > 0;
        internal static bool SavingShown => Saving.Visible;
        internal static Func<double> Clock { private get; set; } = RealTime;

        private void Update()
        {
            var now = Clock();
            Loading.Tick(now);
            Saving.Tick(now);
            Draw(now);
        }

        private void OnDestroy()
        {
            _language?.Dispose();
            Destroy(_settings);
        }

        private void OnApplicationPause(bool paused)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (paused)
            {
                _pausedSince ??= now;
            }
            else if (_pausedSince is { } since)
            {
                _away += now - since;
                _pausedSince = null;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            SceneManager.sceneLoaded -= Mount;
            _current = null;
            _away = 0;
            _pausedSince = null;
            Clock = RealTime;
            Loading = new Channel(LoadingKey);
            Saving = new Channel(SavingKey);
        }

        internal static void Begin()
        {
            SceneManager.sceneLoaded -= Mount;
            SceneManager.sceneLoaded += Mount;
        }

        internal static Job StartLoading() => Track(Loading, false);

        internal static async Task<T> Save<T>(bool player, Func<Task<T>> work, Func<T, bool> stored)
        {
            using var job = Track(Saving, player);
            var answer = await work();
            job.End(stored(answer));
            return answer;
        }

        private static Job Track(Channel channel, bool immediate)
        {
            channel.Begin(Clock(), immediate);
            if (_current != null)
            {
                _current.enabled = true;
            }
            return new Job(channel);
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
            Bind(Loading, LoadingRow);
            Bind(Saving, SavingRow);
            _language = GameLanguage.Watch(text =>
            {
                Translate(Loading, LoadingWord, text);
                Translate(Saving, SavingWord, text);
            });
            Draw(Clock());
        }

        private void Bind(Channel channel, string name)
        {
            var row = _position.Q(name);
            channel.Attach(row, row.Q<Label>(), row.Q<PanelBadge>());
        }

        private static void Translate(Channel channel, string key, Shared.Localization.ILocalizer text)
        {
            channel.Word.text = text.Get(key);
            GameLanguage.ApplyFont(channel.Word, text.Language);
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
            var visible = Loading.Visible || Saving.Visible;
            _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible)
            {
                _dots.Waiting = false;
                _rows = default;
                _width = default;
                enabled = Loading.Pending > 0 || Saving.Pending > 0;
                return;
            }
            var lower = _rows.To(Loading.Visible && Saving.Visible ? Row : 0, now);
            Loading.Draw(now, lower);
            Saving.Draw(now, 0);
            _position.style.height = BoxHeight + lower;
            var dots = Mathf.Max(Loading.Dots(now), Saving.Dots(now));
            var moving = dots > 0;
            if (_dots.Waiting != moving)
            {
                _dots.Waiting = moving;
            }
            _dots.style.opacity = dots;
            _dots.style.translate = new Translate(0, lower);
            _glow.style.opacity = Mathf.Max(Loading.Glow(now), Saving.Glow(now));
            var word = Mathf.Max(Loading.WordWidth(), Saving.WordWidth());
            _glow.style.width = GlowWidth + _width.To(word > 0 ? WordGlowWidth + word - GlowWidth : 0, now)
                + InsetOf(_safe.resolvedStyle.left);
            _glow.style.height = GlowHeight + lower + InsetOf(_safe.resolvedStyle.top);
        }

        private static float Progress(double elapsed, float duration) => Mathf.Clamp01((float)(elapsed / duration));
        private static float InsetOf(float value) => float.IsFinite(value) ? value : 0;
        private static double RealTime() => (_pausedSince ?? Time.realtimeSinceStartupAsDouble) - _away;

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

        internal sealed class Job : IDisposable
        {
            private Channel _channel;

            internal Job(Channel channel) => _channel = channel;

            public void Dispose() => End(false);

            internal void End(bool done)
            {
                _channel?.End(done);
                _channel = null;
            }
        }

        internal sealed class Channel
        {
            private readonly string _seenKey;
            private VisualElement _row;
            private PanelBadge _badge;
            private double _started;
            private double _shown;
            private double _dotsSince;
            private double _checked;
            private double _failed;
            private int _readyFrame;
            private bool _immediate;
            private bool _failure;
            private bool _withWord;
            private bool _remembered;

            internal int Pending { get; private set; }
            internal bool Visible { get; private set; }
            internal Label Word { get; private set; }
            private double FadeStart => Math.Min(_failed, _checked + (_withWord ? HoldWordCheck : HoldCheck));

            internal Channel(string seenKey)
            {
                _seenKey = seenKey;
                Reset();
            }

            internal void Reset()
            {
                Pending = 0;
                Visible = false;
                _immediate = _failure = _remembered = false;
                _checked = _failed = double.PositiveInfinity;
            }

            internal void Attach(VisualElement row, Label word, PanelBadge badge)
            {
                _row = row;
                row.style.display = DisplayStyle.None;
                Word = word;
                _badge = badge;
            }

            internal void Begin(double now, bool immediate)
            {
                if (Pending++ == 0)
                {
                    _started = now;
                    _dotsSince = now;
                    _failure = false;
                    _immediate = false;
                    _checked = _failed = double.PositiveInfinity;
                }
                _immediate |= immediate;
                if (_immediate && !Visible)
                {
                    Show(now);
                }
            }

            internal void End(bool done)
            {
                _failure |= !done;
                _readyFrame = Time.frameCount;
                Pending--;
                if (Pending == 0 && !Visible)
                {
                    _immediate = false;
                }
            }

            internal void Tick(double now)
            {
                if (Pending > 0 && !Visible && now - _started >= ShowDelay)
                {
                    Show(now);
                }
                if (!Visible)
                {
                    return;
                }
                Remember(now);
                if (Pending == 0 && Time.frameCount != _readyFrame)
                {
                    SetEnding(now);
                    Visible = Fade(now) < 1;
                }
            }

            internal void Draw(double now, float lower)
            {
                _row.style.display = Visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (!Visible)
                {
                    return;
                }
                var fade = Fade(now);
                var gone = _failure ? 0 : CornerMove * fade;
                _row.style.translate = new Translate(-gone, -gone);
                _row.style.top = lower;
                _row.style.opacity = Coming(now, IconDelay, IconFade) * (1 - fade);
                Word.style.display = _withWord ? DisplayStyle.Flex : DisplayStyle.None;
                var check = now >= _checked;
                _badge.Show(check ? MessageLevel.Info : null, BadgeSign.Well);
                if (check)
                {
                    var t = UiMotion.Reduced ? 1 : Progress(now - _checked, UiMotion.Middle);
                    _badge.style.scale = new Scale(Vector2.one * Mathf.LerpUnclamped(UiMotion.Small, 1, Back(t)));
                    _badge.style.opacity = UiMotion.Reduced ? 1 : Mathf.Min(1, t * 2);
                }
            }

            internal float Dots(double now)
            {
                if (!Visible || now >= _failed)
                {
                    return 0;
                }
                var fade = Progress(now - _checked - UiMotion.Middle, UiMotion.Short);
                return Coming(now, IconDelay, IconFade) * (1 - (UiMotion.Reduced && now >= _checked ? 1 : fade));
            }

            internal float Glow(double now) => Visible ? Coming(now, 0, UiMotion.Long) * (1 - Fade(now)) : 0;

            internal float WordWidth()
            {
                return Visible && _withWord && float.IsFinite(Word.layout.width) ? Word.layout.width : 0;
            }

            private void Show(double now)
            {
                Visible = true;
                _shown = _dotsSince = now;
                _withWord = Preferences.Store.GetInt(_seenKey, 0) == 0;
                _remembered = !_withWord;
            }

            private void Remember(double now)
            {
                if (!_remembered && Math.Min(now, FadeStart) - _shown >= SeeWord)
                {
                    _remembered = true;
                    Preferences.Store.SetInt(_seenKey, 1);
                    Preferences.Store.Save();
                }
            }

            private void SetEnding(double now)
            {
                if (_failure)
                {
                    _failed = Math.Min(now, _failed);
                }
                else if (now - _dotsSince >= LeastDots)
                {
                    _checked = Math.Min(now, _checked);
                }
            }

            private float Coming(double now, float delay, float duration) =>
                UiMotion.Reduced ? 1 : Progress(now - _shown - delay, duration);

            private float Fade(double now)
            {
                var start = FadeStart;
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
