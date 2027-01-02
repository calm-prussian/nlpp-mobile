using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverMailRoot;
        private int loverMailPage;
        private const int LoverMailPageSize = 4;
        private float nextLoverMailPoll;
        private ScenarioGameState loverMailBoundState;
        private LovePlusFriendMailNativeCatalog loverMailNativeCatalog;
        private System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry> loverMailPhotoAttachmentCache;
        private readonly System.Collections.Generic.HashSet<string> pendingPhotoMailCaptureIds =
            new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        private System.Threading.Tasks.Task activePhotoMailCaptureQueue = System.Threading.Tasks.Task.CompletedTask;
        private const int PhotoMailPixelSize = 200;
        private const int PhotoMailStudioLayer = 31;

        private void BindLoverMailState()
        {
            var current = persistentSession?.ScenarioState;
            if (ReferenceEquals(current, loverMailBoundState)) return;
            loverMailBoundState = current;
            nextLoverMailPoll = 0;
        }

        private bool IsLoverResultMailPollAllowed()
        {
            if (skipSession != null || applicationPaused || profilePreviewOnly || startupSequence?.IsLoading == true)
                return false;
            if (IsMyroomDebugTest || dateTravelDebugOriginal != null ||
                travelDreamDebugOriginal != null || voiceBlowDebugOriginal != null)
                return false;
            if (persistentSession?.Progression?.LoverMode?.IsActive != true || persistentSession.ScenarioState == null)
                return false;
            if (!loverHomeNativeActionsAvailable || persistentSession.HasScheduledEventCheckpoint ||
                !string.IsNullOrEmpty(persistentSession.Progression.ActiveEventId) ||
                LovePlusFriendTimeFlags.IsClockFrozen(persistentSession.ScenarioState))
                return false;
            if (scenarioSessionActive || IsScenarioRuntimeActive() ||
                roomMenuTransition.IsPlaying || roomSleepTransition?.IsRunning == true ||
                LoverScheduleTransitionActive || cachedCanvasTransition?.IsRunning == true)
                return false;
            if (loverSaveDialog?.IsVisible == true || endingSaveDialog?.IsVisible == true ||
                settingsOverlay?.IsVisible == true || IsHomeGuideVisible ||
                questRewardOverlay?.activeInHierarchy == true ||
                loverPasswordNoticeRoot?.activeInHierarchy == true ||
                storyFailureOverlay?.activeInHierarchy == true ||
                loverAllowanceNotice?.IsVisible == true ||
                friendProgressPanel?.IsVisible == true || debugClockDialog?.IsVisible == true)
                return false;
            if (IsLoverIncomingTelephoneRinging || loverIncomingTelephoneTransaction != null ||
                loverTelephoneTransaction != null || loverInvitationTransaction != null ||
                loverCancellationTransaction != null || loverDateSession != null || callingDateSession != null ||
                loverTravelSession != null || loverTravelTransitioning ||
                lplusHomeSession != null || lplusEntering)
                return false;

            // 0x00288120 MailHost::Update ticks both on idle Lover Home and inside Mail UI (task 0x42).
            var isHomeVisible = loverHomeRoot != null && loverHomeRoot.activeInHierarchy &&
                storyModeSession?.StoryMode.Phase == LovePlusStoryModePhase.LoverHome;
            var isNativeMailVisible = loverNativeMailRoot != null && loverNativeMailRoot.activeInHierarchy &&
                loverNativeMailUi?.HasConfirmation != true;
            return isHomeVisible || isNativeMailVisible;
        }

        private int DeliverLoverResultMail(DateTime now)
        {
            if (skipSession != null || !loverHomeNativeActionsAvailable ||
                persistentSession?.Progression?.LoverMode?.IsActive != true ||
                persistentSession.ScenarioState == null ||
                persistentSession.HasScheduledEventCheckpoint ||
                LovePlusFriendTimeFlags.IsClockFrozen(persistentSession.ScenarioState))
                return 0;
            try
            {
                return PollLoverResultMail(now);
            }
            catch (Exception exception)
            {
                nextLoverMailPoll = Time.unscaledTime + 60;
                Debug.LogWarning("LOVEPLUS_LOVER_MAIL_POLL_PENDING: " + exception);
                return 0;
            }
        }

        private void UpdateLoverResultMail()
        {
            if (skipSession != null) { if (IsSkipHome) UpdateSkipHomeMail(); return; }
            BindLoverMailState();
            if (!IsLoverResultMailPollAllowed() || Time.unscaledTime < nextLoverMailPoll) return;
            nextLoverMailPoll = Time.unscaledTime + 1;
            try
            {
                var count = PollLoverResultMail(LoverLocalNow);
                if (count > 0 && loverHomeRoot != null && loverHomeRoot.activeInHierarchy)
                    RefreshLoverHomeNewMarkers();
            }
            catch (Exception exception)
            {
                nextLoverMailPoll = Time.unscaledTime + 60;
                Debug.LogWarning("LOVEPLUS_LOVER_MAIL_POLL_PENDING: " + exception);
            }
        }

        private void HideLoverMail()
        {
            loverMailPhotoAttachmentCache = null;
            if (loverMailRoot != null) loverMailRoot.SetActive(false);
            if (loverNativeMailRoot != null) loverNativeMailRoot.SetActive(false);
        }

        //Called by the idle Home host after its clock/calendar has been observed.
        private int PollLoverResultMail(DateTime now)
        {
            if (skipSession != null) return 0;
            BindLoverMailState();
            nextLoverMailPoll = Time.unscaledTime + 1;
            var calendar = QueryLoverMailCalendar(now, out var holiday, out var busy);
            loverMailNativeCatalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var receiver = new LovePlusLoverResultMailDelivery(persistentSession.ScenarioState, persistentSession.Progression, loverMailNativeCatalog);
            var day = storyModeSession?.LoverCurrentDay;
            var result = receiver.Poll(now, holiday, busy, calendar, day?.Date == now.Date ? day.Plan : null, stagePhotoMail: true);
            var prunedDeletedAttachments = false;
            if (!profilePreviewOnly)
            {
                prunedDeletedAttachments = SyncDeletedPhotoMailAttachments(invalidateCache: true);
                QueuePendingPhotoMailCaptures(result, now);
            }
            if ((receiver.LastPollChangedDelivery || result.Count > 0 || prunedDeletedAttachments) && !profilePreviewOnly)
                TryPersistBrowsingMutation("lover-mail-poll");
            if (result.Count > 0)
            {
                // 280190 publishes the last receipt category; 287cec plays once
                // per delivery pulse, rather than once for every stored letter.
                PlayLoverReceivedMailRingtone(result[result.Count-1]);
                if (loverNativeMailRoot != null && loverNativeMailRoot.activeInHierarchy)
                    loverNativeMailUi?.RefreshLiveMailView();
            }
            return result.Count;
        }

        private void PlayLoverReceivedMailRingtone(LovePlusFriendMail mail)
        {
            loverMailNativeCatalog ??= LovePlusFriendMailNativeCatalog.LoadFromResources();
            var tones=new LovePlusMailRingtoneState(persistentSession.ScenarioState);
            var girl=persistentSession.Progression.LoverMode.GirlId;
            if(skipSession==null)tones.RefreshUnlocks(girl); //Skip already refreshed within its journaled pulse.
            var sender=loverMailNativeCatalog.Condition(mail.NativeMailId).SenderSelector(mail.GirlSelector);
            var category=LovePlusMailRingtoneState.NotificationCategory(sender,girl);
            if(tones.TryReadSelectedNativeCategory(category,out var tone))PlayLoverMailRingtone(tone);
            else Debug.LogWarning("Lover mail received with an unavailable saved ringtone preference; the receipt is preserved.");
        }

        private LovePlusLoverCalendar QueryLoverMailCalendar(DateTime now, out bool holiday, out bool busy)
        {
            var lover = persistentSession.Progression.LoverMode;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                persistentSession.Progression.ProfileConfessionDate, lover.GirlId);
            bool Query(int id)
            {
                if (!calendar.TryIsDay(now, id, out var value))
                    throw new InvalidOperationException("缺少当日邮件日历规则。");
                return value;
            }
            //27dfb0 Sunday shortcut; Today::Rtm vtable+c uses3ca580.
            holiday = now.DayOfWeek == DayOfWeek.Sunday ||
                new[] { 115,121,127,111 }.Any(Query);
            var schoolTrip = new[] { 0x01000012u,0x02000012u,0x03000012u }
                .Any(id => persistentSession.ScenarioState.ReadBitFlag(id) != 0);
            //280190 passes literal1 to5d533c (its shared outgoingCall gate).
            busy = LovePlusLoverTelephoneRules.IsCalendarBusy(
                LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour), Query, true, schoolTrip);
            return calendar;
        }

        private LovePlusFriendMailUi loverNativeMailUi;
        private GameObject loverNativeMailRoot;

        private void ShowLoverNativeMail()
        {
            if (IsSkipHome) LovePlusFriendTimeFlags.SetClockFrozen(skipSession.State,true); //4bf098 task42
            HideLoverHome();
            SetPrimaryPanelsInactive();
            HideLoverMail();
            if (loverNativeMailRoot == null)
            {
                loverNativeMailRoot = CreateRectObject("Lover Native Mail UI", canvas.transform);
                Stretch((RectTransform)loverNativeMailRoot.transform);
                loverNativeMailUi = loverNativeMailRoot.AddComponent<LovePlusFriendMailUi>();
                loverNativeMailUi.Initialize(persistentSession, uiFont, TryPersistBrowsingMutation, () =>
                {
                    loverNativeMailRoot.SetActive(false);
                    ReturnToLoverHome();
                }, PlayUiSoundEffect);
                loverNativeMailUi.ConfigureLover(PlayLoverMailRingtone, null, SendLoverNativeCompose,
                    LoverNativeReplyOptions, SendLoverNativeReply, BeginLoverNativeCompose);
                loverNativeMailUi.ConfigureAttachments(ResolveLoverMailPhotoAttachment, IsLoverMailPhotoCapturePending);
            }
            EnsureLoverRoomShell();
            if (!profilePreviewOnly && SyncDeletedPhotoMailAttachments(invalidateCache: true))
                TryPersistBrowsingMutation("photo-mail-attachment-deleted");
            loverNativeMailUi.BindSession(persistentSession);
            loverNativeMailRoot.SetActive(true);
            loverNativeMailUi.ShowFromRoom();
        }

        private void SendLoverNativeCompose(int category, int mailId, int emoji)
        {
            var baseline = LovePlusSaveCodec.Capture(persistentSession.Progression, persistentSession.ScenarioState,
                persistentSession.Revision, storyMode: persistentSession.StoryMode);
            persistentSession.BeginEvent("lover-mail-compose");
            try
            {
                var transaction = new LovePlusLoverMailComposeTransaction(baseline, IsSkipHome ? skipSession : null);
                var now = LoverLocalNow;
                bool holiday, busy;
                if (IsSkipHome) { holiday = skipSession.Plan.Weekday == 0; busy = false; }
                else QueryLoverMailCalendar(now, out holiday, out busy);
                transaction.Send(category, mailId, emoji, now, holiday, busy);
                persistentSession.PublishCompletedLoverMailCompose(transaction, baseline);
                if (IsSkipHome) persistentSession.BindSkipHome(skipSession);
                RecreateStoryModeSession(); RefreshDialogueTextResolver(); BindLoverMailState();
                loverNativeMailUi.BindSession(persistentSession);
            }
            catch
            {
                if (persistentSession.Progression.ActiveEventId == "lover-mail-compose") persistentSession.Progression.CompleteActiveEvent(false);
                throw;
            }
        }

        private System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry> ReadCachedPhotoMailAlbumEntries()
        {
            var entries = loverMailPhotoAttachmentCache;
            if (entries != null) return entries;
            entries = LovePlusPhotoMailAttachmentBinder.ReadPhotoMailEntries(PhotoAlbum);
            loverMailPhotoAttachmentCache = entries;
            return entries;
        }

        private bool SyncDeletedPhotoMailAttachments(bool invalidateCache)
        {
            if (invalidateCache) loverMailPhotoAttachmentCache = null;
            if (PhotoAlbum == null) return false;
            var inbox = persistentSession?.Progression?.FriendMode?.Communications?.Mail;
            if (inbox == null || inbox.Count == 0) return false;
            return LovePlusPhotoMailAttachmentBinder.SyncDeletedAttachments(
                inbox,
                ReadCachedPhotoMailAlbumEntries(),
                pendingPhotoMailCaptureIds);
        }

        private bool IsLoverMailPhotoCapturePending(LovePlusFriendMail mail) =>
            mail != null && !string.IsNullOrEmpty(mail.Id) && pendingPhotoMailCaptureIds.Contains(mail.Id);

        private LovePlusPhotoAlbumEntry ResolveLoverMailPhotoAttachment(LovePlusFriendMail mail) =>
            LovePlusPhotoMailAttachmentBinder.ResolveAttachment(
                mail,
                persistentSession?.ScenarioState,
                persistentSession?.Progression?.FriendMode?.Communications?.Mail,
                ReadCachedPhotoMailAlbumEntries(),
                pendingPhotoMailCaptureIds);

        private void QueuePendingPhotoMailCaptures(
            System.Collections.Generic.IReadOnlyList<LovePlusFriendMail> newlyDelivered,
            DateTime now)
        {
            var album = PhotoAlbum;
            var girl = persistentSession?.Progression?.LoverMode?.GirlId ?? -1;
            if (album == null || girl < 0 || girl > 2) return;

            var candidates = new System.Collections.Generic.List<LovePlusFriendMail>();
            if (newlyDelivered != null)
            {
                for (var i = 0; i < newlyDelivered.Count; i++)
                {
                    var m = newlyDelivered[i];
                    if (m != null && !LovePlusPhotoMailAttachmentBinder.IsImported3dsMail(m) && !m.NativeAttachmentCaptured && !candidates.Contains(m))
                        candidates.Add(m);
                }
            }
            var inbox = persistentSession?.Progression?.FriendMode?.Communications?.Mail;
            if (inbox != null)
            {
                for (var i = 0; i < inbox.Count; i++)
                {
                    var m = inbox[i];
                    if (m != null && !LovePlusPhotoMailAttachmentBinder.IsImported3dsMail(m) && !m.NativeAttachmentCaptured &&
                        (m.NativeAttachmentPendingCapture || m.NativeHasAttachment) &&
                        LovePlusPhotoMailRules.IsPhotoMailId(m.NativeMailId) && !candidates.Contains(m))
                        candidates.Add(m);
                }
            }
            if (candidates.Count == 0) return;

            loverMailPhotoAttachmentCache = null;
            for (var i = 0; i < candidates.Count; i++)
            {
                var mail = candidates[i];
                if (mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming || mail.GirlSelector != girl)
                    continue;
                if (LovePlusPhotoMailAttachmentBinder.IsImported3dsMail(mail) || mail.NativeAttachmentCaptured)
                    continue;
                if (!mail.NativeHasAttachment && !LovePlusPhotoMailRules.IsPhotoMailId(mail.NativeMailId))
                    continue;
                if (string.IsNullOrEmpty(mail.Id) || pendingPhotoMailCaptureIds.Contains(mail.Id))
                    continue;
                if (!mail.NativeAttachmentPendingCapture && ResolveLoverMailPhotoAttachment(mail) != null)
                    continue;
                if (album.CountPhotoMailEntries() >= LovePlusPhotoAlbum.MaxPhotoMailEntries)
                    break;

                var mailId = mail.Id;
                var boundState = persistentSession?.ScenarioState;
                pendingPhotoMailCaptureIds.Add(mailId);
                activePhotoMailCaptureQueue = EnqueuePhotoMailCaptureAsync(activePhotoMailCaptureQueue, mail, mailId, boundState, now);
            }
        }

        private async System.Threading.Tasks.Task EnqueuePhotoMailCaptureAsync(
            System.Threading.Tasks.Task predecessor,
            LovePlusFriendMail mail,
            string mailId,
            ScenarioGameState expectedState,
            DateTime captureClock)
        {
            try
            {
                if (predecessor != null) await predecessor;
                if (this == null || persistentSession?.ScenarioState != expectedState) return;
                var saved = await CapturePhotoMailForLetterAsync(mail, captureClock);
                if (saved != null && !profilePreviewOnly && persistentSession?.ScenarioState == expectedState)
                {
                    TryPersistBrowsingMutation("photo-mail-captured");
                    if (loverNativeMailRoot != null && loverNativeMailRoot.activeInHierarchy)
                        loverNativeMailUi?.RefreshLiveMailView();
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("LOVEPLUS_PHOTO_MAIL_CAPTURE_FAILED: " + exception);
            }
            finally
            {
                pendingPhotoMailCaptureIds.Remove(mailId);
            }
        }

        internal async System.Threading.Tasks.Task<LovePlusPhotoAlbumEntry> CapturePhotoMailForLetterAsync(
            LovePlusFriendMail mail,
            DateTime captureClock)
        {
            var album = PhotoAlbum;
            var lover = persistentSession?.Progression?.LoverMode;
            if (album == null || mail == null || lover?.IsActive != true) return null;
            var girl = mail.GirlSelector;
            if (girl < 0 || girl > 2) return null;

            loverMailPhotoAttachmentCache = null;
            if (!mail.NativeAttachmentPendingCapture)
            {
                var existing = ResolveLoverMailPhotoAttachment(mail);
                if (existing != null) return existing;
                if (mail.NativeAttachmentCaptured || LovePlusPhotoMailAttachmentBinder.IsImported3dsMail(mail)) return null;
            }
            if (album.CountPhotoMailEntries() >= LovePlusPhotoAlbum.MaxPhotoMailEntries) return null;

            var seed = unchecked((uint)(
                (mail.NativeMailId * 397) ^
                ((int)mail.NativeSequence * 7919) ^
                (mail.NativeSlotIndex * 131) ^
                (mail.NativeDownloadedGroup ?? 0)));
            var rngState = seed == 0u ? 0x6D2B79F5u : seed;
            uint NextCaptureRandom(uint bound)
            {
                if (bound <= 1u) return 0u;
                rngState ^= rngState << 13;
                rngState ^= rngState >> 17;
                rngState ^= rngState << 5;
                return rngState % bound;
            }

            var plan = LovePlusPhotoMailRules.BuildCapturePlan(
                mail.NativeMailId,
                girl,
                mail.NativeDownloadedGroup,
                lover.Appearance,
                NextCaptureRandom);

            var pngResult = await RenderAuthenticHeroinePhotoMailPngAsync(plan, captureClock);
            if (pngResult.Png == null || pngResult.Png.Length == 0) return null;

            var month = mail.HasNativeTimestamp ? mail.NativeMonth.Value : (byte)captureClock.Month;
            var day = mail.HasNativeTimestamp ? mail.NativeDay.Value : (byte)captureClock.Day;
            var hour = mail.HasNativeTimestamp ? mail.NativeHour.Value : (byte)captureClock.Hour;
            var minute = mail.HasNativeTimestamp ? mail.NativeMinute.Value : (byte)captureClock.Minute;
            var title = $"照片邮件 {month:D2}/{day:D2} {hour:D2}:{minute:D2}";
            var savedRecord = album.SaveGeneratedPhotoMail(
                pngResult.Png,
                captureClock,
                girl,
                PhotoMailPixelSize,
                PhotoMailPixelSize,
                mail.NativeSlotIndex,
                title,
                pngResult.ResolvedBackgroundId >= 0 ? (int?)pngResult.ResolvedBackgroundId : plan.SpotSelector);
            if (savedRecord == null) return null;
            mail.ObserveCapturedAttachment(savedRecord.id);
            loverMailPhotoAttachmentCache = null;
            return ResolveLoverMailPhotoAttachment(mail);
        }

        private async System.Threading.Tasks.Task<(byte[] Png, int ResolvedBackgroundId)> RenderAuthenticHeroinePhotoMailPngAsync(
            LovePlusPhotoMailRules.CapturePlan plan,
            DateTime captureClock)
        {
            var girl = Mathf.Clamp(plan.Girl, 0, 2);
            var progression = persistentSession?.Progression;
            var lover = progression?.LoverMode;
            var personality = lover?.CharacterType ?? 0;

            var bgDb = backgroundPreparation != null
                ? await backgroundPreparation
                : LovePlusBackgroundDocument.FromJson(
                    LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text);
            var camDb = cameraPreparation != null
                ? await cameraPreparation
                : LovePlusCameraPresetDocument.FromJson(
                    LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_camera_presets_v1").text);

            var resolvedBackgroundId = -1;
            Sprite backdropSprite = null;
            Texture2D transientBackdropTex = null;
            var backdropIsUpright = true;
            if (bgDb != null && progression != null)
            {
                var variants = new int[3];
                for (var g = 0; g < 3; g++)
                {
                    var charType = lover?.IsActive == true && lover.GirlId == g && lover.CharacterType.HasValue
                        ? lover.CharacterType.Value
                        : progression.Relationship((uint)g).CharacterType;
                    variants[g] = LovePlusLoverQuizContext.BackgroundVariant(g, charType);
                }
                var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(captureClock.Month);
                var timeSlot = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, plan.ClockHour);
                var contextMask = (1u << season) | (0x10u << timeSlot);
                var runtimeState = new LovePlusBackgroundRuntimeState(
                    progression.OpeningProfile.RoomStyle, variants[0], variants[1], variants[2]);

                if (bgDb.TryResolve((uint)plan.SpotSelector, 0u, 0u, contextMask, runtimeState, out var resolved) &&
                    resolved?.Resource != null)
                {
                    var resource = resolved.Resource;
                    if (resource.status == "static_jpeg" &&
                        bgDb.TryResolveImageVariant(resource.background_id, 1u, out var variantResource))
                    {
                        resource = variantResource;
                    }
                    resolvedBackgroundId = checked((int)resource.background_id);
                    if (resource.status == "static_jpeg" && !string.IsNullOrEmpty(resource.unity_resource_path))
                    {
                        var useHd = backgroundPresentation?.UseHighDefinitionAssets == true || LovePlusHighDefinitionUi.Enabled;
                        var hdPath = !string.IsNullOrEmpty(resource.asset)
                            ? "LovePlusDemo/HighDefinition/Backgrounds/" + System.IO.Path.GetFileNameWithoutExtension(resource.asset)
                            : null;
                        var loadedHd = useHd && hdPath != null
                            ? LovePlus.Content.LovePlusResources.Load<Sprite>(hdPath)
                            : null;
                        backdropSprite = loadedHd ?? LovePlus.Content.LovePlusResources.Load<Sprite>(resource.unity_resource_path);
                        backdropIsUpright = LovePlusBackgroundPresentationController.IsUprightStaticSprite(
                            backdropSprite, loadedHd != null);
                    }
                }
            }

            var studio = new GameObject("PhotoMail Offscreen Studio");
            var rt = RenderTexture.GetTemporary(PhotoMailPixelSize, PhotoMailPixelSize, 24, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            Texture2D readback = null;
            Material backdropMat = null;
            LovePlusExternalModelCommandSession modelSession = null;
            var previousLightingPreset = LovePlus.Models.LovePlusNativeLighting.ScenePreset;
            var previousActiveRt = RenderTexture.active;

            try
            {
                studio.layer = PhotoMailStudioLayer;
                studio.transform.position = new Vector3(260f, 0f, 0f);

                // Match originalCharacterCoordinateRoot orientation & scale so world-space
                // LovePlusNativeLighting and NativePointToUnity camera presets match 1:1.
                var coordinateGo = new GameObject("PhotoMail Coordinate Root");
                coordinateGo.layer = PhotoMailStudioLayer;
                var coordinateRoot = coordinateGo.transform;
                coordinateRoot.SetParent(studio.transform, false);
                coordinateRoot.localPosition = Vector3.zero;
                coordinateRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
                coordinateRoot.localScale = Vector3.one;
                coordinateGo.AddComponent<LovePlus.Models.LovePlusNativePresentationSpace>();

                // Keep fallback presentation/avatar on a disabled child so its Update()
                // never resets coordinateRoot.localRotation back to Quaternion.identity.
                var fallbackGo = new GameObject("PhotoMail Fallback Host");
                fallbackGo.layer = PhotoMailStudioLayer;
                fallbackGo.transform.SetParent(studio.transform, false);
                var cameraAxis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl);
                var fallbackPresentation = fallbackGo.AddComponent<LovePlusCharacterPresentationController>();
                fallbackPresentation.MotionCharacterAxis = cameraAxis;
                fallbackPresentation.enabled = false;
                var fallbackAvatar = fallbackGo.AddComponent<LovePlusCharacterAvatarController>();
                fallbackAvatar.Initialize(fallbackPresentation, ApplyOriginalUnlitMaterials);
                fallbackAvatar.enabled = false;
                fallbackGo.SetActive(false);

                var actorPlacement = new GameObject("PhotoMail Actor Placement").transform;
                actorPlacement.SetParent(coordinateRoot, false);
                actorPlacement.localPosition = new Vector3(
                    0f,
                    LovePlus.Models.LovePlusNativeSceneObjects.CharacterHeightOffsetMeters(girl),
                    0f);
                actorPlacement.gameObject.layer = PhotoMailStudioLayer;

                var camGo = new GameObject("PhotoMail Camera", typeof(Camera));
                camGo.layer = PhotoMailStudioLayer;
                camGo.transform.SetParent(studio.transform, false);
                var captureCamera = camGo.GetComponent<Camera>();
                captureCamera.enabled = false;
                captureCamera.orthographic = false;
                captureCamera.cullingMask = 1 << PhotoMailStudioLayer;
                captureCamera.clearFlags = CameraClearFlags.SolidColor;
                captureCamera.backgroundColor = new Color32(246, 240, 243, 255);
                captureCamera.nearClipPlane = 0.015f;
                captureCamera.farClipPlane = 20f;
                captureCamera.allowHDR = false;
                captureCamera.allowMSAA = false;
                captureCamera.targetTexture = rt;
                captureCamera.aspect = 1f;

                bool TryResolveCaptureCameraPreset(out LovePlusCameraPresetData resolvedPreset)
                {
                    resolvedPreset = null;
                    if (camDb == null) return false;
                    return (camDb.TryGet((uint)plan.CameraSelector, cameraAxis, out resolvedPreset) && resolvedPreset != null) ||
                           (camDb.TryGet((uint)plan.CameraSelector, 1, out resolvedPreset) && resolvedPreset != null);
                }

                void ApplyCameraPoseFromCoordinateRoot()
                {
                    Vector3 posW;
                    Vector3 lookW;
                    var rollTurnUnits = 0;
                    if (TryResolveCaptureCameraPreset(out var p))
                    {
                        var yawTurnUnits = LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                            p.orientation_angle_a_degrees);
                        rollTurnUnits = LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                            p.orientation_angle_b_degrees);
                        var yaw = Quaternion.AngleAxis(
                            -LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(yawTurnUnits),
                            Vector3.up);
                        var rawPos = yaw * (new Vector3(
                            p.position_original_cm[0],
                            p.position_original_cm[1],
                            p.position_original_cm[2]) / 100f);
                        var rawLook = yaw * (new Vector3(
                            p.look_at_original_cm[0],
                            p.look_at_original_cm[1],
                            p.look_at_original_cm[2]) / 100f);
                        var pNat = new Vector3(-rawPos.x, rawPos.y, rawPos.z);
                        var lNat = new Vector3(-rawLook.x, rawLook.y, rawLook.z);
                        posW = coordinateRoot.TransformPoint(pNat);
                        lookW = coordinateRoot.TransformPoint(lNat);
                    }
                    else
                    {
                        posW = coordinateRoot.TransformPoint(new Vector3(0f, 1.34f, 0.48f));
                        lookW = coordinateRoot.TransformPoint(new Vector3(0f, 1.32f, 0f));
                    }
                    var fwd = lookW - posW;
                    if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
                    var camRot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    if (rollTurnUnits != 0)
                    {
                        var rollDeg = LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(rollTurnUnits);
                        camRot *= Quaternion.AngleAxis(-rollDeg, Vector3.forward);
                    }
                    captureCamera.transform.SetPositionAndRotation(posW, camRot);
                }

                var nativeFovDeg = 59f;
                if (TryResolveCaptureCameraPreset(out var preset))
                    nativeFovDeg = (int)preset.field_of_view_degrees;

                var fov200 = 2f * Mathf.Atan((200f / 240f) * Mathf.Tan(nativeFovDeg * 0.5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
                captureCamera.fieldOfView = fov200;
                ApplyCameraPoseFromCoordinateRoot();

                if (backdropSprite != null)
                {
                    const float backdropDistance = 12f;
                    var bgGo = new GameObject("PhotoMail Backdrop", typeof(SpriteRenderer));
                    bgGo.layer = PhotoMailStudioLayer;
                    bgGo.transform.SetParent(captureCamera.transform, false);
                    bgGo.transform.localPosition = new Vector3(0f, 0f, backdropDistance);
                    bgGo.transform.localRotation = backdropIsUpright
                        ? Quaternion.identity
                        : Quaternion.Euler(0f, 0f, -90f);
                    var sr = bgGo.GetComponent<SpriteRenderer>();
                    sr.sprite = backdropSprite;
                    sr.sortingOrder = -100;
                    var unlitShader = Shader.Find("Sprites/Default");
                    if (unlitShader != null)
                    {
                        backdropMat = new Material(unlitShader);
                        sr.sharedMaterial = backdropMat;
                    }

                    // Cover the full 400x240 3DS view at backdropDistance so the 200x200 camera captures the center 200x200 crop.
                    var cropWorldSize = 2f * backdropDistance * Mathf.Tan(fov200 * 0.5f * Mathf.Deg2Rad);
                    var full3dsHeight = cropWorldSize * (240f / 200f);
                    var full3dsWidth = cropWorldSize * (400f / 200f);
                    var visW = backdropIsUpright ? backdropSprite.bounds.size.x : backdropSprite.bounds.size.y;
                    var visH = backdropIsUpright ? backdropSprite.bounds.size.y : backdropSprite.bounds.size.x;
                    if (visW > 1e-4f && visH > 1e-4f)
                    {
                        var bgScale = Mathf.Max(full3dsWidth / visW, full3dsHeight / visH);
                        bgGo.transform.localScale = new Vector3(bgScale, bgScale, 1f);
                    }
                }

                var outfit = fashionPresentation != null
                    ? fashionPresentation.BuildIsolatedPhotoMailOutfit((uint)girl, plan, resolvedBackgroundId, lover?.Appearance, personality)
                    : null;
                var scan = startupContentScan != null ? await startupContentScan : null;
                if (outfit != null && startupPerformanceLibrary != null)
                {
                    modelSession = new LovePlusExternalModelCommandSession(
                        actorPlacement, fallbackAvatar, startupPerformanceLibrary, scan);
                    modelSession.BindCharacterCamera(captureCamera);
                    modelSession.ConfigureCharacterOutline(gameSettings?.EnableCharacterOutline == true, () => false);
                    await modelSession.ApplyFashionStateAsync(outfit);
                    coordinateRoot.localPosition = Vector3.zero;
                    coordinateRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    coordinateRoot.localScale = Vector3.one;
                    actorPlacement.localPosition = new Vector3(
                        0f,
                        LovePlus.Models.LovePlusNativeSceneObjects.CharacterHeightOffsetMeters(girl),
                        0f);
                    ApplyCameraPoseFromCoordinateRoot();
                    modelSession.SetVisible(true);
                    modelSession.SetFaceTowardCamera(true, 0);
                    modelSession.SetEyesTowardCamera(true, 0);
                    modelSession.SetPhotoMailCheekBlush(1f);
                    // 0x00279708 passes the direct MotionList index to FUN_005b8bd0 -> FUN_0021fab0
                    // alongside facial expression 0x12 (18).
                    if (!LovePlusPhotoMailRules.TryResolveDirectMotionResource(plan.MotionSelector, out var physPkg, out var clipName) ||
                        !modelSession.PlayDirectPhotoMailMotion(plan.MotionSelector, physPkg, clipName, faceSelector: 18u))
                    {
                        var motionId = (uint)plan.MotionSelector;
                        modelSession.PlayMotion(motionId, false, new[] { motionId });
                    }
                    modelSession.Tick(0f);

                    foreach (var tr in studio.GetComponentsInChildren<Transform>(true))
                        tr.gameObject.layer = PhotoMailStudioLayer;
                    var gazes = studio.GetComponentsInChildren<LovePlus.Models.LovePlusNativeGazeController>(true);
                    foreach (var gaze in gazes)
                        gaze.TargetCamera = captureCamera;
                    foreach (var smr in studio.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        smr.updateWhenOffscreen = true;

                    void StepStudioPresentation(float dt)
                    {
                        foreach (var gaze in gazes) gaze.RestoreAnimation();
                        modelSession.Tick(dt);
                        foreach (var gaze in gazes)
                        {
                            gaze.SampleHead(dt);
                            gaze.SampleEyes(dt);
                        }
                    }

                    // Advance 12 ticks @ 60 Hz matching MailPhoto::Update state 7 settle window,
                    // yield one Unity frame, and publish native bone matrices so gaze, blush,
                    // physics, and affine proxy skinning are flushed before offscreen Render().
                    for (var tick = 0; tick < 12; tick++)
                        StepStudioPresentation(1f / 60f);
                    await System.Threading.Tasks.Task.Yield();
                    coordinateRoot.localPosition = Vector3.zero;
                    coordinateRoot.localRotation = Quaternion.Euler(0f, 180f, 0f);
                    coordinateRoot.localScale = Vector3.one;
                    ApplyCameraPoseFromCoordinateRoot();
                    StepStudioPresentation(1f / 60f);
                    foreach (var bm in studio.GetComponentsInChildren<LovePlus.Models.LovePlusNativeBoneMatrices>(true))
                        bm.Publish();

                    foreach (var tr in studio.GetComponentsInChildren<Transform>(true))
                        tr.gameObject.layer = PhotoMailStudioLayer;
                }

                if (resolvedBackgroundId >= 0)
                {
                    var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(captureClock.Month);
                    var clockSlot = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, plan.ClockHour);
                    LovePlus.Models.LovePlusNativeLighting.SetScenePreset(
                        LovePlus.Models.LovePlusNativeSceneLighting.ResolvePreset(resolvedBackgroundId, clockSlot, 0));
                }

                captureCamera.Render();
                LovePlus.Models.LovePlusNativeLighting.SetScenePreset(previousLightingPreset);

                RenderTexture.active = rt;
                readback = new Texture2D(PhotoMailPixelSize, PhotoMailPixelSize, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, PhotoMailPixelSize, PhotoMailPixelSize), 0, 0, false);
                var raw = readback.GetRawTextureData();
                ForceOpaqueAlphaInPlace(raw);
                var png = ImageConversion.EncodeArrayToPNG(
                    raw,
                    readback.graphicsFormat,
                    (uint)PhotoMailPixelSize,
                    (uint)PhotoMailPixelSize);
                return (png, resolvedBackgroundId);
            }
            finally
            {
                LovePlus.Models.LovePlusNativeLighting.SetScenePreset(previousLightingPreset);
                RenderTexture.active = previousActiveRt;
                modelSession?.Dispose();
                if (readback != null)
                {
                    if (Application.isPlaying) Destroy(readback);
                    else DestroyImmediate(readback);
                }
                if (backdropMat != null)
                {
                    if (Application.isPlaying) Destroy(backdropMat);
                    else DestroyImmediate(backdropMat);
                }
                if (transientBackdropTex != null)
                {
                    if (backdropSprite != null)
                    {
                        if (Application.isPlaying) Destroy(backdropSprite);
                        else DestroyImmediate(backdropSprite);
                    }
                    if (Application.isPlaying) Destroy(transientBackdropTex);
                    else DestroyImmediate(transientBackdropTex);
                }
                if (studio != null)
                {
                    if (Application.isPlaying) Destroy(studio);
                    else DestroyImmediate(studio);
                }
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private void PlayLoverMailRingtone(int tone)
        {
            var voice = LovePlusMailRingtoneState.Voice(persistentSession.Progression.LoverMode.GirlId, tone);
            if (voice != 0) scenarioPresentation.PlayVoice(voice);
            else audioPresentation.Play(ScenarioAudioBus.SoundEffect, LovePlusMailRingtoneState.DefaultSound,
                new[] { 0u, LovePlusMailRingtoneState.DefaultSound });
        }

        private void ShowLoverMail()
        {
            HideLoverHome();
            SetPrimaryPanelsInactive();
            if (loverMailRoot != null) Destroy(loverMailRoot);
            loverMailRoot = CreateLoverRoomPage("Lover Mail", "邮件");
            AddText("Title", loverMailRoot.transform, "约会来信", 18, Ink,
                new Vector2(0,185), new Vector2(220,34), TextAnchor.MiddleCenter);
            var effects = new LovePlusLoverMailDateEffects(persistentSession.ScenarioState);
            var entries = persistentSession.Progression.FriendMode.Communications.Mail
                .Where(mail => LovePlusLoverMailInbox.IsVisible(mail, effects))
                .OrderByDescending(mail => mail.NativeSequence).ThenBy(mail => mail.NativeSlotIndex).ToArray();
            var pages = Math.Max(1, (entries.Length + LoverMailPageSize - 1) / LoverMailPageSize);
            loverMailPage = Math.Max(0, Math.Min(loverMailPage, pages - 1));
            AddText("Count", loverMailRoot.transform, $"{entries.Count(mail => !mail.IsRead)} 封未读 · {loverMailPage + 1} / {pages}",
                12, Ink, new Vector2(0,150), new Vector2(220,30), TextAnchor.MiddleCenter);
            if (entries.Length == 0)
                AddText("Empty", loverMailRoot.transform, "还没有约会来信。", 13, Ink,
                    new Vector2(0,40), new Vector2(220,90), TextAnchor.MiddleCenter);
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            for (var i = 0; i < LoverMailPageSize && loverMailPage * LoverMailPageSize + i < entries.Length; i++)
            {
                var mail = entries[loverMailPage * LoverMailPageSize + i];
                var preview = ResolveLoverResultMailBody(mail, text).Split('\n')[0];
                CreateSizedTextButton(loverMailRoot.transform, (mail.IsRead ? "" : "● ") + preview,
                    new Vector2(0,100-i*50), new Vector2(230,42), 11, () => ShowLoverLetter(mail.Id));
            }
            CreateSizedTextButton(loverMailRoot.transform, "上一页", new Vector2(-60,-110), new Vector2(110,32), 12,
                () => { loverMailPage--; ShowLoverMail(); }).interactable = loverMailPage > 0;
            CreateSizedTextButton(loverMailRoot.transform, "下一页", new Vector2(60,-110), new Vector2(110,32), 12,
                () => { loverMailPage++; ShowLoverMail(); }).interactable = loverMailPage + 1 < pages;
            CreateTextButton(loverMailRoot.transform, "返回", new Vector2(0,-160), () => { HideLoverMail(); ShowLoverHome(); });
        }

        private string ResolveLoverResultMailBody(LovePlusFriendMail mail, LovePlusFriendMailTextCatalog catalog)
        {
            var body = catalog.ResolveIncoming(mail.GirlSelector, mail.NativeMailId);
            if (mail.GirlSelector == 1)
                body = body.Replace(catalog.Resolve(0x0200,0x27), catalog.Resolve(0x020c,1));
            //Presentation uses the known profile name until the native saved
            //calling-name owner is restored. No fabricated native name code.
            return body.Replace(catalog.Resolve(0x0200,4), persistentSession.StoryMode.Profile.GivenName);
        }

        private void ShowLoverLetter(string id)
        {
            ShowLoverNativeMail();
            loverNativeMailUi.SelectMail(id);
        }
    }

    internal static class LovePlusPhotoMailAttachmentBinder
    {
        internal static bool IsImported3dsMail(LovePlusFriendMail mail) =>
            mail?.Id != null &&
            (mail.Id.StartsWith("3ds-mail:", StringComparison.Ordinal) ||
             mail.Id.StartsWith("3ds-retrospect-mail:", StringComparison.Ordinal));

        internal static System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry> ReadPhotoMailEntries(
            LovePlusPhotoAlbum album)
        {
            var all = album?.Read();
            return all == null || all.Count == 0
                ? Array.Empty<LovePlusPhotoAlbumEntry>()
                : all.Where(e => e.IsAvailable && LovePlusPhotoAlbum.IsPhotoMailSource(e.Record?.source)).ToArray();
        }

        internal static bool SyncDeletedAttachments(
            System.Collections.Generic.IReadOnlyList<LovePlusFriendMail> inbox,
            System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry> entries,
            System.Collections.Generic.ISet<string> pendingCaptureIds = null)
        {
            if (inbox == null || inbox.Count == 0) return false;
            entries ??= Array.Empty<LovePlusPhotoAlbumEntry>();
            var changed = false;
            for (var i = 0; i < inbox.Count; i++)
            {
                var mail = inbox[i];
                if (mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming ||
                    !mail.NativeHasAttachment || mail.NativeAttachmentPendingCapture ||
                    string.IsNullOrWhiteSpace(mail.NativeAttachmentPhotoId))
                    continue;
                if (pendingCaptureIds != null && !string.IsNullOrEmpty(mail.Id) && pendingCaptureIds.Contains(mail.Id))
                    continue;
                var stillExists = entries.Any(e =>
                    e.IsAvailable && string.Equals(e.Record?.id, mail.NativeAttachmentPhotoId, StringComparison.Ordinal));
                if (!stillExists)
                {
                    mail.ClearMissingCapturedAttachment();
                    changed = true;
                }
            }
            return changed;
        }

        internal static LovePlusPhotoAlbumEntry ResolveAttachment(
            LovePlusFriendMail mail,
            ScenarioGameState scenarioState,
            System.Collections.Generic.IReadOnlyList<LovePlusFriendMail> inbox,
            System.Collections.Generic.IReadOnlyList<LovePlusPhotoAlbumEntry> entries,
            System.Collections.Generic.ISet<string> pendingCaptureIds = null)
        {
            if (mail == null || mail.Direction != LovePlusFriendMailDirection.Incoming) return null;
            var imported3ds = IsImported3dsMail(mail);
            var hasFlag = mail.NativeHasAttachment;
            LovePlusOriginal3dsSaveImporter.OriginalMailMetadata meta = default;
            var hasMeta = imported3ds && scenarioState != null &&
                LovePlusOriginal3dsSaveImporter.TryReadOriginalMailMetadata(scenarioState, mail, out meta);
            if (!hasFlag && (!hasMeta || (meta.Flags & 0x20) == 0)) return null;
            if (mail.NativeAttachmentPendingCapture && !imported3ds) return null;

            entries ??= Array.Empty<LovePlusPhotoAlbumEntry>();
            var isPending = pendingCaptureIds != null && !string.IsNullOrEmpty(mail.Id) && pendingCaptureIds.Contains(mail.Id);
            if (entries.Count == 0)
            {
                if (!imported3ds && !isPending && mail.NativeAttachmentCaptured &&
                    !string.IsNullOrWhiteSpace(mail.NativeAttachmentPhotoId))
                    mail.ClearMissingCapturedAttachment();
                return null;
            }

            if (!string.IsNullOrWhiteSpace(mail.NativeAttachmentPhotoId))
            {
                var exact = entries.FirstOrDefault(e =>
                    e.IsAvailable && string.Equals(e.Record?.id, mail.NativeAttachmentPhotoId, StringComparison.Ordinal));
                if (exact != null) return exact;
                if (!imported3ds && !isPending)
                    mail.ClearMissingCapturedAttachment();
                return null;
            }

            if (imported3ds)
            {
                var by3dsSlot = entries.FirstOrDefault(e =>
                    e.IsAvailable &&
                    string.Equals(e.Record?.source, "3ds-photo-mail", StringComparison.Ordinal) &&
                    e.Record.mail_slot_index == mail.NativeSlotIndex &&
                    (e.Record.girl < 0 || e.Record.girl == mail.GirlSelector));
                if (by3dsSlot != null) return by3dsSlot;

                var month = mail.HasNativeTimestamp ? mail.NativeMonth.Value : (hasMeta ? meta.Month : (byte)0);
                var day = mail.HasNativeTimestamp ? mail.NativeDay.Value : (hasMeta ? meta.Day : (byte)0);
                var hour = mail.HasNativeTimestamp ? mail.NativeHour.Value : (hasMeta ? meta.Hour : (byte)0);
                var minute = mail.HasNativeTimestamp ? mail.NativeMinute.Value : (hasMeta ? meta.Minute : (byte)0);
                var dateTitle = month is >= 1 and <= 12 && day is >= 1 and <= 31 && hour <= 23 && minute <= 59
                    ? $"照片邮件 {month:D2}/{day:D2} {hour:D2}:{minute:D2}" : null;
                var slotTitle = "照片邮件 " + (mail.NativeSlotIndex + 1).ToString("D3");
                return entries.FirstOrDefault(e =>
                    e.IsAvailable &&
                    string.Equals(e.Record?.source, "3ds-photo-mail", StringComparison.Ordinal) &&
                    (e.Record.girl < 0 || e.Record.girl == mail.GirlSelector) &&
                    ((dateTitle != null && e.Record.title == dateTitle) || e.Record.title == slotTitle));
            }

            if (mail.NativeAttachmentCaptured) return null;

            // Legacy pre-fix Unity saves did not persist NativeAttachmentPhotoId;
            // require runtime source + slot + heroine + timestamp match so an older
            // deleted mail's leftover photo at the same physical slot cannot collide.
            var legacyMatch = entries.FirstOrDefault(e =>
                e.IsAvailable &&
                string.Equals(e.Record?.source, "photo-mail", StringComparison.Ordinal) &&
                e.Record.mail_slot_index == mail.NativeSlotIndex &&
                e.Record.girl == mail.GirlSelector &&
                !IsPhotoBoundToAnotherInboxMail(e.Record.id, mail, inbox) &&
                MatchesRuntimePhotoMailTimestamp(e.Record, mail));
            if (legacyMatch != null)
                mail.ObserveCapturedAttachment(legacyMatch.Record?.id);
            return legacyMatch;
        }

        private static bool IsPhotoBoundToAnotherInboxMail(
            string photoId,
            LovePlusFriendMail currentMail,
            System.Collections.Generic.IReadOnlyList<LovePlusFriendMail> inbox)
        {
            if (string.IsNullOrWhiteSpace(photoId) || inbox == null) return false;
            for (var i = 0; i < inbox.Count; i++)
            {
                var other = inbox[i];
                if (other != null && !ReferenceEquals(other, currentMail) &&
                    string.Equals(other.NativeAttachmentPhotoId, photoId, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool MatchesRuntimePhotoMailTimestamp(LovePlusPhotoRecord record, LovePlusFriendMail mail)
        {
            if (record == null || mail == null) return false;
            if (!mail.HasNativeTimestamp) return true;
            var month = mail.NativeMonth.Value;
            var day = mail.NativeDay.Value;
            var hour = mail.NativeHour.Value;
            var minute = mail.NativeMinute.Value;
            var expectedTitle = $"照片邮件 {month:D2}/{day:D2} {hour:D2}:{minute:D2}";
            if (string.Equals(record.title, expectedTitle, StringComparison.Ordinal))
                return true;
            if (!string.IsNullOrWhiteSpace(record.taken_at) &&
                DateTimeOffset.TryParse(
                    record.taken_at,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out var taken))
            {
                return taken.Month == month && taken.Day == day && taken.Hour == hour && taken.Minute == minute;
            }
            return false;
        }
    }
}
