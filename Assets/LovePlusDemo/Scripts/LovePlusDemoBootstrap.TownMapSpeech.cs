using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly List<TownMapMarker> townMapSpeechMarkers = new List<TownMapMarker>();
        private IReadOnlyList<LovePlusTownMapNpc.Message> townMapMessages = Array.Empty<LovePlusTownMapNpc.Message>();
        private int townMapMessageCursor;
        private LovePlusTownMapSpeechUi townMapSpeechUi;
        private int townMapAnnouncementCursor;
        private bool townMapNextAnnouncement;

        private void LoadTownMapSpeech(DateTime date)
        {
            var lover = persistentSession.Progression.LoverMode;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                persistentSession.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate, lover.GirlId);
            bool? Query(int id)
            {
                return calendar.TryIsDay(date, id, out var value) ? value : (bool?)null;
            }
            bool? Holiday()
            {
                var queries = new[] { 115, 121, 127, 111 }.Select(Query).ToArray();
                return queries.Any(value => value == true) ? true : queries.All(value => value.HasValue) ? false : (bool?)null;
            }
            if (!LovePlusLoverWeatherResolver.TryResolve(date, calendar.ForcedSunny(date), out var weather, out var wind))
            {
                Debug.LogWarning("地图日期的天气数据尚不可用。");
                townMapView.CreateRegionalWeather(date, 0, 0);
                return;
            }
            townMapView.CreateRegionalWeather(date, (int)weather.Weather, (int)wind);
            townMapMessages = LovePlusTownMapNpc.Select(date, townMapSelectedArea, (int)weather.Weather, Query, Holiday,
                loverOutingPicker?.State ?? persistentSession.ScenarioState).Where(message => message.Bank != 0).ToArray();
            townMapMessageCursor = 0;
            RefreshTownMapSpeech();

        }
        private void ClearTownMapSpeech()
        {
            if (townMapSpeechUi != null) { townMapSpeechUi.Dispose(); townMapSpeechUi = null; }
            townMapSpeechMarkers.Clear(); townMapMessages = Array.Empty<LovePlusTownMapNpc.Message>();
        }
        private void RefreshTownMapSpeech()
        {
            if (townMapSpeechUi != null) { townMapSpeechUi.Dispose(); townMapSpeechUi = null; }
            foreach (var marker in townMapSpeechMarkers)
                if (marker.Rect != null) { marker.Rect.gameObject.SetActive(false); Destroy(marker.Rect.gameObject); }
            townMapSpeechMarkers.Clear();
            if (townMapPresentation == null || townMapSelectedArea < 0 || townMapFilter == 2 || townMapMessages.Count == 0)
            { RefreshTownMapMarkerPositions(); return; }
            var map = townMapLayout.maps.Single(value => value.number == townMapSelectedArea + 1);
            var positions = map.groups.Where(group => group.kind == 5).SelectMany(group => group.positions).ToArray();
            var count = Math.Min(positions.Length, townMapFilter == 3 ? 1 : 4);
            var primary = townMapMessages.Where(message => !message.IsLocalAnnouncement).ToArray();
            var announcements = townMapMessages.Where(message => message.IsLocalAnnouncement).ToArray();
            var speechRandom = new ScenarioGameState();
            speechRandom.BindRandomStream(ScenarioRandomStream.FromLocalClock(storyModeSession.LoverCurrentDay?.ObservedAt ?? DateTime.Now));
            townMapAnnouncementCursor = 0; townMapNextAnnouncement = false;
            townMapSpeechUi = loverTownMapRoot.AddComponent<LovePlusTownMapSpeechUi>();
            townMapSpeechUi.Configure(townMapFilter == 3);
            for (var index = 0; index < count; index++)
            {
                var button = AddTransparentButton("Town Map NPC " + index, townMapPresentation.transform, Vector2.zero, new Vector2(24, 28));
                // A fixed place label takes precedence where an NPC bubble overlaps it.
                button.transform.SetAsFirstSibling();
                townMapView?.EnsureWeatherForegroundOrder();
                var gesture = button.gameObject.AddComponent<LovePlusTownMapTouchRelay>(); gesture.Presentation = townMapPresentation;
                var marker = CreateTownMapMarker(button, positions[index]);
                townMapSpeechMarkers.Add(marker);
                var visual = townMapSpeechUi.Add(button.transform, uiFont, index, () =>
                {
                    //590fbc starts at a private random slot and scans for an unoccupied NPC anchor.
                    var position = (int)speechRandom.NextRandom((uint)positions.Length);
                    for (var scan = 0; scan < positions.Length; scan++)
                    {
                        var candidate = positions[(position + scan) % positions.Length];
                        if (townMapSpeechMarkers.Any(other => other != marker && other.Visible && ReferenceEquals(other.Position, candidate))) continue;
                        marker.Position = candidate; break;
                    }
                    var announcement = announcements.Length > 0 && (primary.Length == 0 || townMapNextAnnouncement);
                    var message = announcement ? announcements[townMapAnnouncementCursor++ % announcements.Length]
                        : primary[townMapMessageCursor++ % primary.Length];
                    townMapNextAnnouncement = !announcement;
                    return new LovePlusTownMapSpeechUi.Content
                    {
                        Name = loverTownMapText.Resolve(0xb100, 0x41),
                        Text = loverTownMapText.Resolve((ushort)message.Bank, message.Index), Announcement = announcement
                    };
                }, visible => { marker.Visible = visible; RefreshTownMapMarkerPositions(); });
                visual.Focused = () =>
                {
                    if (loverOutingPicker != null)
                        townMapSelection = null;
                    townMapView.Highlight(button);
                    townMapPresentation.Focus(marker.Position);
                };
                button.onClick.AddListener(() =>
                {
                    if (townMapPresentation == null || !townMapPresentation.CanActivate) return;
                    townMapSpeechUi.Expand(visual);
                });
            }
            RefreshTownMapMarkerPositions();
        }
        private void RefreshTownMapSpeechPositions() => RefreshTownMapMarkerPositions();
    }
}
