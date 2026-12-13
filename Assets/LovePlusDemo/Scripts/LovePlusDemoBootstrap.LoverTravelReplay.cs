using System;
using System.Collections;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private DateTime travelReplayDate;
        private int travelReplaySelectedIndex = -1;
        private float travelReplayScrollPosition = 1f;
        private bool IsTravelGalleryPlaying => loverTravelSession?.IsGalleryReplay == true;

        private bool HasTravelReplayOnDate(DateTime date)
        {
            var girl = persistentSession.Progression.LoverMode.GirlId;
            return girl >= 0 && persistentSession.StoryMode.LoverTravel?.ReplayEventsOnDate(girl, date).Any() == true;
        }

        private void ShowTravelReplayList(DateTime date, int initialSelected = -1, float initialScroll = 1f)
        {
            HideScenarioDialogue();
            HideLoverCalendar();
            loverCalendarRoot = CreateLoverRoomPage("Travel Replay", "旅行回忆");
            var page = loverCalendarRoot;
            var archive = persistentSession.StoryMode.LoverTravel;
            var girl = persistentSession.Progression.LoverMode.GirlId;
            var entries = archive.ReplayEventsOnDate(girl, date)
                .OrderBy(entry => entry.Clock).ThenBy(entry => entry.Slot).ThenBy(entry => entry.Event).ToArray();
            var textCatalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            var titles = new string[entries.Length];
            for (var i = 0; i < entries.Length; i++)
            {
                var record = archive.Record(girl, entries[i].Slot);
                var resolved = textCatalog != null
                    ? LovePlusTravelGallery.EventTitle(girl, record, entries[i].Event, textCatalog)
                    : null;
                titles[i] = string.IsNullOrWhiteSpace(resolved) ? $"片段 {i + 1}" : resolved;
            }
            bool Current() => loverCalendarRoot == page && page != null && page.activeInHierarchy;
            LovePlusStandaloneGalleryEntryList.Create((RectTransform)page.transform, uiFont, entries.Length,
                index => titles[index],
                index => entries[index].Clock.ToString("HH:mm"),
                (selected, scrollPos) =>
                {
                    if (!Current()) return;
                    var chosen = entries[selected];
                    StartTravelReplay(date, selected, scrollPos, chosen.Slot, chosen.Event);
                },
                Current, PlayUiSoundEffect,
                subtitle: date.ToString("yyyy 年 M 月 d 日"),
                initialSelected: initialSelected,
                initialScroll: initialScroll);
            var back = LovePlusMyroomBackButton.Create(page.transform, uiFont, () =>
            {
                if (!Current()) return;
                PlayUiSoundEffect(0x0100031bu);
                ShowLoverDiary(date);
            });
            BindRoomSubmenuPressSound(back);
        }

        private void StartTravelReplay(DateTime viewedDate, int selectedIndex, float scrollPos, int slot, int archivedEvent)
        {
            if (loverTravelSession != null) return;
            travelReplayDate = viewedDate;
            travelReplaySelectedIndex = selectedIndex;
            travelReplayScrollPosition = scrollPos;
            try
            {
                if (!persistentSession.CanSave || persistentSession.HasScheduledEventCheckpoint || !EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("Travel replay is unavailable while another event is active.");
                var replay = LovePlusLoverTravelSession.CreateReplay(persistentSession.ScenarioState,
                    persistentSession.Progression, persistentSession.StoryMode, slot, archivedEvent);
                LaunchTravelReplay(replay);
            }
            catch (Exception error)
            {
                if (loverTravelSession != null) ReturnFromTravelReplay("这段旅行回放暂时无法播放。");
                else ShowLoverDiaryNotice("这段旅行回放暂时无法播放。");
                Debug.LogWarning("LOVEPLUS_TRAVEL_REPLAY_START: " + error);
            }
        }

        private void PlayTravelGalleryEntry(int girl, int slot, int archivedEvent)
        {
            if (loverTravelSession != null) return;
            try
            {
                if (!EnsureScriptBankCatalogLoaded()) throw new InvalidOperationException("Travel script content is unavailable.");
                var archive = saveStore.LoadTravelGallery().Archive;
                var replay = LovePlusLoverTravelSession.CreateGalleryReplay(persistentSession.ScenarioState,
                    persistentSession.Progression, persistentSession.StoryMode, archive, girl, slot, archivedEvent);
                LaunchTravelReplay(replay);
                Debug.Log($"LOVEPLUS_TRAVEL_GALLERY_PLAY: girl={girl}, slot={slot}, event={archivedEvent}, token=0x{replay.ReplayToken:x16}");
            }
            catch (Exception error)
            {
                RestoreEventGalleryBackdrop();
                eventGalleryUi.ResumeTravelListAfterPlayback("这段旅行回忆暂时无法播放。");
                Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_START_FAILED: " + error);
            }
        }

        private void LaunchTravelReplay(LovePlusLoverTravelSession replay)
        {
            loverTravelSession = replay;
            loverTravelToken = replay.ReplayToken;
            loverTravelScriptClock = replay.ReplayClock;
            SetPrimaryPanelsInactive();
            if (replay.IsOvernightReplay)
            {
                PlayArchivedTravelOvernight(replay);
                return;
            }
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, loverTravelToken);
            var scene = new LovePlusDemoSceneDefinition("lover-travel-replay", "lover-travel-replay", route.Entry.sceneId,
                route.ScenarioObject.index, route.Entry.script + ".scenario.json.gz", "旅行回放", "旅行",
                presentsChoice: false, startsWithCharacter: false, includedInStoryRoute: false,
                visibleInSceneSelect: false, openingCharacter: -1);
            StartScene(scene, DemoPlayMode.LoverTravel, (int)(loverTravelToken & 0xffff), "lover-travel-replay", route);
        }

        private void PlayArchivedTravelOvernight(LovePlusLoverTravelSession session)
        {
            backgroundPresentation.SetBackgroundVisible(false);
            characterRoot.SetActive(false);
            var root = CreateRectObject("Travel Overnight Playback", canvas.transform);
            Stretch((RectTransform)root.transform);
            if (eventGallerySkipButton != null && eventGallerySkipButton.transform.parent != null)
                root.transform.SetSiblingIndex(eventGallerySkipButton.transform.parent.GetSiblingIndex());
            var playback = root.AddComponent<LovePlusTravelOvernightPlayback>();
            travelOvernight = playback;
            playback.Play(this, session, () => session.ReplayClock,
                token => LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, token),
                scenarioPresentation.VoiceResolver, audioPresentation.Document, gameSettings, dialogueTextResolver, null,
                () => { if (ReferenceEquals(loverTravelSession, session)) ReturnFromTravelReplay(); },
                error => { if (ReferenceEquals(loverTravelSession, session)) AbortTravel(error); });
        }

        private IEnumerator ResumeTravelReplayChoice(ScenarioAsyncTicket ticket, ScenarioRuntime runtime,
            LovePlusLoverTravelSession owner)
        {
            yield return null;
            while (ReferenceEquals(owner, loverTravelSession) && ReferenceEquals(runtime, scenarioDriver?.Runtime) &&
                ReferenceEquals(ticket, runtime.PendingTicket))
            {
                try
                {
                    if (owner.TryReadReplayChoice(ticket, out var result))
                    {
                        scenarioDriver.ResumePending(result);
                        yield break;
                    }
                }
                catch (Exception error) { AbortTravel(error.ToString()); yield break; }
                yield return null;
            }
        }

        private void ReturnFromTravelReplay(string notice = null)
        {
            if (IsTravelGalleryPlaying)
            {
                if (eventGallerySkipInProgress) return;
                RestoreEventGalleryBackdrop();
                eventGalleryUi.ResumeTravelListAfterPlayback(notice);
                RefreshScenarioDebugPanel();
                return;
            }
            StopOriginalScenario();
            ShowTravelReplayList(travelReplayDate, travelReplaySelectedIndex, travelReplayScrollPosition);
            if (notice != null) ShowLoverDiaryNotice(notice);
        }
    }
}
