using System;
using System.Linq;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamAllSessionSmokeTest
    {
        [MenuItem("LovePlus/Verify All Dream Session Contracts")]
        public static void RunFromCommandLine() { RunAll(); Debug.Log("LOVEPLUS_DREAM_ALL_SESSION_OK"); }

        public static void RunAll()
        {
            VerifyMicrophoneRetry(0x1400560000000000UL, 454, 88);
            VerifyMicrophoneRetry(0x01005601f4000000UL, 454, 88);
            VerifyMicrophoneRetry(LovePlusDreamSession.NeneBathToken, 451, 20);
            foreach (var outcome in new[] { 3u, 4u, 5u }) VerifyHeart(outcome);
            VerifySlotsAndSelectors();
            VerifyOmiaiTouch();
            VerifyPauseDoesNotReleaseGesture();
            VerifyLifecycle();
        }

        private static void VerifyMicrophoneRetry(ulong token, uint command, uint expected)
        {
            using var session = New(token);
            session.Execute(452, Array.Empty<uint>()); session.Execute(453, Array.Empty<uint>());
            Require(session.Execute(command, Array.Empty<uint>()).ReturnValue == 0, "quiet query");
            session.SubmitMicrophoneLevel(0);
            var polls = session.SpeechPollsRemaining; var attempts = session.SpeechAttempt;
            var uiEpisode = session.TextInputAttempt;
            for (var i = 0; i < 200; i++) Require(session.Execute(command, Array.Empty<uint>()).ReturnValue == 0,
                "mic override does not synthesize ASR timeout99");
            Require(session.CanRetryTextInput, "quiet query can be reopened by user");
            session.RequestTextInputAgain();
            Require(session.TextInputAttempt == uiEpisode + 1 && session.SpeechAttempt == attempts &&
                session.SpeechPollsRemaining == polls, "UI retry does not reset native capture or polling counters");
            session.SubmitMicrophoneLevel(20);
            Require(session.Execute(command, Array.Empty<uint>()).ReturnValue == expected && !session.CanRetryTextInput,
                "later explicit blow succeeds through original comparison");
            session.Execute(455, Array.Empty<uint>());
            Require(!session.CanRetryTextInput && !session.MicrophoneInputRequested, "quit closes retry");
        }

        private static void VerifyHeart(uint expected)
        {
            using var session = New(LovePlusDreamSession.ManakaHeartToken);
            uint result = 0;
            for (var poll = 0; poll < 150 && session.HeartRounds <= 5; poll++)
            {
                if (session.HeartInputRequested)
                {
                    // 394474 has no hit pane for center index4.
                    var parts = Enumerable.Range(0, 9).Where(i => i != 4);
                    var positive = expected == 3 || expected == 4 && session.HeartRounds < 3;
                    var part = positive ? parts.OrderBy(i => session.HeartValues[i]).First() :
                        parts.OrderByDescending(i => session.HeartValues[i]).First();
                    session.SubmitHeartPart(part);
                }
                result = session.Execute(443, Array.Empty<uint>()).ReturnValue;
                if (result >= 3) break;
            }
            Require(result == expected && session.HeartRounds == 5, "native five-round heart outcome " + expected);
        }

        private static void VerifySlotsAndSelectors()
        {
            using var chorus = New(0x01005600c8000000UL);
            chorus.Execute(459, new uint[] { 2 }); chorus.SetVoicePlaying(true);
            chorus.Execute(440, new uint[] { 2, 1 }); chorus.Execute(441, new uint[] { 2, 1 });
            ExpectUnsupported(() => chorus.Execute(440, new uint[] { 3, 0 }));
            ExpectUnsupported(() => chorus.Execute(441, new uint[] { 2, 2 }));
            using var barber = New(0x0100560320000000UL);
            for (uint i = 0; i < 4; i++) barber.Execute(450, new[] { i });
            ExpectUnsupported(() => barber.Execute(450, new uint[] { 4 }));
            using var empty = New(0x0b00560064000000UL);
            for (uint i = 0; i < 4; i++) empty.Execute(459, new[] { i });
            Require(empty.Execute(459, new uint[] { 4 }).ReturnValue == 1 && !empty.MouthRequested,
                "missing mouth slot leaves the existing layers untouched");
            ExpectUnsupported(() => empty.Execute(441, new uint[] { 0, 0 }));
            using var robot = New(0x0b002a0258000000UL);
            robot.Execute(450, new uint[] { uint.MaxValue });
            ExpectUnsupported(() => robot.Execute(450, new uint[] { 99 }));
        }

        private static void VerifyOmiaiTouch()
        {
            using var session = New(0x1400560190000000UL);
            session.Execute(452, Array.Empty<uint>()); session.Execute(453, Array.Empty<uint>());
            session.SubmitPointerBegin(10000, 10000); session.Advance(1.0 / 60);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 0, "omiai outside touch rejects");
            session.SubmitPointerMove(218, 67); session.Advance(1.0 / 60);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 66, "omiai authored held-touch result");
            session.Advance(1.0 / 60);
            for (var frame = 0; frame < 15; frame++)
            {
                Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 0, "omiai15frame rearm");
                session.Advance(1.0 / 60);
            }
            session.Advance(1.0 / 60);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 66, "held touch can rearm");
            session.SubmitPointerEnd(218, 67); session.ResetTransientInput(); session.Advance(1.0 / 60);
            Require(session.Execute(454, Array.Empty<uint>()).ReturnValue == 0, "pause removes stale touch alternative");
        }

        private static void VerifyPauseDoesNotReleaseGesture()
        {
            const ulong token = 0x0b005600c8000000UL;
            var view = new DreamAllPlaybackSmokeTest.ControlledPresentation { Token = token };
            using var session = new LovePlusDreamSession(token, view, 1234);
            session.Execute(439, Array.Empty<uint>());
            var wait = session.CreateAllWaitTicket();
            session.SubmitPointerBegin(-100, 0); session.SubmitPointerMove(100, 0);
            session.ResetTransientInput();
            view.Advance(1); session.Advance(1);
            Require(session.SwipeRequested && !session.IsComplete(wait), "pause cancels pointer without completing swipe");
            session.SubmitPointerEnd(100, 0);
            Require(session.SwipeRequested, "stale finger-up after pause is not a valid release");
            session.SubmitPointerBegin(-100, 0); session.SubmitPointerMove(100, 0); session.SubmitPointerEnd(100, 0);
            view.Advance(1); session.Advance(1);
            Require(!session.SwipeRequested && session.IsComplete(wait), "fresh post-pause swipe completes genuine barrier");
        }

        private static void VerifyLifecycle()
        {
            var catalog = JsonConvert.DeserializeObject<LovePlusDreamGalleryCatalogDocument>(File.ReadAllText(
                "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/catalog.json"));
            Require(catalog.entries.Length == 60 && catalog.entries.All(e => LovePlusDreamSession.SupportsToken(e.Token)),
                "sixty native profiles");
            foreach (var profile in catalog.entries)
            for (var repeat = 0; repeat < 2; repeat++)
            {
                var session = New(profile.Token);
                var timer = session.Execute(447, new uint[] { 1000 }).Ticket;
                var wait = session.CreateAllWaitTicket();
                Require(!session.IsComplete(timer) && !session.IsComplete(wait), "live barriers await clock");
                ExpectUnsupported(() => session.Execute(999, Array.Empty<uint>()));
                session.Dispose(); session.Dispose();
                Require(session.IsComplete(timer) && session.IsComplete(wait) && !session.TouchEnabled &&
                    !session.SpeechListening && !session.MouthRequested && !session.IsBusy, "cancel/fault cleanup " + profile.Token);
            }
        }

        private static LovePlusDreamSession New(ulong token) =>
            new LovePlusDreamSession(token, new DreamAllPlaybackSmokeTest.ControlledPresentation(), 1234);
        private static void ExpectUnsupported(Action action)
        {
            try { action(); } catch (NotSupportedException) { return; }
            throw new InvalidOperationException("Unverified command or operand silently accepted");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("All-dream session smoke: " + message); }
    }
}
