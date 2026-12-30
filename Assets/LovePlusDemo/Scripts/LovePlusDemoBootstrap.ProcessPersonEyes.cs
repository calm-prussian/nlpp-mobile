using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverSkinshipHost publishedProcessRenewalEyes;
        private LovePlusPersistentSession personEyesHomeSession;
        private object personEyesHomeProcess;
        private object personEyesGalleryProcess;

        private object GalleryProcessPersonEyesOwner()
        {
            if (personEyesGalleryProcess == null)
            {
                personEyesGalleryProcess = new object();
                PrepareProcessPersonEyesOwner(personEyesGalleryProcess);
            }
            return personEyesGalleryProcess;
        }

        private void RetireGalleryProcessPersonEyes()
        {
            LovePlusProcessPersonEyesCommands.RetireOwner(personEyesGalleryProcess);
            personEyesGalleryProcess = null;
        }

        private object HomeProcessPersonEyesOwner()
        {
            if (personEyesHomeProcess == null || !ReferenceEquals(personEyesHomeSession, persistentSession))
            {
                RetireHomeProcessPersonEyes();
                personEyesHomeSession = persistentSession;
                personEyesHomeProcess = new object();
                PrepareProcessPersonEyesOwner(personEyesHomeProcess);
            }
            return personEyesHomeProcess;
        }

        private void RetireHomeProcessPersonEyes()
        {
            LovePlusProcessPersonEyesCommands.RetireOwner(personEyesHomeProcess);
            personEyesHomeProcess = null;
            personEyesHomeSession = null;
        }

        private object ProcessPersonEyesOwner(ScenarioRuntime runtime)
        {
            if (eventGalleryReplay || capsulePlayback != null) return GalleryProcessPersonEyesOwner();
            if (activePlayMode is DemoPlayMode.ScriptBankReplay or
                DemoPlayMode.SceneReplay or DemoPlayMode.LoverShop or DemoPlayMode.LoverQuiz)
                return (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime;
            if (activePlayMode == DemoPlayMode.Skip)
                return skipSession ?? throw new InvalidOperationException("Skip person eyes has no actual Home owner.");
            if (activePlayMode == DemoPlayMode.LoverTravel)
                return loverTravelSession ?? throw new InvalidOperationException("Travel person eyes has no actual TripHome owner.");
            if (activePlayMode == DemoPlayMode.LoverDate && loverDateSession?.Entry.IsSkip == true)
                return skipSession ?? throw new InvalidOperationException("Skip Date person eyes lost its parent Home.");
            return HomeProcessPersonEyesOwner();
        }

        private static void PrepareProcessPersonEyesOwner(object owner) =>
            LovePlusProcessPersonEyesCommands.PrepareOwner(owner, () => DateTime.Now,
                () => (long)(Time.realtimeSinceStartupAsDouble * 1000000000.0));

        private void PublishProcessRenewalEyes(LovePlusLoverSkinshipHost host)
        {
            //The port's bound Renewal host uses synchronously compiled,
            //verified166f parameter/eye tables. Publish that actual data
            //lifetime explicitly; a surviving voices/eyes object is not the
            //native566268 ready flag. Do not borrow FEE/SSB/effect readiness.
            _ = LovePlusRenewalParameters.PersonEyes(9, 119);
            _ = LovePlusRenewalParameters.At(0x348);
            publishedProcessRenewalEyes = host ?? throw new ArgumentNullException(nameof(host));
        }

        private int? ReadPublishedProcessRenewalEyes()
        {
            if (publishedProcessRenewalEyes == null) return null;
            if (!ReferenceEquals(publishedProcessRenewalEyes, loverRenewalHost))
                throw new InvalidOperationException("Renewal person eyes belongs to a retired data owner.");
            return loverRenewalEyes.Read(Time.realtimeSinceStartupAsDouble);
        }

        private bool ProcessPersonEyesTickEnabled()
        {
            //3e914c's generic Context+9d is0; the actual Friend/Home/Skip/
            //Travel producers write1. It is independent of+99 and replay.
            if (eventGalleryReplay || capsulePlayback != null) return false;
            switch (activePlayMode)
            {
                case DemoPlayMode.ScriptBankReplay:
                case DemoPlayMode.SceneReplay:
                case DemoPlayMode.LoverQuiz:
                case DemoPlayMode.LoverShop:
                    //Independent portable development launch, not evidence
                    //of an original parent Home Context.
                    return false;
                case DemoPlayMode.Story:
                case DemoPlayMode.StoryOpening:
                case DemoPlayMode.DailyActivity:
                case DemoPlayMode.PostActionReaction:
                case DemoPlayMode.FriendTelephone:
                case DemoPlayMode.ScheduledEvent:
                case DemoPlayMode.LoverDeferredEvent:
                case DemoPlayMode.LoverArchiveReplay:
                case DemoPlayMode.LoverDate:
                case DemoPlayMode.LoverTelephone:
                case DemoPlayMode.CallingDate:
                case DemoPlayMode.DokodemoDate:
                case DemoPlayMode.LoverTravel:
                case DemoPlayMode.Skip:
                case DemoPlayMode.LplusHome:
                    return true;
                default:
                    throw new NotSupportedException("This script launch has no observed Context+9d person-eye tick input.");
            }
        }

        private void ConfigureProcessPersonEyes(ScenarioRuntime runtime, Action validateOwner)
        {
            //The seven Mood Calendar queries are date-only App GlobalToday
            //queries. Gallery's private Context Calendar may be absent while
            //the initialized App owner still exists. Use the actual App root.
            var app = persistentSession ?? throw new InvalidOperationException("Person eyes has no initialized App owner.");
            var appCalendar = new LovePlusLoverCalendar(app.StoryMode.Profile,
                app.Progression.ProfileConfessionDate, app.Progression.LoverMode.GirlId);
            if (runtime.LoverScriptProcess != null || runtime.LoverDateStageContext?.Process != null)
                LovePlusSpotMoodCommands.BindApp(runtime, appCalendar, ReadSpotMoodGlobalMapRoot,
                    () => scriptGlobalInputs.DatePresent, () => loverDateSession?.Date ?? loverArchiveDate?.Date, validateOwner);
            var host = runtime.LoverSkinshipHost;
            var skip = activePlayMode == DemoPlayMode.Skip ? skipSession : null;
            int? ResolveBaseline(short background, DateTime clock)
            {
                try
                {
                    return LovePlusRenewalEnvironment.ResolveProcessPersonEyes(background, clock,
                        query => appCalendar.TryIsDay(clock, query, out var result) ? result :
                            throw new NotSupportedException("App GlobalToday person-eye query is unavailable: " + query),
                        LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock), ReadAudioGlobalMapContext);
                }
                catch (IncompleteAudioMapSourceException) when (ReferenceEquals(audioMapSource, runtime.GameState) &&
                    (skip != null && ReferenceEquals(skip, audioMapOwner) ||
                     audioHomeMapOwner != null && ReferenceEquals(audioHomeMapOwner, storyModeSession) &&
                     ReferenceEquals(audioMapOwner, audioHomeMapOwner) &&
                     ReferenceEquals(audioMapSource, app.ScenarioState)))
                {
                    // Home and Skip can both own legacy slots without section3.
                    // Keep only this cosmetic baseline; do not invent Map history
                    // or accept an unknown/retired owner or a different VM state.
                    // Map queries used by script logic still require their original data.
                    return null;
                }
            }
            LovePlusProcessPersonEyesCommands.Bind(runtime, new LovePlusProcessPersonEyesCommands.Inputs
            {
                TickEnabled = ProcessPersonEyesTickEnabled(),
                ProcessOwner = ProcessPersonEyesOwner(runtime),
                Replay = runtime.LoverScriptProcess?.Replay ?? runtime.LoverDateStageContext?.Process?.Replay ??
                    (eventGalleryReplay ? (byte)2 : (byte)0),
                HardwareClock = () => runtime.RealTimeClock(),
                MonotonicNanoseconds = () => (long)(Time.realtimeSinceStartupAsDouble * 1000000000.0),
                ProcessClock = () => runtime.ScriptInputClock,
                ResolveBaseline = ResolveBaseline,
                ReadRenewalValue = ReadPublishedProcessRenewalEyes,
                Publish = value =>
                {
                    if (host != null) host.PersonEyes = unchecked((int)value);
                },
                Validate = validateOwner
            });
        }
    }
}
