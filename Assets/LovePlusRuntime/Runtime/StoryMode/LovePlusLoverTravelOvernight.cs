using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Live overnight rules for the private state of an active TravelSession.
    /// The owning travel transaction controls snapshots, saves and scene lifetime.</summary>
    public sealed class LovePlusLoverTravelOvernight
    {
        private const uint DayFlag = 0x0400083c;
        private const uint FutonFlag = LovePlusTravelPreparationCommands.FutonDistanceFlag;
        private const uint StatusFlag = 0x0400083e;
        private const uint CompletedFlag = 0x0400083f;
        private const uint PointsFlag = 0x04000840;
        private const uint FirstRegionFlag = 0x04000841;
        private const int RegionCount = 8;
        private static readonly ulong[] GirlTokens =
            { 0x1400000000000000UL, 0x0b00000000000000UL, 0x0100000000000000UL };
        private static readonly int[] ReactionByRegion = { 2, 3, 2, 3, 1, 1, 0, 4 };
        private static readonly int[] HeartThresholds = { 4, 8, 10, 12 };
        private static readonly int[] PhaseVoiceMasks = { 1, 2, 4, 12, 9, 10, 12 };
        private static readonly int[] PersonalityVoiceMasks = { 10, 9, 6, 5 };
        private static readonly int[] ReactionRestSeconds = { 0, 600, 1800, 3600 };

        public enum TouchGesture { Tap = 0, Drag = 1, Hold = 2 }
        public enum TouchRating { Strong = 0, Light = 1, Repeated = 2 }

        public readonly struct VoiceRow
        {
            public VoiceRow(ushort id, byte phase, byte regions, byte rating, byte gesture, byte layout)
            {
                Id = id;
                Phase = phase;
                Regions = regions;
                Rating = rating;
                Gesture = gesture;
                Layout = layout;
            }

            public ushort Id { get; }
            public byte Phase { get; }
            public byte Regions { get; }
            public byte Rating { get; }
            public byte Gesture { get; }
            public byte Layout { get; }
        }

        public readonly struct ScenarioCue
        {
            internal ScenarioCue(ulong token, uint status, ushort voiceId)
            {
                Token = token;
                Status = status;
                VoiceId = voiceId;
            }

            public ulong Token { get; }
            public uint Status { get; }
            public ushort VoiceId { get; }
        }

        public readonly struct TouchFeedback
        {
            internal TouchFeedback(int region, TouchGesture gesture, TouchRating rating, uint soundEffect,
                ScenarioCue cue, bool swayRight)
            {
                Region = region;
                Gesture = gesture;
                Rating = rating;
                SoundEffect = soundEffect;
                Cue = cue;
                SwayRight = swayRight;
            }

            public int Region { get; }
            public TouchGesture Gesture { get; }
            public TouchRating Rating { get; }
            public uint SoundEffect { get; }
            public ScenarioCue Cue { get; }
            public ulong Token => Cue.Token;
            public uint ScenarioStatus => Cue.Status;
            public ushort VoiceId => Cue.VoiceId;
            public bool SwayRight { get; }
        }

        private readonly ScenarioGameState state;
        private readonly int girl;
        private readonly int kind;
        private readonly int personalityMask;
        private readonly VoiceRow[] voices;
        private readonly List<ushort> eligibleVoices = new List<ushort>();
        private readonly ushort[] recentVoices = new ushort[30];
        private int recentVoiceCount;
        private int recentVoiceIndex;
        private bool begun;
        private bool reactionCheckPending;
        private int previousRegion = RegionCount;
        private int repeatedTouches;
        private ulong pendingReaction;
        private DateTime observedClock;
        private DateTime phaseStarted;
        private DateTime inputObserved;
        private DateTime ambientDue;
        private ulong TalkToken => TalkScriptToken(girl);

        public LovePlusLoverTravelOvernight(ScenarioGameState travelState, int girl, int kind,
            IReadOnlyList<VoiceRow> voices = null, int voiceVariant = 0)
        {
            state = travelState ?? throw new ArgumentNullException(nameof(travelState));
            if ((uint)girl >= GirlTokens.Length) throw new ArgumentOutOfRangeException(nameof(girl));
            if (kind < 1 || kind > 3) throw new ArgumentOutOfRangeException(nameof(kind));
            if ((uint)voiceVariant >= PersonalityVoiceMasks.Length) throw new ArgumentOutOfRangeException(nameof(voiceVariant));
            this.girl = girl;
            this.kind = kind;
            personalityMask = PersonalityVoiceMasks[voiceVariant];
            this.voices = new VoiceRow[voices?.Count ?? 0];
            for (var i = 0; i < this.voices.Length; i++) this.voices[i] = voices[i];
        }

        public uint FutonDistance => state.ReadU8Flag(FutonFlag);
        public uint CompletedReactions => state.ReadU8Flag(CompletedFlag);
        public int Hearts => Math.Min(12, (int)((state.ReadU8Flag(PointsFlag) + 19) / 20));
        public int Phase { get; private set; }
        public int LayoutSlot { get; private set; }
        public ushort ScenarioValue { get; private set; }
        public bool CanTouch => begun && pendingReaction == 0 && Phase != 2 && Phase != 3 && Phase != 6;

        // TripHome checks its due event and return before exposing the 4c5170 button.
        public static bool CanSleep(uint travelDay, int hour, bool hasQueuedEvent) =>
            travelDay == 1 ? !hasQueuedEvent : travelDay == 2 && (uint)hour < 6;

        public static bool CanSleep(LovePlusLoverTravelSession travel, DateTime clock)
        {
            if (travel == null || travel.IsDisposed || !travel.HomeOpened || travel.HasActiveScript ||
                travel.ReturnNoticePending || travel.ReturnCompleted || travel.CanBeginReturn)
                return false;
            var queue = travel.Queue;
            return (queue.FirstToken == 0 || queue.RemainingSeconds(clock) > 0) &&
                CanSleep(travel.State.ReadU8Flag(DayFlag), clock.Hour, queue.FirstToken != 0);
        }

        public static bool ShouldWake(uint travelDay, int hour) =>
            travelDay >= 3 || travelDay == 2 && (uint)hour >= 6;

        // Native tables 7d5050 and 7d5128, in LoverMode girl order (Manaka, Rinko, Nene).
        public static ulong OpeningToken(int girl, int kind, uint futonDistance)
        {
            if ((uint)girl >= GirlTokens.Length || kind < 1 || kind > 3 || futonDistance >= 3) return 0;
            if (kind == 1)
                return GirlTokens[girl] | 0x00003d00b4000000UL | (futonDistance + 1);
            return GirlTokens[girl] | (kind == 2 ? 0x00009d0000000000UL : 0x00009d0014000000UL);
        }

        public static ulong ReactionToken(int girl, int reaction)
        {
            if ((uint)girl >= GirlTokens.Length || (uint)reaction >= 6) return 0;
            if (reaction == 5)
                return GirlTokens[girl] | (girl == 1 ? 0x00009d02bc000000UL : 0x00004d02bc000000UL);
            return GirlTokens[girl] | 0x00004d0258000000UL | (ulong)reaction << 24;
        }

        public static ulong TalkScriptToken(int girl) =>
            (uint)girl < GirlTokens.Length ? GirlTokens[girl] | 0x0003ae0000000000UL : 0;

        public static int RequiredHearts(uint completedReactions) =>
            completedReactions < HeartThresholds.Length ? HeartThresholds[completedReactions] : 0;

        // 5af580 initializes the room from persisted futon distance, completed scenes and RTC.
        // 5ada5c consumes the first-entry bit even when the original distance byte is out of range.
        public ScenarioCue BeginReplay(ulong token, DateTime clock)
        {
            //5af5e0 selects the futon pose. 5abf5c sets the phase, status and table-local value.
            begun = true;
            observedClock = clock;
            var opening = LovePlusLoverTravelTables.OvernightOpeningIndex(girl, kind, token);
            var reaction = LovePlusLoverTravelTables.OvernightReactionIndex(girl, token);
            LayoutSlot = opening < 0 ? 2 : opening;
            state.WriteU8Flag(FutonFlag, (uint)(2 - LayoutSlot));
            Phase = reaction >= 0 ? 4 : 0;
            ScenarioValue = (ushort)Math.Max(0, opening >= 0 ? opening : reaction);
            return new ScenarioCue(token, opening >= 0 ? 6u : reaction >= 0 ? 2u : 3u, ScenarioValue);
        }

        public ulong Begin(DateTime clock)
        {
            if (begun)
            {
                pendingReaction = 0;
                reactionCheckPending = false;
                previousRegion = RegionCount;
                repeatedTouches = 0;
                observedClock = clock;
                return 0;
            }
            begun = true;
            var distance = FutonDistance;
            LayoutSlot = distance < 3 ? 2 - (int)distance : 2;
            var status = state.ReadU8Flag(StatusFlag);
            var firstEntry = (status & 1) == 0;
            if (!firstEntry)
            {
                if (CompletedReactions == 4) Phase = 6;
                else
                {
                    var hourMinute = clock.Hour * 100 + clock.Minute;
                    Phase = hourMinute <= 44 ? 0 : hourMinute < 115 ? 1 : 2;
                }
            }
            if (LayoutSlot == 0)
            {
                switch (Phase)
                {
                    case 0: Phase = 4; break;
                    case 1: Phase = 5; break;
                    case 2: Phase = 3; break;
                }
            }
            RestartPhaseClock(clock);
            if (!firstEntry) return 0;
            state.WriteU8Flag(StatusFlag, status | 1);
            ScenarioValue = (ushort)distance;
            return OpeningToken(girl, kind, distance);
        }

        // 5aa988 updates the room layout and writes the original inverse futon table.
        public void ChangePhase(int phase, DateTime? clock = null)
        {
            if (!begun) throw new InvalidOperationException("The overnight session has not started.");
            if ((uint)phase > 6) throw new ArgumentOutOfRangeException(nameof(phase));
            if (phase >= 3) LayoutSlot = 0;
            else if (Phase >= 3) LayoutSlot = 2;
            Phase = phase;
            state.WriteU8Flag(FutonFlag, (uint)(2 - LayoutSlot));
            previousRegion = RegionCount;
            repeatedTouches = 0;
            RestartPhaseClock(clock ?? observedClock);
        }

        // 5ae440 receives the recognized original hit region, after gesture/lifetime filtering.
        public TouchFeedback ApplyTouch(int region, TouchGesture gesture, DateTime? clock = null)
        {
            if (!CanTouch) throw new InvalidOperationException("The overnight room is not accepting touch.");
            if ((uint)region >= RegionCount) throw new ArgumentOutOfRangeException(nameof(region));
            if ((uint)gesture > (uint)TouchGesture.Hold) throw new ArgumentOutOfRangeException(nameof(gesture));
            ObserveInput(clock ?? observedClock);
            repeatedTouches = region == previousRegion ? Math.Min(4, repeatedTouches + 1) : 1;
            previousRegion = region;
            var regionFlag = FirstRegionFlag + (uint)region;
            var hits = state.ReadU8Flag(regionFlag);
            if (hits == byte.MaxValue)
            {
                for (uint i = 0; i < RegionCount; i++)
                    state.WriteU8Flag(FirstRegionFlag + i, state.ReadU8Flag(FirstRegionFlag + i) >> 1);
                hits = state.ReadU8Flag(regionFlag);
            }
            state.WriteU8Flag(regionFlag, hits + 1);

            var points = state.ReadU8Flag(PointsFlag);
            TouchRating rating;
            uint sound;
            if (repeatedTouches == 4)
            {
                points = points <= 20 ? 0 : points - 20;
                rating = TouchRating.Repeated;
                sound = 0x0100034a;
            }
            else if (state.NextRandom(1000) >= 500)
            {
                points = Math.Min(240u, points + 5);
                rating = TouchRating.Light;
                sound = 0x01000349;
            }
            else
            {
                points = Math.Min(240u, points + 10);
                rating = TouchRating.Strong;
                sound = 0x01000350;
            }
            state.WriteU8Flag(PointsFlag, points);
            // The original gate accepts any of the three ordinary gesture bits
            // for a scored gesture. The separate ambience path uses bit 3.
            ScenarioValue = SelectVoice(1 << region, 1 << (int)rating, 7);
            var swayRight = state.NextRandom(1000) < 500;
            return new TouchFeedback(region, gesture, rating, sound, new ScenarioCue(TalkToken, 1, ScenarioValue), swayRight);
        }

        // Original 5ab0e8 filters the prepared voice row in file order, starts
        // at a random candidate, and walks forward around the 30-voice history.
        private ushort SelectVoice(int regionMask, int ratingMask, int gestureMask)
        {
            eligibleVoices.Clear();
            foreach (var row in voices)
            {
                if ((row.Phase & PhaseVoiceMasks[Phase]) == 0 || (row.Layout & personalityMask) == 0 ||
                    row.Regions != 0 && (row.Regions & regionMask) == 0 ||
                    row.Rating != 0 && (row.Rating & ratingMask) == 0 ||
                    row.Gesture != 0 && (row.Gesture & gestureMask) == 0) continue;
                eligibleVoices.Add(row.Id);
            }
            if (eligibleVoices.Count == 0) return 0;
            var start = (int)state.NextRandom((uint)eligibleVoices.Count);
            for (var offset = 0; offset < eligibleVoices.Count; offset++)
            {
                var candidate = eligibleVoices[(start + offset) % eligibleVoices.Count];
                if (Array.IndexOf(recentVoices, candidate, 0, recentVoiceCount) < 0)
                    return RememberVoice(candidate);
            }
            return RememberVoice(eligibleVoices[(int)state.NextRandom((uint)eligibleVoices.Count)]);
        }

        private ushort RememberVoice(ushort voice)
        {
            recentVoices[recentVoiceIndex] = voice;
            recentVoiceIndex = (recentVoiceIndex + 1) % recentVoices.Length;
            recentVoiceCount = Math.Min(recentVoices.Length, recentVoiceCount + 1);
            return voice;
        }

        public void ObserveInput(DateTime clock) => inputObserved = observedClock = clock;

        public void ObserveChildCompleted(DateTime clock)
        {
            reactionCheckPending = true;
            ResetAmbientDeadline(clock);
        }

        private void ResetAmbientDeadline(DateTime clock)
        {
            observedClock = clock;
            var kind = Phase == 1 || Phase == 5 ? 1 : Phase == 2 || Phase == 3 || Phase == 6 ? 2 : 0;
            var seconds = kind == 2 ? 120 : 30 * (kind + 1);
            ambientDue = clock.AddSeconds(seconds + state.NextRandom((uint)(kind == 0 ? 30 : 60)));
        }

        private void RestartPhaseClock(DateTime clock)
        {
            phaseStarted = inputObserved = clock;
            ResetAmbientDeadline(clock);
        }

        // Independent timers of 5ad938/5ac42c. Call while the room is idle.
        // 3DS speech-dependent transitions retain their quiet path on mobile.
        public ScenarioCue AdvanceClock(DateTime clock)
        {
            if (!begun || pendingReaction != 0) return default;
            observedClock = clock;
            var idle = (clock - inputObserved).TotalSeconds >= 300;
            var completed = CompletedReactions;
            var next = Phase;
            switch (Phase)
            {
                case 0: if (idle) next = 1; break;
                case 1: if (idle) next = 2; break;
                case 4: if ((clock - phaseStarted).TotalSeconds >= 600) next = 0;
                    else if (idle) next = 5; break;
                case 5: if (idle) next = 3; break;
                case 6: if (completed < ReactionRestSeconds.Length &&
                    (clock - phaseStarted).TotalSeconds >= ReactionRestSeconds[completed]) next = 4;
                    break;
            }
            if (next != Phase)
            {
                ChangePhase(next, clock);
                return new ScenarioCue(TalkToken, 8, ScenarioValue);
            }
            if (clock < ambientDue) return default;
            ambientDue = DateTime.MaxValue;
            ScenarioValue = SelectVoice(0, 0, 8);
            state.NextRandom(1000); // 5ab2d8 selects a feedback motion even for room ambience.
            return new ScenarioCue(TalkToken, 1, ScenarioValue);
        }

        // Called at a completed child-script boundary. Native 5ad708 latches a
        // category before dispatch; its counter and hearts reset happen after completion.
        public ulong TrySelectReaction()
        {
            if (!begun || pendingReaction != 0 || !reactionCheckPending) return 0;
            reactionCheckPending = false;
            var completed = CompletedReactions;
            var required = RequiredHearts(completed);
            if (required == 0 || Hearts < required) return 0;

            var reaction = 5;
            if (completed < 3)
            {
                var status = state.ReadU8Flag(StatusFlag);
                var selectedRegion = -1;
                var highestHits = 0u;
                for (var region = 0; region < RegionCount; region++)
                {
                    if ((status & (1u << (ReactionByRegion[region] + 3))) != 0) continue;
                    var hits = state.ReadU8Flag(FirstRegionFlag + (uint)region);
                    if (selectedRegion >= 0 && hits <= highestHits) continue;
                    selectedRegion = region;
                    highestHits = hits;
                }
                if (selectedRegion < 0) selectedRegion = 7;
                reaction = ReactionByRegion[selectedRegion];
                state.WriteU8Flag(StatusFlag, status | (1u << (reaction + 3)));
                state.WriteU8Flag(FirstRegionFlag + (uint)selectedRegion, 0);
            }
            ScenarioValue = (ushort)reaction;
            pendingReaction = ReactionToken(girl, reaction);
            return pendingReaction;
        }

        public bool CompleteReaction(ulong token, DateTime? clock = null)
        {
            if (token == 0 || pendingReaction != token) return false;
            pendingReaction = 0;
            reactionCheckPending = false;
            state.WriteU8Flag(PointsFlag, 0);
            state.WriteU8Flag(CompletedFlag, Math.Min(4u, CompletedReactions + 1));
            ChangePhase(6, clock);
            return true;
        }
    }
}
