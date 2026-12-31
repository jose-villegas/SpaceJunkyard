using System;
using Shared.Localization;
using SpaceJunkyard.Presentation.UI.Controls;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The panel below the clock: the orbit of the ship in view on one page, the stations around its body on the other. The switch
    // between them stands beside the icon at the top and never moves. The panel is as high as its page.
    internal sealed class MapFrame : IDisposable
    {
        internal const string Preference = "SpaceJunkyard.Panel.Map.page";
        // On the narrowest screen the list goes on beside the folded fleet, which then keeps its corner.
        internal const string BesideFleet = "beside-fleet";
        private const int Orbit = 0;
        private const int Places = 1;

        private readonly VisualElement _panel;
        private readonly VisualElement _orbit;
        private readonly PanelFrame _frame;
        private readonly VisualElement _switch;
        private readonly Button[] _entries;
        private int _page;

        internal MapStations Stations { get; }
        // Whether the player can see it now.
        internal bool OrbitShown => _frame.Size == PanelSize.Open && _frame.Page == Orbit;
        internal bool Aside => _frame.Page == Places;

        // From one page to the other, open or folded.
        internal event Action Turned;

        internal MapFrame(VisualElement panel, IconToggle toggle, IStationListSource source)
        {
            _panel = panel;
            _frame = new PanelFrame(panel, toggle, Preference, Orbit);
            _orbit = panel.Q("orbit-page");
            _frame.Body.Add(_orbit);
            Stations = new MapStations(_frame.Body, source);
            _entries = _frame.AddSwitch(out _switch, "map-to-orbit", "map-to-stations");
            _page = _frame.Page;
            _frame.Changed += Show;
            Show();
        }

        public void Dispose()
        {
            _frame.Changed -= Show;
            Stations.Dispose();
            // It came with the panel.
            _panel.Insert(0, _orbit);
            _frame.Dispose();
        }

        internal void Translate(ILocalizer text)
        {
            _entries[Orbit].tooltip = text.Get("hud.orbit");
            _entries[Places].tooltip = text.Get("hud.stations");
            Stations.Translate(text);
        }

        // Another ship was chosen, and its orbit is what the player wants to see.
        internal void ShowOrbit()
        {
            _frame.Turn(Orbit);
        }

        private void Show()
        {
            var open = _frame.Size == PanelSize.Open;
            Set(_switch, open);
            Set(_orbit, OrbitShown);
            Stations.Show(open && Aside);
            _panel.EnableInClassList(BesideFleet, open && Aside && _frame.Area.x > 0 && _frame.Area.x < SafeArea.NarrowWidth);
            if (_page != _frame.Page)
            {
                _page = _frame.Page;
                Turned?.Invoke();
            }
        }

        private static void Set(VisualElement part, bool shown)
        {
            part.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
