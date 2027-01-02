using System;
using System.Collections.Generic;
using System.Linq;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Messages;
using SpaceJunkyard.Presentation.Yard.Checks;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Yard
{
    // The panels at both sides: what they leave for the ship, what their icons say, and the answers above them.
    internal sealed partial class ShipyardHud
    {
        private const string PartsPanel = "parts";
        private const string DesignPanel = "design";
        private const string MessagesPanel = "messages";
        private const string LaunchPanel = "launch-panel";
        private const string Toggle = "-toggle";
        private const string Remembered = "Yard.";
        private const string NoJoin = "yard.noJoin";
        private const string NoCopies = "yard.noCopies";
        private const string TapFirst = "yard.tapFirst";
        // A ship on the bench is about this many times as wide as it is high.
        private const float ShipShape = 1.6f;
        // One message has the height of an icon. With this much height there is room for two, and on a large screen for four.
        private const float RoomForTwo = 340;
        private const int Most = 4;
        // Between a button and its name.
        private const float NameGap = 8;
        // Between a panel and the name of something on it.
        private const float BesideGap = 10;
        // Why a button is grey.
        private static readonly Dictionary<string, string> Reasons = new()
        {
            ["sculpt"] = "yard.sculptSoon", [ResetButton] = "yard.nothingToReset", [UndoButton] = "yard.nothingToUndo",
            [RemoveButton] = "yard.chooseFirst", [JoinButton] = "yard.chooseFirst", [PartsCount.Chain] = "yard.chooseFirst"
        };

        private readonly VisualElement _leftSide;
        private readonly VisualElement _rightSide;
        private readonly YardPanel _parts;
        private readonly YardPanel _design;
        private readonly YardPanel _reasons;
        private readonly YardPanel _launching;
        private readonly YardPanel[] _panels;
        private readonly VisualElement _news;
        private readonly PanelBadge _reasonBadge;
        private readonly PanelBadge _launchBadge;
        private readonly ScreenToast _toast;
        private MessageLevel? _worst;
        private Rect _bench;
        private (int Layout, Rect Left, Rect Right) _benchFor = (-1, default, default);

        // What the panels leave free for a ship, in points and within the margins of the columns. At each side that is all beside the
        // column, or all beside its icons but above and below what is open there: whichever shows the ship larger. It is read every
        // frame, and worked out again only after something moved.
        internal Rect Bench
        {
            get
            {
                var (left, right) = (_leftSide.worldBound, _rightSide.worldBound);
                var key = (Layout, left, right);
                if (key != _benchFor)
                {
                    _benchFor = key;
                    var (from, to) = (left.xMin + PanelFrame.Icon, right.xMax - PanelFrame.Icon);
                    _bench = Larger(Between(from, to), Between(from, right.xMin));
                    _bench = Larger(_bench, Between(left.xMax, to));
                    _bench = Larger(_bench, Between(left.xMax, right.xMin));
                }
                return _bench;
            }
        }

        // Alike, the wider one stays, which comes first.
        private static Rect Larger(Rect best, Rect next)
        {
            return ShipIn(next) > ShipIn(best) + 0.5f ? next : best;
        }

        private static float ShipIn(Rect free)
        {
            return Mathf.Min(free.width / ShipShape, free.height);
        }

        private Rect Between(float from, float to)
        {
            // A row that only meets the bench at an edge leaves it whole.
            const float touch = 0.5f;
            var column = _leftSide.worldBound;
            var (top, bottom) = (column.yMin, column.yMax);
            foreach (var panel in _panels)
            {
                var taken = panel.Rest;
                if (taken.width <= 0 || taken.xMax <= from + touch || taken.xMin >= to - touch)
                {
                    continue;
                }
                if (taken.center.y < column.center.y)
                {
                    top = Mathf.Max(top, taken.yMax);
                }
                else
                {
                    bottom = Mathf.Min(bottom, taken.yMin);
                }
            }
            return Rect.MinMaxRect(from, top, to, bottom);
        }

        private YardPanel AddPanel(string name, string key, bool iconIfNarrow = false)
        {
            var icon = _root.Q<Button>(key + Toggle);
            NameOnRequest(icon);
            var toggle = new IconToggle(_root.Q(name), Remembered + key, PanelSize.Open, iconIfNarrow: iconIfNarrow) { Ignores = () => OnlyNamed(icon) };
            var panel = new YardPanel(_root.Q(name), toggle);
            panel.Changed += () => Layout++;
            return panel;
        }

        private void FoldParts()
        {
            if (!_parts.IsOpen)
            {
                CloseChoices();
                if (_told != null && _tray.Contains(_told))
                {
                    HideNames();
                }
            }
        }

        private void FoldDesign()
        {
            if (!_design.IsOpen)
            {
                _designs.Close();
                CloseName();
            }
        }

        // What is grey says why. On its way out, or under a screen that is locked, a button has nothing to say.
        internal void ExplainLocked(VisualElement control)
        {
            if (!Reasons.TryGetValue(control.name, out var reason) || !control.parent.enabledInHierarchy)
            {
                return;
            }
            Say(MessageLevel.Info, control.name switch
            {
                JoinButton when _chosen => NoJoin,
                PartsCount.Chain when _alone => NoCopies,
                PartsCount.Chain when _chosen => TapFirst,
                _ => reason
            });
            GameSound.Act(GameSound.Book?.Refuse);
        }

        // What came of a press. It leaves by itself, and the next one takes its place.
        internal void Notify(string key, MessageLevel level)
        {
            Say(level, key);
            if (level != MessageLevel.Info)
            {
                GameSound.Act(GameSound.Book?.Refuse);
            }
        }

        internal void DeliverStorageNotice() => _toast.DeliverDesignFailure();

        private void OldGameChanged()
        {
            ShowMessages();
            if (GameStore.OldGameFailed)
            {
                ShowReasons();
            }
        }

        private void Say(MessageLevel level, string key)
        {
            var words = _text.Get(key);
            if (!_toast.Refresh(level, words))
            {
                _toast.Hide();
                _toast.Say(level, words);
            }
        }

        // The row of the messages, whether there are any or not, up to their icon.
        private Rect? LastSeat()
        {
            var row = _root.Q("launch-place");
            var (box, gap) = (row.worldBound, row.resolvedStyle.marginTop);
            return new Rect(box.x, box.y - gap - PanelFrame.Icon, box.width - PanelFrame.Icon - gap, PanelFrame.Icon);
        }

        // Launch was refused. The reasons are there from now on, also if the player had put them away.
        internal void ShowReasons()
        {
            _reasons.Icon.Open();
            _messages.ShowFirst();
        }

        private void ShowMessages()
        {
            var messages = _shown is { } verdict ? verdict.Problems(_text, _catalog, _aboard != null, _askBalance) : new List<YardMessage>();
            if (GameStore.OldGameFailed)
            {
                messages.Insert(0, new YardMessage(MessageLevel.Error, _text.Get(GameStore.OldGameFailedKey)));
            }
            if (messages.Count == 0 && _aboard != null && _shown is { Changed: false })
            {
                // A ship as it came for a refit has nothing to check.
                messages.Add(new YardMessage(MessageLevel.Info, _text.Get("yard.refitHint")));
            }
            _messages.Show(messages);
            _worst = messages.Count == 0 ? null
                : messages.Exists(message => message.Level == MessageLevel.Error) ? MessageLevel.Error
                : messages.Exists(message => message.Level == MessageLevel.Warning) ? MessageLevel.Warning : MessageLevel.Info;
            _count = messages.Count;
            _reasons.Icon.Value = $"{_count}";
            ArrangeMessages();
            ShowBadges();
        }

        // There only while there is something to say, and as high as its lines, as far as the screen lets them.
        private void ArrangeMessages()
        {
            var most = !_yard.ClassListContains("compact") ? Most : _yard.layout.height > RoomForTwo ? 2 : 1;
            _news.style.display = _count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _news.style.height = PanelFrame.Icon * (_reasons.IsOpen ? Mathf.Clamp(_count, 1, most) : 1);
        }

        // An open panel shows it all by itself. Reasons out of sight have a badge on their icon, and a design without any on the rocket.
        private void ShowBadges()
        {
            _reasonBadge.Show(_reasons.IsOpen ? null : _worst);
            var state = _shown?.Inspection.State;
            var waits = state == LaunchState.Checking;
            _launchBadge.Show(!_launching.IsOpen && (waits || state == LaunchState.Ready) ? MessageLevel.Info : null, BadgeSign.Well);
            _launchBadge.EnableInClassList("waits", waits);
            _checking.Waiting = waits;
            _folded.Waiting = waits && !_launching.IsOpen;
        }
    }
}
