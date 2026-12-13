using System;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelOvernightSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Verify();
            Debug.Log("LOVEPLUS_TRAVEL_OVERNIGHT_RULES_PASS");
        }

        public static void Verify()
        {
            VerifyTouchInput();
            Check(LovePlusLoverTravelOvernight.CanSleep(1, 22, false) &&
                !LovePlusLoverTravelOvernight.CanSleep(1, 22, true) &&
                LovePlusLoverTravelOvernight.CanSleep(2, 5, true) &&
                !LovePlusLoverTravelOvernight.CanSleep(2, 6, false) &&
                !LovePlusLoverTravelOvernight.CanSleep(3, 1, false), "Sleep button");
            Check(!LovePlusLoverTravelOvernight.ShouldWake(2, 5) &&
                LovePlusLoverTravelOvernight.ShouldWake(2, 6) &&
                LovePlusLoverTravelOvernight.ShouldWake(3, 1), "Morning boundary");

            var expectedOpening = new[]
            {
                0x14003d00b4000003UL, 0x14009d0000000000UL, 0x14009d0014000000UL,
                0x0b003d00b4000003UL, 0x0b009d0000000000UL, 0x0b009d0014000000UL,
                0x01003d00b4000003UL, 0x01009d0000000000UL, 0x01009d0014000000UL
            };
            var expectedLastReaction = new[]
                { 0x14004d02bc000000UL, 0x0b009d02bc000000UL, 0x01004d02bc000000UL };
            for (var girl = 0; girl < 3; girl++)
            {
                for (var kind = 1; kind <= 3; kind++)
                {
                    for (uint distance = 0; distance < 3; distance++)
                    {
                        var expected = expectedOpening[girl * 3 + kind - 1];
                        if (kind == 1) expected -= 2 - distance;
                        Check(LovePlusLoverTravelOvernight.OpeningToken(girl, kind, distance) == expected,
                            "Opening token");
                    }
                }
                Check(LovePlusLoverTravelOvernight.ReactionToken(girl, 5) == expectedLastReaction[girl],
                    "Closing token");
            }

            var clock = new DateTime(2026, 11, 19, 23, 0, 0);
            var saveState = new ScenarioGameState();
            saveState.WriteU8Flag(0x0400083e, 0x80);
            var state = ScenarioGameState.FromSnapshot(saveState.CaptureSnapshot());
            var room = CreateRoom(state);
            Check(room.Begin(clock) == expectedOpening[3] - 2 &&
                state.ReadU8Flag(0x0400083e) == 0x81 &&
                saveState.ReadU8Flag(0x0400083e) == 0x80, "First entry writes private travel state");
            Check(room.Begin(clock) == 0 && CreateRoom(state).Begin(clock.AddHours(2)) == 0,
                "Reopening preserves the original entry bit");

            Check(room.AdvanceClock(clock.AddMinutes(5)).Status == 8 && room.Phase == 1, "Inactivity room transition");
            room.ChangePhase(0, clock);
            var first = room.ApplyTouch(0, LovePlusLoverTravelOvernight.TouchGesture.Tap, clock);
            var second = room.ApplyTouch(0, LovePlusLoverTravelOvernight.TouchGesture.Drag, clock);
            room.ApplyTouch(0, LovePlusLoverTravelOvernight.TouchGesture.Hold, clock);
            var pointsBeforeRepeat = state.ReadU8Flag(0x04000840);
            var repeat = room.ApplyTouch(0, LovePlusLoverTravelOvernight.TouchGesture.Tap, clock);
            Check(first.Token == 0x0b03ae0000000000UL && first.ScenarioStatus == 1 &&
                (first.VoiceId == 101 || first.VoiceId == 102) &&
                (second.VoiceId == 101 || second.VoiceId == 102) &&
                first.VoiceId != second.VoiceId, "Voice mask, token and history");
            Check(repeat.Rating == LovePlusLoverTravelOvernight.TouchRating.Repeated &&
                state.ReadU8Flag(0x04000840) == Math.Max(0, (int)pointsBeforeRepeat - 20),
                "Fourth repeated touch subtracts points");
            state.WriteU8Flag(0x04000842, 255);
            state.WriteU8Flag(0x04000843, 19);
            room.ApplyTouch(1, LovePlusLoverTravelOvernight.TouchGesture.Tap, clock);
            Check(state.ReadU8Flag(0x04000842) == 128 && state.ReadU8Flag(0x04000843) == 9,
                "Original region-counter rebalance");

            state.WriteU8Flag(0x04000840, 60);
            room.ObserveChildCompleted(clock);
            Check(room.Hearts == 3 && room.TrySelectReaction() == 0, "Threshold rejects three hearts");
            state.WriteU8Flag(0x04000840, 61);
            state.WriteU8Flag(0x04000841, 128);
            Check(room.TrySelectReaction() == 0, "Reaction gating requires a completed child");
            room.ObserveChildCompleted(clock);
            var reaction = room.TrySelectReaction();
            Check(reaction == 0x0b004d025a000000UL && state.ReadU8Flag(0x04000841) == 0 &&
                state.ReadU8Flag(0x04000842) == 128 && (state.ReadU8Flag(0x0400083e) & 0x20) != 0,
                "First-index tie and winning category write");
            Check(room.TrySelectReaction() == 0 && !room.CompleteReaction(reaction + 1, clock) &&
                room.CompleteReaction(reaction, clock) && !room.CompleteReaction(reaction, clock) &&
                room.Hearts == 0 && room.CompletedReactions == 1 && room.Phase == 6,
                "Reaction completion identity and cooldown");
            room.AdvanceClock(clock.AddSeconds(599));
            Check(!room.CanTouch && room.Phase == 6, "Cooldown has not expired");
            Check(room.AdvanceClock(clock.AddSeconds(600)).Status == 8 && room.CanTouch &&
                room.Phase == 4 && room.FutonDistance == 2, "Cooldown, room phase and inverse futon table");
            state.WriteU8Flag(0x0400083f, 3);
            state.WriteU8Flag(0x04000840, 221);
            room.ObserveChildCompleted(clock);
            Check(room.TrySelectReaction() == expectedLastReaction[1], "Rinko final branch");
        }

        private static void VerifyTouchInput()
        {
            var input = new LovePlusOvernightTouchInput();
            input.Begin(2, 0, 0);
            input.Sample(3, 0, 1, .75f, out _);
            var tap = input.Release();
            Check(tap?.Region == 3 && tap?.Gesture == LovePlusLoverTravelOvernight.TouchGesture.Tap &&
                !input.Release().HasValue, "Release consumes the last valid part once");

            input.Begin(2, 0, 0);
            Check(!input.Sample(2, 2, 2, .5f, out var sound).HasValue && !sound, "Same-part dead zone");
            var hold = input.Sample(2, 1, 4, .5f, out sound);
            Check(hold?.Gesture == LovePlusLoverTravelOvernight.TouchGesture.Hold && !sound &&
                !input.Release().HasValue, "Hold completes while pressed and consumes release");

            input.Begin(2, 0, 0);
            Check(!input.Sample(2, 3, 0, .25f, out sound).HasValue && !sound, "First movement sample");
            Check(!input.Sample(2, 6, 0, .25f, out sound).HasValue && sound, "First rub sound");
            Check(!input.Sample(2, 3, 0, .25f, out sound).HasValue && !sound, "Rub sound restarts its timer");
            var drag = input.Sample(2, 0, 0, .25f, out sound);
            Check(drag?.Gesture == LovePlusLoverTravelOvernight.TouchGesture.Drag && sound, "Rub completes while pressed");

            input.Begin(2, 0, 0);
            input.Sample(2, 3, 0, .5f, out _);
            input.Sample(2, 3, 0, .25f, out _);
            Check(input.Sample(2, 6, 0, .5f, out _)?.Gesture == LovePlusLoverTravelOvernight.TouchGesture.Drag,
                "Short still sample does not erase rub progress");

            input.Begin(2, 0, 0);
            Check(input.Sample(2, 9, 40, 1f, out _).HasValue, "Vertical cutoff is inclusive");
            input.Begin(2, 0, 0);
            Check(!input.Sample(2, 9, 41, 1f, out _).HasValue && input.IsPanning && !input.Release().HasValue,
                "Large vertical movement enters pan instead of scoring");
            input.Begin(2, 0, 0);
            Check(input.Sample(2, 10, 41, 1f, out _)?.Gesture == LovePlusLoverTravelOvernight.TouchGesture.Drag,
                "Original horizontal branch bypasses the vertical cutoff");

            input.Begin(-1, 0, 0);
            Check(input.IsPanning && !input.Sample(2, 0, 0, 1f, out _).HasValue && !input.Release().HasValue,
                "Pan contact cannot turn into a body gesture");
            input.Begin(2, 0, 0);
            input.Reset();
            Check(!input.Release().HasValue, "Retired pointer cannot trigger a tap");
        }

        private static LovePlusLoverTravelOvernight CreateRoom(ScenarioGameState state) =>
            new LovePlusLoverTravelOvernight(state, 1, 1, new[]
            {
                new LovePlusLoverTravelOvernight.VoiceRow(101, 1, 1, 0, 1, 2),
                new LovePlusLoverTravelOvernight.VoiceRow(102, 1, 1, 0, 2, 2),
                new LovePlusLoverTravelOvernight.VoiceRow(201, 2, 1, 0, 0, 2),
                new LovePlusLoverTravelOvernight.VoiceRow(301, 1, 1, 0, 8, 2),
                new LovePlusLoverTravelOvernight.VoiceRow(401, 1, 1, 0, 0, 4)
            });

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Overnight rule mismatch: " + name);
        }
    }
}
