using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Shared.Localization;
using SpaceJunkyard.Presentation;
using SpaceJunkyard.World.Garbage;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Tests
{
    // The pages of the map and its stations, with a stand-in for the flight.
    public class MapFrameTests
    {
        private BarePanel _panel;
        private VisualElement _host;
        private Button _icon;
        private IconToggle _toggle;
        private MapFrame _frame;
        private StationsAround _around;
        private CultureInfo _culture;
        private Localizer _text;

        [SetUp]
        public void Open()
        {
            _text = new Localizer(LanguageSet.Load(Resources.Load<LocalizationSettings>("GameLanguages")));
            _culture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            foreach (var key in new[] { MapFrame.Preference, MapStations.OpenedPreference, MapStations.PlacePreference, "SpaceJunkyard.Panel.MapTest.usual" })
            {
                Preferences.Store.Delete(key);
            }
            _around = new StationsAround().Add(StationRoles.Refuels).Add(StationRoles.Buys | StationRoles.Refits)
                .Add(StationRoles.None).Add(StationRoles.None, 120);
            _panel = new BarePanel();
            (_host, _icon) = _panel.AddFold();
            _host.Insert(0, new VisualElement { name = "orbit-page" });
            Build();
        }

        [TearDown]
        public void Close()
        {
            Leave();
            _panel.Dispose();
            _text.Dispose();
            CultureInfo.CurrentCulture = _culture;
        }

        [Test]
        public void TheIconFoldsEitherPageAndBringsItBack()
        {
            Assert.IsTrue(_frame.OrbitShown);
            SpaceJunkyardTests.Submit(Entry("map-to-stations"));
            Assert.IsTrue(_frame.Stations.Shown && !_frame.OrbitShown);
            SpaceJunkyardTests.Submit(_icon);
            Assert.IsFalse(_frame.Stations.Shown || _frame.OrbitShown);
            Assert.AreEqual(DisplayStyle.None, Entry("map-to-stations").parent.style.display.value);
            SpaceJunkyardTests.Submit(_icon);
            Assert.IsTrue(_frame.Stations.Shown);
        }

        [Test]
        public void EachRowSaysWhatItsStationAsksPaysOrHas()
        {
            SpaceJunkyardTests.Submit(Entry("map-to-stations"));
            Assert.AreEqual(new[] { "S1 $0.90 / 1%", "S2 +$10", "S3 20", "S4 20 2:00" }, Rows().Select(Say), "In the order of the ring");
            Assert.AreEqual(new[] { true, false, true, false }, Rows().Select(row => row.ClassListContains("well")));
        }

        [Test]
        public void ATapOpensTheDetailsAndTheyLastUntilBack()
        {
            SpaceJunkyardTests.Submit(Entry("map-to-stations"));
            SpaceJunkyardTests.Submit(Rows()[3]);
            Assert.AreEqual("S4", Title());
            Assert.AreEqual(new[] { "20", "2:00" }, Readings());
            // Another ship brings back its orbit, and only the page changes. The next game finds it all.
            _frame.ShowOrbit();
            Leave();
            Build();
            Assert.IsTrue(_frame.OrbitShown);
            SpaceJunkyardTests.Submit(Entry("map-to-stations"));
            Assert.AreEqual("S4", Title());
            SpaceJunkyardTests.Submit(_frame.Stations.Back);
            Assert.IsFalse(_frame.Stations.Inspects);
            Assert.AreEqual(4, Rows().Count);
        }

        [Test]
        public void AStationThatIsGoneGivesBackTheListAndAnEmptyOneSaysSo()
        {
            SpaceJunkyardTests.Submit(Entry("map-to-stations"));
            SpaceJunkyardTests.Submit(Rows()[1]);
            _around.Places.RemoveAt(1);
            _frame.Stations.Refresh();
            Assert.IsFalse(_frame.Stations.Inspects);
            Assert.AreEqual(3, Rows().Count);
            _around.Places.Clear();
            _frame.Stations.Refresh();
            Assert.IsEmpty(Rows());
            Assert.AreEqual(DisplayStyle.Flex, _host.Q(className: "map-no-stations").style.display.value);
        }

        private void Build()
        {
            _toggle = new IconToggle(_host, "MapTest", PanelSize.Open);
            _frame = new MapFrame(_host, _toggle, _around);
            _frame.Translate(_text);
        }

        private void Leave()
        {
            _frame.Dispose();
            _toggle.Dispose();
        }

        private Button Entry(string name)
        {
            return _host.Q<Button>(className: name);
        }

        private List<MapStationRow> Rows()
        {
            return _host.Query<MapStationRow>().Where(row => row.style.display.value != DisplayStyle.None).ToList();
        }

        private string Title()
        {
            return _host.Q(className: "map-place").Q<Label>(className: "head-title").text;
        }

        private IEnumerable<string> Readings()
        {
            return _host.Q(className: "map-place").Query(className: "reading").Where(row => row.style.display.value != DisplayStyle.None).ToList()
                .Select(row => row.Q<Label>(className: "reading-value").text);
        }

        private static string Say(MapStationRow row)
        {
            var words = row.Query<StationFigure>().ToList().Select(figure => figure.Words).Prepend(row.Q<Label>(className: "station-name").text);
            return string.Join(" ", words.Where(word => word.Length > 0));
        }
    }
}
