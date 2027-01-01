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

        // Authentic 3DS side-profile orientation: seated sideways (~82 deg left) watching the arcade screen on her left,
        // and turning her head/eyes over her left shoulder (~52 deg torso + head/eye gaze) when addressing the player.
        const float GameYaw = 262f, PlayerYaw = 232f, PlayerYawNoGaze = 206f;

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
        float glanceTimer, touchTalkCooldown, speechElapsed;
        int watchReactionTicks60 = 420;
        float calibratedHeadX, calibratedTopY;
        bool framingCalibrated;
        bool paused, disposed, lending;

        /// <summary>
        /// Ensures every pixel rendered into the portrait RenderTexture has alpha = 1.0 so
        /// Unity IMGUI's rounded-corner SDF shader clips all 4 corners cleanly without needing any border frame
        /// and without semi-transparent hair strands blending against the background behind the PiP.
        /// </summary>
        sealed class PortraitOpaqueAlphaPass : MonoBehaviour
        {
            static Material alphaMat;
            void OnPostRender()
            {
                if (alphaMat == null)
                {
                    var sh = Shader.Find("Hidden/Internal-Colored");
                    if (sh == null) return;
                    alphaMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                    alphaMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    alphaMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    alphaMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    alphaMat.SetInt("_ZWrite", 0);
                    alphaMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                    alphaMat.SetInt("_ColorWriteMask", (int)UnityEngine.Rendering.ColorWriteMask.Alpha);
                }
                alphaMat.SetPass(0);
                GL.PushMatrix();
                GL.LoadOrtho();
                GL.Begin(GL.QUADS);
                GL.Color(new Color(0f, 0f, 0f, 1f));
                GL.Vertex3(0f, 0f, 0f);
                GL.Vertex3(1f, 0f, 0f);
                GL.Vertex3(1f, 1f, 0f);
                GL.Vertex3(0f, 1f, 0f);
                GL.End();
                GL.PopMatrix();
            }
        }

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
            glanceTimer = touchTalkCooldown = speechElapsed = 0f;
            watchReactionTicks60 = 360 + State.NextRandom(120);
            lending = false;
            forcedPlayerFacing = false;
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
            ActorStatus = null;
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
            ApplyPartnerMaterialState(actor, Partner);
            BindPartner();
        }

        internal static void ApplyPartnerMaterialState(GameObject root, int partnerIndex)
        {
            if (root == null || partnerIndex < 0 || partnerIndex > 2) return;
            var tint = (Color32)LovePlusDemoBootstrap.DefaultOriginalHairColor("mrn"[partnerIndex]);
            LovePlusDemoBootstrap.ApplyFashionMaterialState(
                root,
                new uint[] { tint.r, tint.g, tint.b },
                0u,
                null);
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
            cameraObject.transform.localPosition = new Vector3(-0.042f, Partner == 1 ? 1.34f : 1.42f, 0);
            portrait = cameraObject.AddComponent<Camera>();
            portrait.orthographic = true;
            portrait.orthographicSize = .184f;
            portrait.clearFlags = CameraClearFlags.SolidColor;
            portrait.backgroundColor = Color.white;
            portrait.cullingMask = 1 << 31;
            portrait.nearClipPlane = .01f;
            portrait.farClipPlane = 9;
            portrait.allowHDR = false;
            portrait.allowMSAA = false;
            cameraObject.AddComponent<PortraitOpaqueAlphaPass>();
            picture = new RenderTexture(640, 480, 24, RenderTextureFormat.ARGB32)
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
            framingCalibrated = false;
            actor.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            Animate(1303, 0);
            if (dressed != null) { dressed.Tick(0); dressed.Tick(.05f); }
            else { motion.TickNativePresentation(0); motion.TickNativePresentation(.05f); }
            UpdatePortraitFraming(0f, snap: true);
            if (portrait) portrait.Render();
            ActorStatus = null; Ready = true;
            dressed?.SetPlaybackPaused(paused);
            motion.SetPlaybackPaused(paused);
            if (State != null) Speak(State.StartGreeting());
        }

        void UpdatePortraitFraming(float dt, bool snap)
        {
            if (!portrait || !studio || !actor) return;
            portrait.orthographic = true;
            portrait.aspect = 4f / 3f;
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

            // Close-up 4:3 head-and-shoulders bust framing (~36.8 cm vertical span, matching 3DS bottom-screen portrait)
            float targetOrtho = FocusPartner ? .170f : .184f;
            float measuredHeadX = 0f;
            float measuredTopY = Partner == 1 ? 1.51f : (Partner == 2 ? 1.63f : 1.58f);

            if (hasBounds)
            {
                measuredHeadX = worldBounds.center.x - origin.x;
                measuredTopY = worldBounds.max.y - origin.y;
            }
            if (headBone != null)
            {
                float hx = headBone.position.x - origin.x;
                if (neckBone != null) hx = Mathf.Lerp(hx, neckBone.position.x - origin.x, 0.35f);
                measuredHeadX = hx;
                float headTopEstimate = (headBone.position.y - origin.y) + 0.182f;
                measuredTopY = hasBounds
                    ? Mathf.Clamp(worldBounds.max.y - origin.y, headTopEstimate - 0.025f, headTopEstimate + 0.085f)
                    : headTopEstimate;
            }

            // Anchor the camera to her neutral standing height rather than chasing headBone every frame,
            // so nods, excited leans, cheers, and body sways remain clearly visible inside the 4:3 window!
            if (snap || !framingCalibrated)
            {
                calibratedHeadX = measuredHeadX;
                calibratedTopY = measuredTopY;
                framingCalibrated = true;
            }
            else
            {
                // Soft safety deadband: only drift anchor if a deep bow/crouch moves her > 5.5 cm outside neutral
                if (Mathf.Abs(measuredTopY - calibratedTopY) > 0.055f)
                    calibratedTopY = Mathf.Lerp(calibratedTopY, measuredTopY, 1f - Mathf.Exp(-dt * 2.2f));
                if (Mathf.Abs(measuredHeadX - calibratedHeadX) > 0.065f)
                    calibratedHeadX = Mathf.Lerp(calibratedHeadX, measuredHeadX, 1f - Mathf.Exp(-dt * 2.2f));
            }

            float yawRad = actor.transform.localEulerAngles.y * Mathf.Deg2Rad;
            float targetX = calibratedHeadX + 0.042f * Mathf.Sin(yawRad);
            float targetY = Mathf.Clamp(calibratedTopY + 0.015f - targetOrtho, 0.85f, 1.85f);
            float t = snap ? 1f : (1f - Mathf.Exp(-dt * 8f));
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

        bool forcedPlayerFacing;
        internal bool IsDistractedByTouchTalk => remaining > 0f && speechId >= 181 && speechId <= 185;

        internal void SetForcedPlayerFacing(bool active)
        {
            if (forcedPlayerFacing == active) return;
            forcedPlayerFacing = active;
            if (Ready) Turn(active || IsPlayerFacingSelector(speechId));
        }

        // Only Q&A (21..30), TwinBee Loan (221..243), Kung-Fu Take-Back prompt (291..293), touch talk (181..185),
        // pause/end/miracle (81..163), and start greeting (1..3) face the player;
        // Kung-Fu combat cries (251), handoff take/return (261..273), and cheering (281..283) keep facing the arcade screen!
        static bool IsPlayerFacingSelector(int selector) =>
            (selector >= 1 && selector <= 3) || (selector >= 21 && selector <= 30) ||
            (selector >= 81 && selector <= 163) || (selector >= 181 && selector <= 185) ||
            (selector >= 221 && selector <= 243) || (selector >= 291 && selector <= 293);

        void Turn(bool lookAtPlayer)
        {
            bool effective = lookAtPlayer || FocusPartner || forcedPlayerFacing;
            bool hasNativeGaze = partnerGaze != null && partnerGaze.State != null;
            float target = effective ? (hasNativeGaze ? PlayerYaw : PlayerYawNoGaze) : GameYaw;
            if (hasNativeGaze)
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
            turnTime = Mathf.Min(1, turnTime + dt / (!Mathf.Approximately(yaw, GameYaw) ? .78f : 1.02f));
            float eased = Mathf.SmoothStep(0, 1, turnTime);
            actor.transform.localRotation = Quaternion.Euler(0, Mathf.LerpAngle(turnStart, yaw, eased), 0);
        }

        internal void Animate(uint move, uint face)
        {
            if (!motion || move == 0) return;
            try
            {
                var args = new uint[] { move };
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
            speechElapsed = 0f;
            glanceTimer = 0f;
            Turn(IsPlayerFacingSelector(selector));
            if (line.Motion != 0) Animate(line.Motion, line.Face);
            if (dialogue) dialogue.Stop();
            remaining = Mathf.Clamp(.85f + line.Text.Length * .115f, 1.35f, 4.8f);
            if (voices && line.Voice > 0 && dialogue && dialogue.volume > 0)
            {
                try
                {
                    var clip = voices.ResolveCompanionVoice(line.Voice);
                    if (clip)
                    {
                        dialogue.clip = clip;
                        dialogue.Play();
                        remaining = Mathf.Max(remaining, Mathf.Max(1.25f, clip.length + .18f));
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
            // Speak her personality touch line immediately when not on spam cooldown; otherwise glance over and turn back after glanceTimer!
            if (touchTalkCooldown <= 0f)
            {
                touchTalkCooldown = 2.4f;
                Speak(State.TouchReactionSelector(), force: true);
            }
            else if (remaining <= 0f)
            {
                glanceTimer = 1.6f;
                Turn(true);
            }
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

        internal void StepQuestion60Hz(bool activeGameplay, bool kungWatching = false, int kungPlayerHp = 8)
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
                if (!TryAskQuestion(false) && --watchReactionTicks60 <= 0)
                {
                    // FUN_004f036c case 0 + FUN_004e9c84: periodic 6..8s gameplay watching/cheering reaction
                    watchReactionTicks60 = 360 + State.NextRandom(150);
                    React(kungWatching ? State.KungWatchReaction(kungPlayerHp) : State.GameplayWatchReaction());
                }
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
            if (touchTalkCooldown > 0f) touchTalkCooldown = Mathf.Max(0f, touchTalkCooldown - Time.unscaledDeltaTime);
            if (Speaking != null) speechElapsed += Time.unscaledDeltaTime;
            AdvanceTurn(dt);
            if (dressed != null) dressed.Tick(dt);
            else if (motion != null) motion.TickNativePresentation(dt);
            UpdatePortraitFraming(dt, snap: false);

            if (remaining > 0)
            {
                remaining = Mathf.Max(0, remaining - Time.unscaledDeltaTime);
                if (remaining == 0 && Chat?.Asking != true && !lending)
                {
                    ScriptVm?.CompleteDialogue();
                    uint move = Speaking?.ReturnMotion ?? 1303;
                    uint returnFace = Speaking?.ReturnFace ?? 0;
                    Speaking = null;
                    speechId = 0;
                    glanceTimer = 0f;
                    Turn(false);
                    Animate(move >= 1303 && move <= 1305 ? move : 1303, returnFace);
                    delay = .45f;
                }
            }
            else if (glanceTimer > 0f)
            {
                glanceTimer = Mathf.Max(0f, glanceTimer - Time.unscaledDeltaTime);
                if (glanceTimer == 0f && Chat?.Asking != true && !lending)
                {
                    speechId = 0;
                    Turn(false);
                }
            }
            else if (delay > 0) delay -= Time.unscaledDeltaTime;
            else if (queuedEnding != 0)
            {
                int line = queuedEnding;
                queuedEnding = 0;
                Speak(line, force: true);
            }
            else if (Chat?.Asking != true && !lending && !forcedPlayerFacing)
            {
                speechId = 0;
                if (!FocusPartner && !Mathf.Approximately(yaw, GameYaw))
                    Turn(false);
                if ((idle += Time.unscaledDeltaTime) > 4.2f)
                {
                    idle = 0;
                    uint[] watchMoves = { 1303, 1304, 1305, 1306, 1310 };
                    uint pick = watchMoves[State?.NextRandom(watchMoves.Length) ?? 0];
                    uint face = (uint)((State?.NextRandom(3) ?? 0) == 0 ? 1 : 0);
                    Animate(pick, face);
                }
            }
        }

        internal void DrawPortraitBox(Rect area, Font font)
        {
            var old = GUI.color;
            float guiScale = Mathf.Max(0.5f, GUI.matrix.m11);
            float border = Mathf.Max(1f, 2f / guiScale);
            GUI.color = new Color(0.66f, 0.68f, 0.70f, 1f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            var inner = new Rect(area.x + border, area.y + border, Mathf.Max(4f, area.width - border * 2f), Mathf.Max(4f, area.height - border * 2f));
            GUI.color = Color.white;
            GUI.DrawTexture(inner, Texture2D.whiteTexture);
            if (picture && actor && Ready)
            {
                if (portrait && inner.height > 1f)
                    portrait.aspect = Mathf.Clamp(inner.width / inner.height, 0.75f, 2.0f);
                GUI.DrawTexture(inner, picture, ScaleMode.StretchToFill, false);
            }
            else
            {
                var st = new GUIStyle(GUI.skin.label)
                {
                    font = font, fontSize = 12, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(.32f, .36f, .44f, 1f) }
                };
                GUI.Label(inner, ActorStatus ?? Name, st);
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
        /// Single source of truth for the Girlfriend Live PiP rect across all 3 minigames
        /// (PazzleDama 480p with unitScale=2, TwinBee+ &amp; Kung-Fu+ 240p with unitScale=1):
        /// flush top-right against the screen edge (0 gap), strict 4:3 (320x240) aspect ratio,
        /// extending leftward to the arcade cabinet bezel (~148u @ 240p) with clearance above the A button.
        /// </summary>
        internal static Rect ComputeTopRightPipRect(float sw, float sh, float unitScale, float maxBottomY)
        {
            float baseScale = Mathf.Min(sh / (240f * unitScale), sw / (400f * unitScale));
            float halfW = (sw * 0.5f) / Mathf.Max(0.01f, baseScale);
            float halfH = (sh * 0.5f) / Mathf.Max(0.01f, baseScale);
            float top = -halfH;
            float right = halfW;
            float gapLeft = 148f * unitScale;
            float maxPipH = Mathf.Max(56f * unitScale, maxBottomY - top - 42f * unitScale);
            float maxPipW = Mathf.Min(118f * unitScale, maxPipH / 0.75f);
            float pipW = Mathf.Clamp(right - gapLeft, 92f * unitScale, maxPipW);
            pipW = Mathf.Min(pipW, Mathf.Max(72f * unitScale, halfW));
            float pipH = pipW * 0.75f;
            return new Rect(right - pipW, top, pipW, pipH);
        }

        /// <summary>
        /// Fallback vertical 3-zone stack used only when the host window remains in Portrait (sh &gt; sw,
        /// e.g. clamshell foldable Flex mode, split-screen, or OS orientation lock):
        /// Top HUD bar -> Game viewport -> Centered 4:3 Girlfriend PiP + subtitles/Q&amp;A -> Lower controller pad,
        /// all expressed in the same (screenCenter, LandscapeUiScale) coordinate system with zero overlap.
        /// </summary>
        internal static void ComputePortraitFallbackLayout(
            float sw, float sh, Rect safeArea, float unitScale,
            out float topHudY, out float gameCenterY, out float padCenterY, out Rect pipRect)
        {
            float u = Mathf.Max(0.5f, unitScale);
            float baseScale = Mathf.Max(0.01f, Mathf.Min(sh / (240f * u), sw / (400f * u)));
            float halfH = (sh * 0.5f) / baseScale;
            Rect sa = (safeArea.width >= 1f && safeArea.height >= 1f) ? safeArea : new Rect(0f, 0f, sw, sh);
            float topInsetPx = Mathf.Max(0f, sh - sa.yMax);
            float bottomInsetPx = Mathf.Max(0f, sa.yMin);
            float safeTopY = -halfH + topInsetPx / baseScale;
            float safeBottomY = halfH - bottomInsetPx / baseScale;

            float btnSize = 29f * u;
            topHudY = safeTopY + 6f * u;
            float gameTopY = topHudY + btnSize + 6f * u;
            float gameH = 240f * u;
            gameCenterY = gameTopY + gameH * 0.5f;
            float gameBottomY = gameTopY + gameH;

            float padHalfSpan = 42f * u;
            float maxPadCenterY = safeBottomY - (padHalfSpan + 10f * u);
            float minPadCenterY = gameBottomY + padHalfSpan + 6f * u;
            padCenterY = maxPadCenterY >= minPadCenterY
                ? Mathf.Clamp(safeBottomY - 94f * u, minPadCenterY, maxPadCenterY)
                : (gameBottomY + safeBottomY) * 0.5f;

            float pipTopY = gameBottomY + 8f * u;
            float maxPipZoneBottomY = padCenterY - padHalfSpan - 4f * u;
            float availZoneH = Mathf.Max(48f * u, maxPipZoneBottomY - pipTopY);
            float subtitleReserve = Mathf.Clamp(availZoneH * 0.36f, 34f * u, 60f * u);
            float pipH = Mathf.Clamp(availZoneH - subtitleReserve, 48f * u, 114f * u);
            float pipW = Mathf.Min(184f * u, pipH / 0.75f);
            pipH = pipW * 0.75f;
            pipRect = new Rect(-pipW * 0.5f, pipTopY, pipW, pipH);
        }

        /// <summary>
        /// Draws a gray-bordered rounded-corner 4:3 (320x240) live PiP window in the top-right corner of landscape gameplay,
        /// keeping subtitles and choice plates strictly inside [pipRect.yMax .. maxBottomY] above the A/B buttons.
        /// </summary>
        internal bool DrawStreamerPip(Rect pipRect, Font font, bool interactive, string statusTag = null, Action onTouched = null,
            bool showLoanChoices = false, int loanTicks = 0, int selectedLoanChoice = 0, Action<bool> onLoanReply = null,
            float maxBottomY = float.PositiveInfinity, bool compactSubtitleForOverlay = false)
        {
            // Hide the PiP window completely until the 3D model is loaded, posed, and has rendered its first frame.
            if (Partner < 0 || !Ready || !picture || !actor) return false;

            var oldColor = GUI.color;
            float unit = Mathf.Max(0.5f, pipRect.height / 72f);
            float cornerRadius = Mathf.Round(5.5f * unit);
            float guiScale = Mathf.Max(0.5f, GUI.matrix.m11);
            float borderWidth = Mathf.Max(2f / guiScale, 0.75f * unit);
            var innerRect = new Rect(
                pipRect.x + borderWidth,
                pipRect.y + borderWidth,
                Mathf.Max(4f, pipRect.width - borderWidth * 2f),
                Mathf.Max(4f, pipRect.height - borderWidth * 2f));
            float innerRadius = Mathf.Max(1f, cornerRadius - borderWidth);

            if (portrait) portrait.aspect = 4f / 3f;

            if (Event.current.type == EventType.Repaint)
            {
                var borderColor = new Color(0.66f, 0.68f, 0.70f, 1f);
                GUI.DrawTexture(pipRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, borderColor, 0f, cornerRadius);
                GUI.DrawTexture(innerRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, innerRadius);
                GUI.DrawTexture(innerRect, picture, ScaleMode.StretchToFill, true, 0f, Color.white, 0f, innerRadius);
            }

            GUI.BeginGroup(pipRect);
            try
            {
                var localArea = new Rect(0f, 0f, pipRect.width, pipRect.height);
                if (touchRippleTicks >= 0f && localArea.Contains(touchRipplePos) && Event.current.type == EventType.Repaint)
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
                        GUI.color = Color.white;
                    }
                }
                if (interactive && GUI.Button(localArea, GUIContent.none, GUIStyle.none))
                {
                    if (TryTouchPortrait(Event.current.mousePosition))
                        onTouched?.Invoke();
                    GUI.color = oldColor;
                    return true;
                }
            }
            finally { GUI.EndGroup(); }

            float topY = pipRect.yMax + 2.5f * unit;
            float safeBottom = float.IsInfinity(maxBottomY) ? (pipRect.yMax + 56f * unit) : maxBottomY;
            float availBandH = Mathf.Max(14f * unit, safeBottom - topY);
            bool hasLoanChoices = showLoanChoices && onLoanReply != null;
            bool hasQnaChoices = !hasLoanChoices && interactive && Chat?.Asking == true && Speaking?.Options != null && Speaking.Options.Length == 3;
            int choiceCount = hasLoanChoices ? 2 : (hasQnaChoices ? 3 : 0);

            float cursorY = topY;
            var sp = Speaking;
            if (!string.IsNullOrEmpty(sp?.Text))
            {
                float subW = pipRect.width;
                int fontSize = Mathf.Clamp(Mathf.RoundToInt(7.3f * unit), 8, 16);
                float padX = Mathf.Max(2f, 3f * unit);
                float padY = Mathf.Max(1.5f, 2f * unit);
                var tStyle = new GUIStyle(GUI.skin.label)
                {
                    font = font,
                    fontSize = fontSize,
                    alignment = TextAnchor.UpperCenter,
                    wordWrap = true,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = Color.white }
                };
                float innerW = Mathf.Max(24f, subW - padX * 2f);
                float textH = tStyle.CalcHeight(new GUIContent(sp.Text), innerW);

                float maxSubH = choiceCount > 0
                    ? Mathf.Clamp(availBandH * 0.27f, 11.5f * unit, 15f * unit)
                    : compactSubtitleForOverlay
                        ? Mathf.Min(13.5f * unit, availBandH * 0.30f)
                        : Mathf.Min(availBandH, 42f * unit);
                float subH = Mathf.Clamp(textH + padY * 2f, Mathf.Min(13.5f * unit, maxSubH), maxSubH);
                var subRect = new Rect(pipRect.x, cursorY, subW, subH);

                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(subRect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                        new Color(.04f, .08f, .16f, .88f), 0f, 3.8f * unit);

                    var textViewport = new Rect(subRect.x + padX, subRect.y + padY, innerW, Mathf.Max(4f, subH - padY * 2f));
                    float overflow = textH - textViewport.height;
                    float scrollOffset = 0f;
                    if (overflow > 1f)
                    {
                        float scrollDur = choiceCount > 0 ? 2.2f : Mathf.Max(0.85f, remaining + speechElapsed - 1.0f);
                        float tScroll = Mathf.Clamp01((speechElapsed - 0.55f) / scrollDur);
                        scrollOffset = overflow * Mathf.SmoothStep(0f, 1f, tScroll);
                    }
                    else
                    {
                        tStyle.alignment = TextAnchor.MiddleCenter;
                    }

                    GUI.BeginGroup(textViewport);
                    try
                    {
                        GUI.color = Color.white;
                        float drawH = overflow > 1f ? (textH + 2f) : textViewport.height;
                        GUI.Label(new Rect(0f, -scrollOffset, innerW, drawH), sp.Text, tStyle);
                    }
                    finally { GUI.EndGroup(); }
                }
                cursorY = subRect.yMax + 1.8f * unit;
            }

            // 2-choice TwinBee plane-lending or 3-choice Q&A stack strictly clamped above maxBottomY (never touching A/B buttons)
            if (choiceCount > 0)
            {
                float remH = Mathf.Max(18f * unit, safeBottom - cursorY);
                float barReserve = 2.4f * unit;
                float optGap = 1.4f * unit;
                float optH = Mathf.Clamp((remH - barReserve - (choiceCount - 1) * optGap) / choiceCount, 9.5f * unit, 13.5f * unit);
                float optW = pipRect.width;
                float optX = pipRect.x;

                var cStyle = new GUIStyle(GUI.skin.label)
                {
                    font = font,
                    fontSize = Mathf.Clamp(Mathf.RoundToInt(6.8f * unit), 8, 14),
                    alignment = TextAnchor.MiddleLeft,
                    clipping = TextClipping.Clip,
                    padding = new RectOffset(Mathf.RoundToInt(4f * unit), Mathf.RoundToInt(3f * unit), 0, 0),
                    normal = { textColor = Color.white }
                };

                if (hasLoanChoices)
                {
                    string yesLbl = LoanOptions?.Length >= 2 && !string.IsNullOrEmpty(LoanOptions[0]) ? LoanOptions[0] : "借给她";
                    string noLbl = LoanOptions?.Length >= 2 && !string.IsNullOrEmpty(LoanOptions[1]) ? LoanOptions[1] : "不借";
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
                        float barY = Mathf.Min(safeBottom - 1.8f * unit, cursorY + 2 * (optH + optGap));
                        GUI.color = new Color(.27f, .80f, 1f, 1f);
                        GUI.DrawTexture(new Rect(optX, barY, optW * Mathf.Clamp01(loanTicks / 150f), 1.8f * unit), Texture2D.whiteTexture);
                    }
                }
                else if (hasQnaChoices)
                {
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
                        float barY = Mathf.Min(safeBottom - 1.8f * unit, cursorY + 3 * (optH + optGap));
                        GUI.color = new Color(.27f, .80f, 1f, 1f);
                        GUI.DrawTexture(new Rect(optX, barY, optW * Mathf.Clamp01(Chat.AnswerTicks / 135f), 1.8f * unit), Texture2D.whiteTexture);
                    }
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
