using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>TitleGirl 3c7930 / 3c7804, hosted independently of story dialogue UI.</summary>
    public sealed class LovePlusTitleGirlPlayback : MonoBehaviour, IScenarioTicketCompletionSource
    {
        private LovePlusCharacterPresentationController character;
        private LovePlusExternalModelCommandSession external;
        private int externalLifetime;
        private LovePlusPersistentSession session;
        private LovePlusLoadedScenario script;
        private LovePlusTitleNativeDocument native;
        private UnityScenarioPresentationSink sink;
        private ScenarioRuntimeDriver driver;
        private bool repeat, exitRequested, entryStarted, scriptStarted;
        private float exitTicks;
        private Action<uint> voiceStarted;
        public bool Active { get; private set; }
        public bool IsVoicePlaying => Active && !exitRequested && sink != null && sink.IsVoiceSequencePlaying;
        public bool Started { get; private set; }
        public bool GreetingComplete { get; private set; }
        public bool Exiting { get; private set; }
        public bool Finished { get; private set; }
        public ulong SelectedToken { get; private set; }
        public string Failure { get; private set; }
        public bool IsRepeatVisit => repeat;

        public void Prepare(LovePlusPersistentSession persistent, LovePlusCharacterPresentationController actor,
            LovePlusTitleGirlSelection selection, LovePlusLoadedScenario loaded,
            Func<uint, AudioClip> voiceResolver, AudioSource voiceSource, Action<uint> onVoiceStarted,
            bool repeatVisit, uint? clothingSelector = null, LovePlusExternalModelCommandSession externalActor = null)
        {
            CancelPlayback(externalActor);
            session = persistent;
            character = actor;
            external = externalActor;
            externalLifetime = external?.LifetimeGeneration ?? -1;
            if (external != null) external.NativeBodyMotionStarted += ObserveMotionStarted;
            else character.NativeBodyMotionStarted += ObserveMotionStarted;
            native = LovePlusTitleNativeDocument.Load();
            script = loaded;
            SelectedToken = selection.Token;
            repeat = repeatVisit;
            Active = true;
            Finished = false;
            Started = GreetingComplete = Exiting = entryStarted = scriptStarted = exitRequested = false;
            Failure = null;
            exitTicks = 0;
            voiceStarted = onVoiceStarted;
            if (sink == null)
            {
                var host = new GameObject("TitleGirl Script Voice");
                host.transform.SetParent(transform, false);
                sink = host.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(voiceSource, null, null, null, null);
                sink.VoiceStarted += voice =>
                {
                    if (Active && !exitRequested) voiceStarted?.Invoke(voice);
                };
                sink.MotionCommandRequested += (selector, queued, args) =>
                {
                    if (Active && !exitRequested) RequestMotion(selector, queued, args);
                };
                sink.NativeMainMotionRequested += (process, selector, args, force) =>
                {
                    if (!Active || exitRequested) return;
                    if (external != null) external.PlayScriptMotion(process, selector, args, force);
                    else character.RequestScriptMotion(process, selector, args, force);
                };
                sink.MotionQueueRequested += (selector, args) =>
                {
                    if (!Active || exitRequested) return;
                    if (external != null) external.EnqueueMotion(selector, args);
                    else character.EnqueueMotion(selector, args);
                };
                sink.FaceCommandRequested += command =>
                {
                    if (!Active || exitRequested) return;
                    if (external != null) external.ApplyFace(command);
                    else character.RequestFace(command);
                };
                sink.FaceTowardCameraRequested += (value, delay) =>
                {
                    if (!Active || exitRequested) return;
                    if (external != null) external.SetFaceTowardCamera(value, delay);
                    else character.SetFaceTowardCamera(value, delay);
                };
            }
            sink.VoiceResolver = voiceResolver;
            character.SetPlaybackPaused(true);
            character.EmbeddedMotion.ResetPlayback();
            // 231704(268,1000,0), followed by the native single next-motion slot.
            RequestMotion(native.entry_motion, false, new uint[] { 0, 1000, native.entry_motion });
            if (clothingSelector.HasValue && Array.IndexOf(native.special_clothing_selectors, clothingSelector.Value) >= 0)
                RequestMotion(native.clothing_next_motion, true,
                    new uint[] { 1000, 500, native.clothing_next_motion });
            else if (repeat)
                RequestMotion(native.repeat_next_motion, true,
                    new uint[] { 1000, 500, native.repeat_next_motion });
            // Apply frame zero before exposing the render target. Imported bind
            // pose must never be used as the title's "loading" image.
            if (external != null) { external.Tick(0); external.SetPlaybackPaused(true); }
            else character.EmbeddedMotion.Tick(0);
            Debug.Log($"LOVEPLUS_TITLE_GIRL_PREPARED: girl={selection.Girl}, friend={selection.FriendMode}, " +
                $"candidates={selection.CandidateCount}, fallback={selection.UsedFallback}, " +
                $"token=0x{SelectedToken:x16}, repeat={repeat}, motion={native.entry_motion}");
        }

        private bool MotionComplete => external?.IsMotionComplete ?? character.IsMotionComplete;
        private uint CurrentMotion => external?.CurrentMotionSelector ?? character.CurrentMotionSelector;
        private void RequestMotion(uint selector, bool queued, IReadOnlyList<uint> arguments)
        {
            if (external != null) external.PlayMotion(selector, queued, arguments);
            else character.RequestMotion(selector, queued, arguments);
        }

        private void ObserveMotionStarted(int motionListIndex)
        {
            if (Active && !exitRequested) driver?.Runtime?.ObserveNativeMotionStart(motionListIndex);
        }

        public void Begin()
        {
            if (!Active || Started) return;
            Started = true;
            character.SetPlaybackPaused(false);
            external?.SetPlaybackPaused(false);
        }
        public void RequestExit()
        {
            if (!Active || Finished || exitRequested) return;
            exitRequested = true;
            StopGreeting();
        }
        public void Cancel() => CancelPlayback(null);

        private void CancelPlayback(LovePlusExternalModelCommandSession replacement)
        {
            Active = false;
            voiceStarted = null;
            var retiring = external;
            var retiringCharacter = character;
            var ownsExternal = retiring != null && retiring.LifetimeGeneration == externalLifetime;
            if (retiring != null) retiring.NativeBodyMotionStarted -= ObserveMotionStarted;
            else if (retiringCharacter != null) retiringCharacter.NativeBodyMotionStarted -= ObserveMotionStarted;
            external = null;
            character = null;
            StopGreeting();
            // Title and the story share the session object, but each Deactivate
            // retires its native actor lifetime. Never let an old Title release
            // a later scene's actor. Re-preparing the already assembled Title
            // keeps that replacement and only resets its playback below.
            if (ownsExternal)
            {
                retiring.SetPlaybackPaused(false);
                if (!ReferenceEquals(retiring, replacement)) retiring.Deactivate();
            }
            if (retiringCharacter != null &&
                (retiring == null || ownsExternal))
            {
                retiringCharacter.CancelNativePlayback();
            }
        }
        private void OnDestroy() => Cancel();

        private void StopGreeting()
        {
            // Disable synchronously: Destroy is deferred, and the VM must not
            // submit another voice or motion after Touch Start has won.
            if (driver != null) { driver.enabled = false; Destroy(driver); driver = null; }
            sink?.StopVoiceSequence();
        }

        private void Update()
        {
            if (!Active || !Started || Finished) return;
            try { Advance(); }
            catch (Exception exception)
            {
                Failure = exception.ToString();
                Debug.LogError("LOVEPLUS_TITLE_GIRL_FAILED: " + Failure);
                sink.StopVoiceSequence();
                Finished = true;
            }
        }
        private void Advance()
        {
            if (exitRequested && !Exiting)
            {
                // Touch Start is available as soon as the portrait appears.
                // Neither an unfinished entry nor a voice/motion wait in the
                // greeting may hold the menu transition hostage.
                Exiting = true;
                RequestMotion(native.exit_motion, false, new uint[] { 0, 1000, native.exit_motion });
                if (external != null) external.SetAutomaticMotionReturn(false);
                character.EmbeddedMotion.AutoReturn = false; // 231438 -> 1fceb0, owner+1c6 = 0.
                return;
            }
            if (Exiting)
            {
                // Native +4c has a 90-tick deadline. This Unity host uses the
                // existing 60 Hz UI clock; do not catch up time spent suspended.
                exitTicks += Mathf.Min(Time.unscaledDeltaTime, 1f / 15f) * 60f;
                if (MotionComplete || exitTicks >= native.exit_timeout_ticks)
                    Finished = true;
                return;
            }
            if (!entryStarted)
            {
                if (CurrentMotion != native.entry_motion ||
                    (external?.IsMotionStartPending ?? character.EmbeddedMotion.HasDelayedStart)) return;
                entryStarted = true;
            }
            if (!scriptStarted)
            {
                // 3c7804 waits until selector268 has actually left the actor,
                // including the completed frame before its standby handoff.
                if (CurrentMotion == native.entry_motion)
                    return;
                scriptStarted = true;
                if (!repeat) StartScript();
            }
            if (!GreetingComplete)
            {
                if (driver?.Runtime.Status == ScenarioRuntimeStatus.Faulted)
                    throw driver.Runtime.Error;
                if ((driver != null && driver.Runtime.Status != ScenarioRuntimeStatus.Completed) ||
                    sink.IsVoiceSequencePlaying) return;
                GreetingComplete = true;
                Debug.Log($"LOVEPLUS_TITLE_GIRL_GREETING_DONE: token=0x{SelectedToken:x16}, repeat={repeat}");
            }
        }
        private void StartScript()
        {
            script.Presentations?.ResetPresentationCursors();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: script.Presentations,
                createAllWaitTicket: CreateRegisteredWaitTicket);
            driver = gameObject.AddComponent<ScenarioRuntimeDriver>();
            driver.Initialize(session.ScenarioState, commands,
                new SceneDataPresentationDispatchHandler(script.Presentations, sink), script.Scripts, this);
            driver.StartScenario(script.ScenarioObject, (int)(SelectedToken & 0xffff));
            Debug.Log($"LOVEPLUS_TITLE_GIRL_SCRIPT: token=0x{SelectedToken:x16}, script={script.Entry.script}");
        }
        private ScenarioAsyncTicket CreateRegisteredWaitTicket()
        {
            var runtime = driver?.Runtime;
            if (runtime == null) return null;
            if (ScenarioRegisteredAllWait.TryCreate(runtime.RegisteredAsyncCommands, null,
                    out var ticket, runtime.MotionTaskSelector))
                return ticket;
            // The original044/113 routes register only50 and5. waitTime has
            // already consumed its Timer ticket here. cmdAllWait must not wait
            // for an unrelated looping body or the Title background animation.
            foreach (var command in runtime.RegisteredAsyncCommands)
                if (command != 5 && !ScenarioRegisteredAllWait.IsState6Immediate(command))
                    throw new NotSupportedException("Title has no completion owner for native" + command + ".");
            return null;
        }
        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket.Kind == ScenarioTicketKind.Audio && ticket.Payload == (uint)ScenarioAudioWaitKind.Voice)
                return sink.IsComplete(ticket);
            if (ticket.Kind == ScenarioTicketKind.Dialogue || ticket.Kind == ScenarioTicketKind.Audio)
                return !sink.IsVoiceSequencePlaying;
            if (ticket.Kind == ScenarioTicketKind.Motion)
                return ScenarioMotionWaitRules.IsComplete(ticket, (IScenarioMotionWaitOwner)external ?? character);
            return false;
        }
    }
}
