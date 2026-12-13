using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private enum AudioMapObservation { Absent, Unknown, Installed }
        private sealed class IncompleteAudioMapSourceException : NotSupportedException
        {
            public IncompleteAudioMapSourceException()
                : base("The installed audio Map has no complete observed section3 source.") { }
        }
        //364294 starts with+4 absent;361c5c starts with+540 absent. A saved
        //section3 source alone does not install either original runtime owner.
        private AudioMapObservation audioMapObservation;
        private object audioMapOwner;
        private ScenarioGameState audioMapSource;
        private object audioHomeMapOwner;
        //The same global Map has byte counters even when its independent
        //downloaded schedule source(+540) is absent. Calling-name eligibility
        //must not mistake absent schedule data for an absent Map.
        private bool callingNameGlobalMapObserved = true;
        private object callingNameGlobalMapOwner;
        private ScenarioGameState callingNameGlobalMapSource;

        private void ObserveAudioGlobalMapInstalled(object owner, ScenarioGameState source)
        {
            if (owner == null || source == null) throw new ArgumentNullException();
            audioMapOwner = owner;
            audioMapSource = source;
            audioMapObservation = AudioMapObservation.Installed;
            callingNameGlobalMapObserved = true;
            callingNameGlobalMapOwner = owner;
            callingNameGlobalMapSource = source;
        }

        private void ObserveAudioGlobalMapUnknown(object owner)
        {
            audioMapOwner = owner ?? throw new ArgumentNullException(nameof(owner));
            audioMapSource = null;
            audioMapObservation = AudioMapObservation.Unknown;
            callingNameGlobalMapObserved = false;
            callingNameGlobalMapOwner = owner;
            callingNameGlobalMapSource = null;
        }

        private void ObserveAudioGlobalMapWithoutSource(object owner, ScenarioGameState mapState)
        {
            //A real Friend Master+4c may exist while its+540 is known null.
            //Keep the owner so a stale retirement cannot remove a successor.
            audioMapOwner = owner ?? throw new ArgumentNullException(nameof(owner));
            audioMapSource = null;
            audioMapObservation = AudioMapObservation.Absent;
            callingNameGlobalMapObserved = true;
            callingNameGlobalMapOwner = owner;
            callingNameGlobalMapSource = mapState ?? throw new ArgumentNullException(nameof(mapState));
        }

        private void RefreshAudioGlobalMapSource(object owner, ScenarioGameState source)
        {
            if (owner != null && source != null && audioMapObservation == AudioMapObservation.Installed &&
                ReferenceEquals(audioMapOwner, owner)) audioMapSource = source;
            if (owner != null && source != null && callingNameGlobalMapObserved &&
                ReferenceEquals(callingNameGlobalMapOwner, owner)) callingNameGlobalMapSource = source;
        }

        private void RetireAudioGlobalMap(object owner)
        {
            if (owner == null || !ReferenceEquals(audioMapOwner, owner)) return;
            audioMapOwner = null;
            audioMapSource = null;
            audioMapObservation = AudioMapObservation.Absent;
            if (ReferenceEquals(callingNameGlobalMapOwner, owner))
            {
                callingNameGlobalMapOwner = null;
                callingNameGlobalMapSource = null;
                callingNameGlobalMapObserved = true;
            }
        }

        private LovePlusSpotScheduleContext ReadAudioGlobalMapContext(int targetRoot)
        {
            //362928/36285c have these defaults only for actual owner absence.
            if (audioMapObservation == AudioMapObservation.Absent)
                return new LovePlusSpotScheduleContext(-1, 3);
            if (audioMapObservation != AudioMapObservation.Installed || audioMapOwner == null || audioMapSource == null)
                throw new NotSupportedException("The actual global audio Map owner is unknown.");
            if (!new LovePlusDownloadedSpotEventState(audioMapSource).TryReadAudioScheduleContext(targetRoot, out var context))
                throw new IncompleteAudioMapSourceException();
            return context;
        }

        private int ReadSpotMoodGlobalMapRoot()
        {
            //362928 returns -1 only when the live download owner is absent.
            if (audioMapObservation == AudioMapObservation.Absent) return -1;
            if (audioMapObservation != AudioMapObservation.Installed || audioMapOwner == null || audioMapSource == null ||
                !new LovePlusDownloadedSpotEventState(audioMapSource).TryReadCurrentSpotRoot(out var root))
                throw new NotSupportedException("The actual global Map's current Spot root is unavailable.");
            return root;
        }

        private void ObserveAudioHomeMap(bool knownSource = true)
        {
            var owner = storyModeSession ?? throw new InvalidOperationException("Home Map has no actual story session.");
            if (!ReferenceEquals(audioHomeMapOwner, owner)) RetireAudioHomeMap();
            audioHomeMapOwner = owner;
            if (!knownSource)
            {
                //Normal Friend4b1654 constructs a new Master/Map.361428
                //restores only history through+53e;361360 never loads+540.
                //Only a confirmed current Friend session establishes absence.
                if (!profilePreviewOnly && persistentSession != null && ReferenceEquals(owner.ScenarioState, persistentSession.ScenarioState) &&
                    ReferenceEquals(owner.Progression, persistentSession.Progression) &&
                    ReferenceEquals(owner.StoryMode, persistentSession.StoryMode) && !owner.Progression.LoverMode.IsActive)
                    ObserveAudioGlobalMapWithoutSource(owner, owner.ScenarioState);
                else ObserveAudioGlobalMapUnknown(owner);
                return;
            }
            //4b928c copies the Home's actual section3 source;4b82e0 then
            //installs HomeEnv+4c into the global wrapper+4.
            ObserveAudioGlobalMapInstalled(owner, persistentSession.ScenarioState);
        }

        private void RetireAudioHomeMap()
        {
            var owner = audioHomeMapOwner;
            audioHomeMapOwner = null;
            RetireAudioGlobalMap(owner);
        }
    }
}
