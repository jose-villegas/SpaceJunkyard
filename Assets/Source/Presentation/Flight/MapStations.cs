using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Localization;
using SpaceJunkyard.Presentation.App;
using SpaceJunkyard.Presentation.UI.Controls;
using SpaceJunkyard.Presentation.UI.Skin;
using SpaceJunkyard.World.Garbage;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace SpaceJunkyard.Presentation.Flight
{
    // The stations around the ship's body in the order they lie there, only to read. A tap opens the details of one, and Back returns to
    // the same place in the list. Both the station and the place are kept between games.
    internal sealed class MapStations : IDisposable
    {
        internal const string OpenedPreference = "SpaceJunkyard.Panel.Map.station";
        // In rows from the top, so it holds in every size.
        internal const string PlacePreference = "SpaceJunkyard.Panel.Map.row";
        // As in the sheet.
        private const float RowHeight = 44;

        private readonly IStationListSource _source;
        private readonly PlaceRows _places = new();
        private readonly List<MapStationRow> _rows = new();
        private readonly VisualElement _panel = new();
        private readonly ScrollView _list = new() { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        private readonly Label _none = new() { pickingMode = PickingMode.Ignore };
        private readonly MapStationDetails _details;
        private readonly ListTouch _touch;
        private readonly IVisualElementScheduledItem _updates;
        private string _opened;
        private float _top;
        // The station at the top, to find it again when one before it goes.
        private Entity _first;
        private bool _restoring;

        internal bool Shown { get; private set; }
        internal bool Inspects => _opened.Length > 0;
        internal Button Back => _details.Back;

        internal MapStations(VisualElement host, IStationListSource source)
        {
            _source = source;
            _opened = Preferences.Store.GetString(OpenedPreference, "");
            _top = Mathf.Max(0, Preferences.Store.GetFloat(PlacePreference, 0));
            _panel.AddToClassList("station-list");
            _panel.AddToClassList("map-stations");
            host.Add(_panel);
            _list.AddToClassList("map-station-rows");
            _list.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            _panel.Add(_list);
            _touch = new ListTouch(_list, () => _list.contentContainer.layout.height > _list.contentViewport.layout.height + 0.5f);
            _none.AddToClassList("map-no-stations");
            _panel.Add(_none);
            _details = new MapStationDetails(_panel, GoBack);
            _list.verticalScroller.valueChanged += Follow;
            _list.contentContainer.RegisterCallback<GeometryChangedEvent>(Restore);
            _list.contentViewport.RegisterCallback<GeometryChangedEvent>(Restore);
            _panel.RegisterCallback<NavigationCancelEvent>(Cancel);
            _updates = _panel.schedule.Execute(Refresh).Every(StationList.Milliseconds);
            _updates.Pause();
            Set(_panel, false);
        }

        public void Dispose()
        {
            Keep();
            _updates.Pause();
            _list.verticalScroller.valueChanged -= Follow;
            _list.contentContainer.UnregisterCallback<GeometryChangedEvent>(Restore);
            _list.contentViewport.UnregisterCallback<GeometryChangedEvent>(Restore);
            _panel.UnregisterCallback<NavigationCancelEvent>(Cancel);
            _touch.Dispose();
            _details.Dispose();
            _panel.RemoveFromHierarchy();
        }

        internal void Translate(ILocalizer text)
        {
            _none.text = text.Get("hud.noStations");
            _details.Translate(text);
            Refresh();
        }

        internal void Show(bool shown)
        {
            if (Shown == shown)
            {
                return;
            }
            Shown = shown;
            Set(_panel, shown);
            if (shown)
            {
                Refresh();
                _updates.Resume();
            }
            else
            {
                _updates.Pause();
                Keep();
            }
        }

        internal void Refresh()
        {
            if (!Shown || _none.text.Length == 0)
            {
                return;
            }
            using (var offers = _source.Offers(OrderAction.None))
            {
                _places.Open(OrderAction.None, offers.AsArray(), _source.Fuel.Capacity, PlaceSort.Ring);
            }
            FollowFirst();
            while (_rows.Count < _places.Rows.Count)
            {
                AddRow();
            }
            var open = -1;
            for (var i = 0; i < _rows.Count; i++)
            {
                var used = i < _places.Rows.Count;
                Set(_rows[i], used);
                if (used)
                {
                    var row = _places.Rows[i];
                    _rows[i].Show(row, _source.NameOf(row.Station), i % 2 == 0);
                    open = Inspects && _source.KeyOf(row.Station) == _opened ? i : open;
                }
            }
            if (open >= 0)
            {
                _details.Show(_places.Rows[open], _source.NameOf(_places.Rows[open].Station));
            }
            else if (_places.Rows.Count > 0)
            {
                // The one that was open is gone.
                _opened = "";
            }
            Set(_details.Panel, open >= 0);
            Set(_list, open < 0 && _places.Rows.Count > 0);
            Set(_none, _places.Rows.Count == 0);
        }

        internal void GoBack()
        {
            var station = _opened;
            Inspect("");
            var row = _rows.FirstOrDefault(each => _source.KeyOf(each.Station) == station);
            // The keys go on from where they were, and the list stays as it was even if that row is cut.
            Later(() =>
            {
                if (row != null)
                {
                    _touch.FocusInPlace(row);
                }
                Restore();
            });
        }

        private void AddRow()
        {
            var row = new MapStationRow();
            _rows.Add(row);
            _list.Add(row);
            ClayFaces.Dress(row);
            _touch.Watch(row);
            row.clicked += () =>
            {
                // A tap that only stops the list opens nothing.
                if (_touch.Meant)
                {
                    Inspect(_source.KeyOf(row.Station));
                    Later(Back.Focus);
                }
            };
        }

        private void Inspect(string station)
        {
            _opened = station;
            Refresh();
            Keep();
        }

        private void Cancel(NavigationCancelEvent evt)
        {
            if (Inspects)
            {
                evt.StopPropagation();
                GoBack();
            }
        }

        // Once the panel has laid out what just came.
        private void Later(Action act)
        {
            _panel.schedule.Execute(() =>
            {
                if (Shown && _panel.panel != null)
                {
                    act();
                }
            });
        }

        private void Follow(float offset)
        {
            // While it is hidden or grows the list has no place of its own.
            if (!_restoring && _list.contentViewport.layout.height > 0)
            {
                _top = offset / RowHeight;
                _first = At(_top);
            }
        }

        // The rows before the top one may have become fewer or more. If the top one is gone, the next has its place.
        private void FollowFirst()
        {
            var place = _places.Find(_first);
            if (_first != Entity.Null && place >= 0 && place != (int)_top)
            {
                _top += place - (int)_top;
                Restore();
            }
            _first = At(_top);
        }

        private Entity At(float top)
        {
            return top < _places.Rows.Count ? _places.Rows[(int)top].Station : Entity.Null;
        }

        private void Restore(GeometryChangedEvent evt)
        {
            Restore();
        }

        private void Restore()
        {
            if (!(_list.contentViewport.layout.height > 0))
            {
                return;
            }
            _restoring = true;
            _list.scrollOffset = new Vector2(0, _top * RowHeight);
            _restoring = false;
        }

        private void Keep()
        {
            Preferences.Store.SetString(OpenedPreference, _opened);
            Preferences.Store.SetFloat(PlacePreference, _top);
            Preferences.Store.Save();
        }

        private static void Set(VisualElement part, bool shown)
        {
            part.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
