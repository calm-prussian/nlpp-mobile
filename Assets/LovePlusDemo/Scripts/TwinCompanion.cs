using System;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Bee
{
    /// <summary>
    /// Reusable Layer-31 3D partner stage, voice/lip-sync presenter, Q&A, touch,
    /// neck-turn / gyro look-at-partner controller, CP_Room backdrop, and Miracle overlay.
    /// Shared across TwinBee+, Yie Ar KUNG-FU+, and PazzleDama Partner VS mode.
    /// </summary>
    internal sealed class ArcadeCompanion : IDisposable
    {
        public static readonly uint[,] TestClothes = { { 89, 101, 113 }, { 172, 184, 196 }, { 254, 266, 278 } };
        static readonly string[] PartnerNames = { "爱花", "凛子", "宁宁" };

        const float GameYaw = 198f, PlayerYaw = 180f;

        readonly MonoBehaviour host;
        readonly AudioSource dialogue;
        readonly LovePlusExternalScenarioVoiceLoader voices;

        LovePlusCommittedFashionState outfit;
        LovePlusPerformanceLibrary performance;
        LovePlusContentScanResult scan;
        LovePlusExternalModelCommandSession dressed;
        LovePlusPresentationDocument presentation;

        GameObject studio, actor;
        Camera portrait;
        RenderTexture picture;
        LovePlusCharacterPresentationController motion;
        LovePlusVoiceLipSync lips;
        LovePlusNativeGazeController partnerGaze;
        Transform headBone, neckBone;
        Renderer[] actorRenderers;

        Texture2D roomBackdrop;
        readonly Texture2D[] miracleTextures = new Texture2D[6];
        readonly TwinLayout[] miracleLayouts = new TwinLayout[2];
        readonly Texture2D[] commonUiTextures = new Texture2D[40];
        TwinLayout commonBtnTouchLayout;
        TwinLayout commonChoicePlateLayout;
        float touchRippleTicks = -1f;
        Vector2 touchRipplePos;
        bool sharedArtLoaded;

        internal CompanionScriptVm ScriptVm { get; private set; }
        internal TwinTalk Talk { get; private set; }
        internal TwinConversation Chat { get; private set; }
        internal MgCompanionState State { get; private set; }
        internal TwinTalk.Line Speaking { get; private set; }
        internal string[] LoanOptions { get; private set; }
        internal bool HasDialogueBackend => ScriptVm != null || Talk != null;
        internal int Partner { get; private set; } = -1;
        internal int Personality { get; private set; }
        internal bool Ready { get; private set; }
        internal string ActorStatus { get; private set; }
        internal RenderTexture Picture => picture;
        internal bool HasActor => actor != null;
        internal string Name => Partner >= 0 && Partner < 3 ? PartnerNames[Partner] : "搭档";

        // Neck-turn / gyro focus onto partner ("转头看她")
        internal bool FocusPartner { get; private set; }
        internal bool GyroEnabled { get; private set; }
        float gyroPan;

        int loadedGirl = -1, requestId, speechId, queuedEnding;
        float remaining, delay, idle, yaw, turnStart, turnTime, turnWait, pendingTime;
        bool paused, disposed, lending;

        internal ArcadeCompanion(MonoBehaviour owner, LovePlusExternalScenarioVoiceLoader voiceLoader, float voiceVolume)
        {
            host = owner;
            voices = voiceLoader;
            dialogue = owner.gameObject.AddComponent<AudioSource>();
            dialogue.playOnAwake = false;
            dialogue.volume = voiceVolume;
        }

        internal void SetOutfit(LovePlusCommittedFashionState state, LovePlusPerformanceLibrary library, LovePlusContentScanResult resources)
        {
            outfit = state;
            performance = library;
            scan = resources;
        }

        internal static LovePlusCommittedFashionState BuildTestOutfit(int partner, int testLook,
            LovePlusPerformanceLibrary performance, out string warning)
        {
            warning = null;
            if (testLook <= 0 || partner < 0 || partner > 2 || performance?.Fashion == null) return null;
            var holder = new GameObject("Arcade outfit preview");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                var girl = (uint)partner;
                fashion.Initialize(performance.Fashion);
                fashion.ResetCharacter(girl);
                fashion.SetCloth(TestClothes[partner, Mathf.Clamp(testLook - 1, 0, 2)], 0, girl);
                fashion.Commit(girl);
                var captured = fashion.CaptureTwinOutfit(girl);
                if (captured == null) throw new InvalidOperationException("Preview outfit unavailable");
                return captured;
            }
            catch (Exception e)
            {
                warning = "试穿失败，使用基础造型";
                Debug.LogWarning("Arcade preview: " + e.Message);
                return null;
            }
            finally
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(holder);
                else UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        internal void StartSession(int partner, int personality = 0, int seed = 0)
        {
            Partner = partner;
            Personality = Mathf.Clamp(personality, 0, 4);
            if (partner < 0) return;

            int s = seed != 0 ? seed : Environment.TickCount;
            Chat = new TwinConversation(s ^ 0x134);
            State = new MgCompanionState(partner, Personality, s ^ 0x55aa);
            queuedEnding = speechId = 0;
            remaining = delay = idle = pendingTime = 0;
            lending = false;
            FocusPartner = false;
            Speaking = null;
            if (dialogue) dialogue.Stop();
            EnsureSharedArt();

            if (studio && loadedGirl == partner && Ready && actor)
            {
                studio.SetActive(true);
                Turn(false);
                Animate(1303, 0);
                Speak(State.StartGreeting());
                return;
            }

            StopModel();
            loadedGirl = partner;
            Ready = false;
            ActorStatus = "正在准备" + Name + "的模型…";
            var romDir = LovePlusResources.ActiveRomDirectoryPath;
            if (!string.IsNullOrEmpty(romDir))
            {
                try { ScriptVm = new CompanionScriptVm(romDir, partner); }
                catch (Exception e) { Debug.LogWarning("Companion VM fallback to TwinTalk: " + e.Message); ScriptVm = null; }
                try { Talk = new TwinTalk(romDir, partner); }
                catch (Exception e) { if (ScriptVm == null) Debug.LogWarning("Companion dialogue: " + e.Message); }
            }

            var ticket = ++requestId;
            if (outfit != null && outfit.StoryGirlAxis == (uint)partner)
            {
                LoadDressed(ticket);
                return;
            }
            LoadDefault(ticket);
        }

        void EnsureSharedArt()
        {
            if (sharedArtLoaded) return;
            sharedArtLoaded = true;
            try
            {
                using var reader = new Experiments.PrismMobileArt(null, false);
                try { roomBackdrop = reader.LoadTexture(95, 0); }
                catch { /* optional backdrop */ }

                var bytes = reader.LoadLayout(97, "Miracle");
                if (bytes != null)
                {
                    for (int i = 0; i < 6; i++)
                        miracleTextures[i] = reader.LoadTexture(97, i);
                    miracleLayouts[0] = TwinLayout.Parse(bytes, 0);
                    miracleLayouts[1] = TwinLayout.Parse(bytes, 1);
                }

                var commonBytes = reader.LoadLayout(138, "Common");
                if (commonBytes != null)
                {
                    for (int i = 11; i < 40; i++)
                    {
                        try { commonUiTextures[i] = reader.LoadTexture(138, i); }
                        catch { /* optional plate */ }
                    }
                    try { commonBtnTouchLayout = TwinLayout.Parse(commonBytes, 1); } catch { }
                    try { commonChoicePlateLayout = TwinLayout.Parse(commonBytes, 6); } catch { }
                }
            }
            catch { /* optional miracle layout */ }
        }

        async void LoadDressed(int ticket)
        {
            try { await InstallDressed(ticket); }
            catch (Exception e)
            {
                if (disposed || !host || ticket != requestId) return;
                Debug.LogWarning("Companion outfit load: " + e);
                ReleaseStudio();
                pendingTime = 0;
                LoadDefault(++requestId);
            }
        }

        async System.Threading.Tasks.Task InstallDressed(int ticket)
        {
            CreateStudio();
            var fallback = actor.AddComponent<LovePlusCharacterAvatarController>();
            var session = new LovePlusExternalModelCommandSession(actor.transform, fallback, performance, scan);
            dressed = session;
            session.BindCharacterCamera(portrait);
            await session.ApplyFashionStateAsync(outfit);
            if (disposed || !host || ticket != requestId || dressed != session) return;
            motion = session.ActivePresentation;
            if (!motion) throw new InvalidOperationException(session.Status);
            session.SetVisible(true);
            BindPartner();
        }

        void LoadDefault(int ticket)
        {
            try
            {
                var path = LovePlusDemoBootstrap.OpeningCharacterResources[Partner];
                var request = LovePlusResources.LoadAsync<GameObject>(path);
                request.completed += result =>
                {
                    if (disposed || !host || ticket != requestId || Partner < 0) return;
                    try { InstallActor(result.asset as GameObject, path); }
                    catch (Exception e) { ActorFailed(e); }
                };
            }
            catch (Exception e) { ActorFailed(e); }
        }

        void ActorFailed(Exception e)
        {
            Debug.LogWarning("Companion actor: " + e);
            ActorStatus = "模型未能载入，请检查 LPK";
            Ready = true;
            if (studio) studio.SetActive(false);
            if (actor) UnityEngine.Object.Destroy(actor);
            actor = null; motion = null; lips = null;
        }

        void InstallActor(GameObject prefab, string path)
        {
            if (!prefab) throw new InvalidOperationException("Missing partner model");
            CreateStudio();
            motion = actor.AddComponent<LovePlusCharacterPresentationController>();
            motion.MotionCharacterAxis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)Partner);
            var avatar = actor.AddComponent<LovePlusCharacterAvatarController>();
            avatar.Initialize(motion, LovePlusDemoBootstrap.ApplyOriginalUnlitMaterials);
            if (!avatar.LoadBaseVisual(prefab, path, LovePlusResources.LoadAll<AnimationClip>(path)))
                throw new InvalidOperationException("Cannot bind partner");
            if (presentation == null) presentation = LovePlusPresentationDocument.FromJson(
                LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_presentation_v3").text);
            motion.SetDatabase(presentation);
            foreach (var tr in actor.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 31;
            var tint = LovePlusDemoBootstrap.DefaultOriginalHairColor("mrn"[Partner]);
            foreach (var r in actor.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (!m || !m.HasProperty("_LovePlusFastTev") || m.GetFloat("_LovePlusFastTev") != 5) continue;
                LovePlusNativeMaterialState.ApplyConstant1(m, tint);
                if (m.HasProperty("_HairColor")) m.SetColor("_HairColor", tint);
            }
            BindPartner();
        }

        void CreateStudio()
        {
            studio = new GameObject("Arcade partner stage");
            studio.transform.position = new Vector3(140, 0, 0);
            actor = new GameObject("Partner");
            actor.transform.SetParent(studio.transform, false);
            actor.transform.localPosition = new Vector3(0, 0, 4);
            actor.AddComponent<LovePlusNativePresentationSpace>();
            actor.layer = 31;
            var cameraObject = new GameObject("Arcade portrait camera");
            cameraObject.transform.SetParent(studio.transform, false);
            cameraObject.transform.localPosition = new Vector3(0, Partner == 1 ? 1.12f : 1.20f, 0);
            portrait = cameraObject.AddComponent<Camera>();
            portrait.orthographic = true;
            portrait.orthographicSize = .45f;
            portrait.clearFlags = CameraClearFlags.SolidColor;
            portrait.backgroundColor = Color.white;
            portrait.cullingMask = 1 << 31;
            portrait.nearClipPlane = .01f;
            portrait.farClipPlane = 9;
            portrait.allowHDR = false;
            portrait.allowMSAA = false;
            picture = new RenderTexture(720, 540, 24, RenderTextureFormat.ARGB32)
            { name = "Arcade partner", filterMode = FilterMode.Bilinear };
            if (!picture.Create()) throw new InvalidOperationException("Partner render texture");
            portrait.targetTexture = picture;
            portrait.aspect = 4f / 3f;
        }

        void BindPartner()
        {
            lips = actor.AddComponent<LovePlusVoiceLipSync>();
            lips.Initialize(dialogue, motion);
            partnerGaze = actor.GetComponentInChildren<LovePlusNativeGazeController>(true);
            if (partnerGaze) partnerGaze.TargetCamera = portrait;
            headBone = neckBone = null;
            var identity = actor.GetComponentInChildren<LovePlusModelIdentity>(true);
            if (identity != null)
            {
                try
                {
                    var bones = identity.BoneTransforms();
                    bones.TryGetValue(0x21, out headBone);
                    bones.TryGetValue(0x20, out neckBone);
                }
                catch { /* fallback to renderer bounds */ }
            }
            actorRenderers = actor.GetComponentsInChildren<Renderer>(true);
            foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;
            yaw = GameYaw; turnTime = 1; turnWait = 0;
            actor.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            Animate(1303, 0);
            if (dressed != null) { dressed.Tick(0); dressed.Tick(.05f); }
            else { motion.TickNativePresentation(0); motion.TickNativePresentation(.05f); }
            UpdatePortraitFraming(0f, snap: true);
            ActorStatus = null; Ready = true;
            dressed?.SetPlaybackPaused(paused);
            motion.SetPlaybackPaused(paused);
            if (State != null) Speak(State.StartGreeting());
        }

        void UpdatePortraitFraming(float dt, bool snap)
        {
            if (!portrait || !studio || !actor) return;
            Vector3 origin = studio.transform.position;
            bool hasBounds = false;
            Bounds worldBounds = default;
            if (actorRenderers != null)
            {
                for (int i = 0; i < actorRenderers.Length; i++)
                {
                    var r = actorRenderers[i];
                    if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var b = r.bounds;
                    if (b.size.sqrMagnitude < 1e-6f) continue;
                    if (!hasBounds) { worldBounds = b; hasBounds = true; }
                    else worldBounds.Encapsulate(b);
                }
            }

            float targetOrtho = FocusPartner ? .36f : .45f;
            float targetX = 0f;
            float topY = Partner == 1 ? 1.48f : 1.56f;

            if (hasBounds)
            {
                targetX = worldBounds.center.x - origin.x;
                topY = worldBounds.max.y - origin.y;
            }
            if (headBone != null)
            {
                float headX = headBone.position.x - origin.x;
                if (neckBone != null) headX = (headX + (neckBone.position.x - origin.x)) * 0.5f;
                targetX = hasBounds ? Mathf.Lerp(targetX, headX, 0.75f) : headX;
                float headTopEstimate = (headBone.position.y - origin.y) + 0.19f;
                topY = hasBounds ? Mathf.Max(topY, headTopEstimate) : headTopEstimate;
            }

            // Leave ~5.5 cm pure-white headroom above the top of her hair crown and frame upper torso cleanly.
            float targetY = Mathf.Clamp(topY + 0.055f - targetOrtho, 0.45f, 1.45f);
            float t = snap ? 1f : (1f - Mathf.Exp(-dt * 10f));
            portrait.orthographicSize = Mathf.Lerp(portrait.orthographicSize, targetOrtho, t);
            Vector3 cur = portrait.transform.localPosition;
            portrait.transform.localPosition = new Vector3(
                Mathf.Lerp(cur.x, targetX, t),
                Mathf.Lerp(cur.y, targetY, t),
                0f);
        }

        internal void SetPaused(bool value)
        {
            paused = value;
            dressed?.SetPlaybackPaused(paused);
            if (motion) motion.SetPlaybackPaused(paused);
            if (dialogue) { if (paused) dialogue.Pause(); else dialogue.UnPause(); }
        }

        internal void ToggleFocusPartner()
        {
            FocusPartner = !FocusPartner;
            Turn(FocusPartner || IsPlayerFacingSelector(speechId));
        }

        internal void ToggleGyro()
        {
            GyroEnabled = !GyroEnabled;
            if (SystemInfo.supportsGyroscope) Input.gyro.enabled = GyroEnabled;
            gyroPan = 0f;
            if (!GyroEnabled) { FocusPartner = false; Turn(IsPlayerFacingSelector(speechId)); }
        }

        internal void RecenterGyro()
        {
            gyroPan = 0f;
            if (FocusPartner)
            {
                FocusPartner = false;
                Turn(IsPlayerFacingSelector(speechId));
            }
        }

        static bool IsPlayerFacingSelector(int selector) =>
            (selector >= 1 && selector <= 3) || (selector >= 21 && selector <= 30) ||
            (selector >= 81 && selector <= 163) || (selector >= 181 && selector <= 185) || selector >= 221;

        void Turn(bool lookAtPlayer)
        {
            bool effective = lookAtPlayer || FocusPartner;
            float target = effective ? PlayerYaw : GameYaw;
            if (partnerGaze && partnerGaze.State != null)
            {
                partnerGaze.State.SetHead(effective, 0);
                partnerGaze.State.SetEyes(effective, 0);
            }
            if (Mathf.Approximately(yaw, target)) return;
            turnStart = actor ? actor.transform.localEulerAngles.y : target;
            yaw = target;
            turnTime = 0;
            turnWait = effective ? .05f : .28f;
        }

        void AdvanceTurn(float dt)
        {
            if (GyroEnabled && SystemInfo.supportsGyroscope)
            {
                float rateY = Input.gyro.rotationRateUnbiased.y;
                if (Mathf.Abs(rateY) > .06f)
                    gyroPan = Mathf.Clamp(gyroPan - rateY * dt * 55f, -30f, 30f);
                else if (Mathf.Abs(gyroPan) < 9.5f)
                    gyroPan = Mathf.MoveTowards(gyroPan, 0f, dt * 6.5f); // Drift suppression when stationary
                bool look = gyroPan > 10f;
                if (look != FocusPartner) { FocusPartner = look; Turn(look || IsPlayerFacingSelector(speechId)); }
            }
            if (touchRippleTicks >= 0f)
            {
                touchRippleTicks += dt * 60f;
                if (touchRippleTicks > 60f) touchRippleTicks = -1f;
            }
            if (!actor || turnTime >= 1) return;
            if (turnWait > 0) { turnWait -= dt; return; }
            turnTime = Mathf.Min(1, turnTime + dt / (Mathf.Approximately(yaw, PlayerYaw) ? .78f : 1.02f));
            float eased = Mathf.SmoothStep(0, 1, turnTime);
            actor.transform.localRotation = Quaternion.Euler(0, Mathf.LerpAngle(turnStart, yaw, eased), 0);
        }

        internal void Animate(uint move, uint face)
        {
            if (!motion || move == 0) return;
            try
            {
                var args = new uint[] { 480, move };
                if (dressed != null)
                {
                    dressed.PlayMotion(move, false, args);
                    dressed.ApplyFace(face, false);
                }
                else
                {
                    motion.RequestMotion(move, false, args);
                    motion.RequestFace(face, false);
                }
            }
            catch (Exception e) { Debug.LogWarning("Companion motion " + move + ": " + e.Message); }
        }

        TwinTalk.Line QuerySelector(int selector, bool force)
        {
            if (ScriptVm != null && ScriptVm.TryInvokeSelector(selector, force, out var vmLine))
                return vmLine;
            return Talk?.Get(selector);
        }

        internal void Speak(int selector, bool force = true)
        {
            if (selector <= 0 || Partner < 0) return;
            if (!force && (Chat?.Asking == true || lending || State?.Chanting == true || remaining > 0 || delay > 0))
                return;
            var line = QuerySelector(selector, force);
            if (line == null) return;
            if (selector >= 221 && selector <= 223 && line.Options?.Length >= 2)
                LoanOptions = line.Options;
            if (string.IsNullOrWhiteSpace(line.Text))
            {
                Animate(line.Motion != 0 ? line.Motion : 1303, line.Face);
                ScriptVm?.CompleteDialogue();
                return;
            }
            Speaking = line;
            speechId = selector;
            Turn(IsPlayerFacingSelector(selector));
            if (line.Motion != 0) Animate(line.Motion, line.Face);
            if (dialogue) dialogue.Stop();
            remaining = Mathf.Clamp(.75f + line.Text.Length * .095f, 1.2f, 3.6f);
            if (voices && line.Voice > 0 && dialogue && dialogue.volume > 0)
            {
                try
                {
                    var clip = voices.ResolveCompanionVoice(line.Voice);
                    if (clip)
                    {
                        dialogue.clip = clip;
                        dialogue.Play();
                        remaining = Mathf.Max(1.15f, clip.length + .12f);
                        if (lips) lips.StartVoice(line.Voice);
                    }
                }
                catch (Exception e) { Debug.LogWarning("Companion voice: " + e.Message); }
            }
        }

        internal void React(int selector) => Speak(selector, force: false);

        internal bool TryTouchPortrait(Vector2? localPos = null)
        {
            if (Partner < 0 || !Ready || State == null || Chat.Asking || lending || State.Chanting) return false;
            touchRippleTicks = 0f;
            touchRipplePos = localPos ?? new Vector2(0f, 320f);
            int sel = State.TryTouch();
            if (sel > 0) Speak(sel, force: true);
            else Turn(true);
            return true;
        }

        internal bool TryAskQuestion(bool force)
        {
            if (!HasDialogueBackend || Chat == null || Chat.Asking || lending || State == null || State.Chanting || paused)
                return false;
            if (!force && (remaining > 0 || delay > 0)) return false;
            int q = Chat.Check(force);
            if (q == 0) return false;
            Speak(q, force: true);
            if (Speaking?.Options == null || Speaking.Options.Length != 3)
            {
                ScriptVm?.ReplyChoice(-1);
                Chat.Answer(-1);
                Speaking = null;
                return false;
            }
            return true;
        }

        internal void ReplyQuestion(int option)
        {
            if (Chat == null || !Chat.Asking || State == null) return;
            ScriptVm?.ReplyChoice(option);
            int baseSel = Chat.Answer(option);
            Speak(State.ApplyQnaDelta(option, baseSel), force: true);
        }

        internal void SetLendingPrompt(bool active, int loanAction = -1)
        {
            if (active && !lending)
            {
                if (Chat?.Asking == true) { ScriptVm?.ReplyChoice(-1); Chat.Answer(-1); }
                lending = true;
                LoanOptions = null;
                if (State != null) Speak(State.TwinAskLoan(), force: true);
            }
            else if (!active && lending)
            {
                ScriptVm?.ReplyChoice(loanAction > 0 ? 0 : loanAction == 0 ? 1 : -1);
                lending = false;
                LoanOptions = null;
            }
        }

        internal void StepQuestion60Hz(bool activeGameplay)
        {
            if (Partner < 0 || !Ready || Chat == null || State == null || lending || State.Chanting) return;
            if (Chat.Asking)
            {
                int timeout = Chat.TickAnswer();
                if (timeout > 0)
                {
                    ScriptVm?.ReplyChoice(-1);
                    Speak(State.ApplyQnaDelta(-1, timeout), force: true);
                }
            }
            else if (activeGameplay)
            {
                TryAskQuestion(false);
            }
        }

        internal void FinishMatch(bool won, bool highScore)
        {
            if (Partner < 0 || State == null) return;
            if (Chat?.Asking == true) Chat.Answer(-1);
            lending = false;
            Speak(State.MatchEnded(won), force: true);
            queuedEnding = highScore ? 131 + State.NextRandom(5) : 0;
        }

        internal void UpdateFrame()
        {
            if (Partner < 0 || paused) return;
            if (!Ready)
            {
                pendingTime += Time.unscaledDeltaTime;
                if (pendingTime > (dressed != null ? 30f : 12f))
                {
                    if (dressed != null) { requestId++; ReleaseStudio(); pendingTime = 0; LoadDefault(requestId); }
                    else { requestId++; ActorFailed(new TimeoutException("Partner loading")); }
                }
                return;
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            AdvanceTurn(dt);
            dressed?.Tick(dt);
            UpdatePortraitFraming(dt, snap: false);

            if (remaining > 0)
            {
                remaining = Mathf.Max(0, remaining - Time.unscaledDeltaTime);
                if (remaining == 0 && Chat?.Asking != true && !lending)
                {
                    ScriptVm?.CompleteDialogue();
                    Turn(false);
                    uint move = Speaking?.ReturnMotion ?? 1303;
                    Animate(move >= 1303 && move <= 1305 ? move : 1303, Speaking?.ReturnFace ?? 0);
                    Speaking = null;
                    delay = .45f;
                }
            }
            else if (delay > 0) delay -= Time.unscaledDeltaTime;
            else if (queuedEnding != 0)
            {
                int line = queuedEnding;
                queuedEnding = 0;
                Speak(line, force: true);
            }
            else if (Chat?.Asking != true && !lending && (idle += Time.unscaledDeltaTime) > 4f)
            {
                idle = 0;
                Animate((uint)(1303 + (State?.NextRandom(3) ?? 0)), 0);
            }
        }

        internal void DrawPortraitBox(Rect area, Font font)
        {
            var old = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            if (picture && actor && Ready)
            {
                if (portrait && area.height > 1f)
                    portrait.aspect = Mathf.Clamp(area.width / area.height, 0.75f, 2.0f);
                GUI.DrawTexture(area, picture, ScaleMode.StretchToFill, false);
            }
            else
            {
                var st = new GUIStyle(GUI.skin.label)
                {
                    font = font, fontSize = 12, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(.32f, .36f, .44f, 1f) }
                };
                GUI.Label(area, ActorStatus ?? Name, st);
            }
            if (touchRippleTicks >= 0f && area.Contains(touchRipplePos))
            {
                if (commonBtnTouchLayout != null)
                {
                    commonBtnTouchLayout.Draw(1, touchRippleTicks * 2f, touchRipplePos.x, touchRipplePos.y, .55f,
                        idx => idx >= 0 && idx < commonUiTextures.Length ? commonUiTextures[idx] : null);
                }
                else
                {
                    float r = 10f + touchRippleTicks * .45f;
                    GUI.color = new Color(1f, .62f, .78f, Mathf.Clamp01(1f - touchRippleTicks / 30f) * .45f);
                    GUI.DrawTexture(new Rect(touchRipplePos.x - r, touchRipplePos.y - r, r * 2f, r * 2f), Texture2D.whiteTexture);
                }
            }
            GUI.color = old;
        }

        /// <summary>
        /// Draws a clean white-background live PiP camera window in the top-right corner of landscape gameplay,
        /// with touch interaction, docked speech subtitle, and Q&amp;A choices (no text clutter overlays).
        /// </summary>
        internal bool DrawStreamerPip(Rect pipRect, Font font, bool interactive, string statusTag = null, Action onTouched = null,
            bool showLoanChoices = false, int loanTicks = 0, int selectedLoanChoice = 0, Action<bool> onLoanReply = null)
        {
            if (Partner < 0) return false;
            var oldColor = GUI.color;
            float unit = Mathf.Max(0.5f, pipRect.height / 76f);
            float border = Mathf.Max(1.5f, 1.8f * unit);
            bool activeTalk = !string.IsNullOrEmpty(Speaking?.Text) || Chat?.Asking == true || showLoanChoices;
            Color frameColor = activeTalk
                ? new Color(1f, .48f, .68f, .96f)
                : new Color(.84f, .88f, .94f, .94f);

            // Soft drop shadow + clean rounded frame border
            if (Event.current.type == EventType.Repaint)
            {
                GUI.DrawTexture(new Rect(pipRect.x + 1.5f * unit, pipRect.y + 2f * unit, pipRect.width, pipRect.height),
                    Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(0f, 0f, 0f, .50f), 0, 4.5f * unit);
                GUI.DrawTexture(pipRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, frameColor, 0, 4.5f * unit);
            }

            var inner = new Rect(pipRect.x + border, pipRect.y + border,
                pipRect.width - border * 2f, pipRect.height - border * 2f);
            GUI.BeginGroup(inner);
            try
            {
                DrawPortraitBox(new Rect(0f, 0f, inner.width, inner.height), font);
                if (interactive && GUI.Button(new Rect(0f, 0f, inner.width, inner.height), GUIContent.none, GUIStyle.none))
                {
                    if (TryTouchPortrait(Event.current.mousePosition))
                        onTouched?.Invoke();
                    return true;
                }
            }
            finally { GUI.EndGroup(); }

            // Docked speech subtitle right below the PiP window
            float cursorY = pipRect.yMax + 2.5f * unit;
            var sp = Speaking;
            if (!string.IsNullOrEmpty(sp?.Text))
            {
                float subW = Mathf.Max(pipRect.width + 14f * unit, 92f * unit);
                float subH = (sp.Text.Length > 14 ? 26f : 16f) * unit;
                var subRect = new Rect(pipRect.xMax - subW, cursorY, subW, subH);
                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(subRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                        new Color(.04f, .08f, .16f, .90f), 0, 4f * unit);
                    var tStyle = new GUIStyle(GUI.skin.label)
                    {
                        font = font,
                        fontSize = Mathf.Clamp(Mathf.RoundToInt(7.4f * unit), 8, 16),
                        alignment = TextAnchor.MiddleCenter,
                        wordWrap = true,
                        clipping = TextClipping.Clip,
                        padding = new RectOffset(Mathf.RoundToInt(3f * unit), Mathf.RoundToInt(3f * unit), Mathf.RoundToInt(1.5f * unit), Mathf.RoundToInt(1.5f * unit)),
                        normal = { textColor = Color.white }
                    };
                    GUI.color = Color.white;
                    GUI.Label(subRect, sp.Text, tStyle);
                }
                cursorY = subRect.yMax + 2.5f * unit;
            }

            // 2-choice plane-lending stack right below the subtitle using authentic Common.l2rg choice plates
            if (showLoanChoices && onLoanReply != null)
            {
                float optW = Mathf.Max(pipRect.width + 26f * unit, 106f * unit);
                float optH = 14.5f * unit;
                float optGap = 2f * unit;
                float optX = pipRect.xMax - optW;
                string yesLbl = LoanOptions?.Length >= 2 && !string.IsNullOrEmpty(LoanOptions[0]) ? LoanOptions[0] : "借给你";
                string noLbl = LoanOptions?.Length >= 2 && !string.IsNullOrEmpty(LoanOptions[1]) ? LoanOptions[1] : "不借";
                var cStyle = new GUIStyle(GUI.skin.label)
                {
                    font = font,
                    fontSize = Mathf.Clamp(Mathf.RoundToInt(7.2f * unit), 8, 15),
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(Mathf.RoundToInt(5f * unit), Mathf.RoundToInt(4f * unit), 0, 0),
                    normal = { textColor = Color.white }
                };
                for (int i = 0; i < 2; i++)
                {
                    var r = new Rect(optX, cursorY + i * (optH + optGap), optW, optH);
                    if (Event.current.type == EventType.Repaint)
                    {
                        DrawChoicePlate(r, i == selectedLoanChoice);
                        GUI.color = Color.white;
                        GUI.Label(r, (i + 1) + ". " + (i == 0 ? yesLbl : noLbl), cStyle);
                    }
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    {
                        onLoanReply(i == 0);
                        GUI.color = oldColor;
                        return true;
                    }
                }
                if (Event.current.type == EventType.Repaint && loanTicks > 0)
                {
                    float barY = cursorY + 2 * (optH + optGap);
                    GUI.color = new Color(.27f, .80f, 1f, 1f);
                    GUI.DrawTexture(new Rect(optX, barY, optW * Mathf.Clamp01(loanTicks / 150f), 2f * unit), Texture2D.whiteTexture);
                }
            }
            // Compact 3-choice Q&A stack right below the subtitle
            else if (interactive && Chat?.Asking == true && sp?.Options != null && sp.Options.Length == 3)
            {
                float optW = Mathf.Max(pipRect.width + 26f * unit, 106f * unit);
                float optH = 14.5f * unit;
                float optGap = 2f * unit;
                float optX = pipRect.xMax - optW;
                var cStyle = new GUIStyle(GUI.skin.label)
                {
                    font = font,
                    fontSize = Mathf.Clamp(Mathf.RoundToInt(7.2f * unit), 8, 15),
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(Mathf.RoundToInt(5f * unit), Mathf.RoundToInt(4f * unit), 0, 0),
                    normal = { textColor = Color.white }
                };
                for (int i = 0; i < 3; i++)
                {
                    var r = new Rect(optX, cursorY + i * (optH + optGap), optW, optH);
                    if (Event.current.type == EventType.Repaint)
                    {
                        DrawChoicePlate(r, i == 0);
                        GUI.color = Color.white;
                        GUI.Label(r, (i + 1) + ". " + sp.Options[i], cStyle);
                    }
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none))
                    {
                        ReplyQuestion(i);
                        GUI.color = oldColor;
                        return true;
                    }
                }
                if (Event.current.type == EventType.Repaint)
                {
                    float barY = cursorY + 3 * (optH + optGap);
                    GUI.color = new Color(.27f, .80f, 1f, 1f);
                    GUI.DrawTexture(new Rect(optX, barY, optW * Mathf.Clamp01(Chat.AnswerTicks / 135f), 2f * unit), Texture2D.whiteTexture);
                }
            }

            GUI.color = oldColor;
            return false;
        }

        internal void DrawChoicePlate(Rect rect, bool highlight)
        {
            var old = GUI.color;
            if (commonChoicePlateLayout != null &&
                commonChoicePlateLayout.Draw(highlight ? 4 : 1, (Time.unscaledTime * 60f) % 40f, rect.center.x, rect.center.y,
                    rect.width / 246f, idx => idx >= 0 && idx < commonUiTextures.Length ? commonUiTextures[idx] : null))
            {
                GUI.color = old;
                return;
            }
            if (commonUiTextures[34] != null)
            {
                GUI.color = highlight ? new Color(1f, .96f, .82f, .98f) : new Color(.88f, .96f, 1f, .96f);
                GUI.DrawTextureWithTexCoords(rect, commonUiTextures[34], new Rect(0.02f, 0.15f, 0.96f, 0.70f));
                GUI.color = old;
                return;
            }
            GUI.color = highlight ? new Color(.35f, .78f, .68f, .98f) : new Color(.42f, .96f, .77f, .95f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(.06f, .12f, .20f, .96f);
            GUI.DrawTexture(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), Texture2D.whiteTexture);
            GUI.color = old;
        }

        internal void DrawMiracleOverlay(Rect playfield, Font font)
        {
            if (State == null) return;
            var old = GUI.color;
            if (State.IsBlackoutCovered)
            {
                GUI.color = new Color(0f, 0f, 0f, .97f);
                GUI.DrawTexture(playfield, Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (State.Chanting || State.BannerTicks > 0)
            {
                if (State.Chanting)
                {
                    GUI.color = new Color(0f, 0f, 0f, .48f);
                    GUI.DrawTexture(playfield, Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
                float elapsed = State.Chanting ? (150 - State.ChantTicks) : (110 - State.BannerTicks);
                float sc = playfield.width / 256f;
                if (miracleLayouts[1] != null)
                {
                    int auraClip = State.Chanting ? (elapsed < 30f ? 0 : 1) : (State.BannerTicks <= 30 ? 2 : 1);
                    float auraTick = auraClip == 0 ? elapsed : auraClip == 1 ? (elapsed % 40f) : (30f - State.BannerTicks);
                    miracleLayouts[1].Draw(auraClip, auraTick, playfield.center.x, playfield.center.y - 12f,
                        sc, idx => idx >= 0 && idx < 6 ? miracleTextures[idx] : null);
                }
                if (miracleLayouts[0] != null)
                {
                    miracleLayouts[0].Draw(0, elapsed, playfield.center.x, playfield.center.y - 12f,
                        sc, idx => idx >= 0 && idx < 6 ? miracleTextures[idx] : null);
                }
                GUI.color = old;
            }
        }

        internal void StopModel()
        {
            requestId++;
            if (dialogue) dialogue.Stop();
            if (ScriptVm != null)
            {
                ScriptVm.Dispose(); // Dispatches formal exit selector 1000
                ScriptVm = null;
            }
            ReleaseStudio();
            Talk = null;
            Speaking = null;
            LoanOptions = null;
            Ready = false;
            loadedGirl = -1;
        }

        void ReleaseStudio()
        {
            partnerGaze = null;
            headBone = neckBone = null;
            actorRenderers = null;
            dressed?.Dispose();
            dressed = null;
            if (portrait) { portrait.enabled = false; portrait.targetTexture = null; }
            if (picture) { picture.Release(); UnityEngine.Object.Destroy(picture); }
            if (studio) { studio.SetActive(false); UnityEngine.Object.Destroy(studio); }
            picture = null; portrait = null; actor = null; studio = null; motion = null; lips = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (GyroEnabled && SystemInfo.supportsGyroscope) Input.gyro.enabled = false;
            StopModel();
            if (roomBackdrop) UnityEngine.Object.Destroy(roomBackdrop);
            foreach (var t in miracleTextures) if (t) UnityEngine.Object.Destroy(t);
            foreach (var t in commonUiTextures) if (t) UnityEngine.Object.Destroy(t);
            if (dialogue) UnityEngine.Object.Destroy(dialogue);
        }
    }
}
