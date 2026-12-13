using System;
using System.Collections.Generic;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    //Pointer samples at actual currently rendered collision regions. This
    //fixture never writes a gauge, score, result, relationship or script state.
    internal sealed class LovePlusRenewalUiInputDriver
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly LovePlusDemoBootstrap demo;
        private readonly Action<string> capture;
        private readonly bool preferRomanticScoringRegions;
        private static readonly byte[] RomanticRegions = { 1, 2, 12, 9, 3, 6 };
        private readonly Dictionary<byte, List<Vector2>> positions = new Dictionary<byte, List<Vector2>>();
        private object owner;
        private bool held;
        private Vector2 lastPoint;
        private int regionIndex, lastKissState = -1;
        private double heldSeconds, releaseSeconds, kissSeconds;
        private float gauge, probeGauge, remaining;
        public int Accepted { get; private set; }
        public int TouchStages { get; private set; }
        public int RomanticStages { get; private set; }
        public int KissStages { get; private set; }
        public int GoodCountTotal { get; private set; }
        public int BadCountTotal { get; private set; }
        public int KissAttemptsTotal { get; private set; }
        public int SuccessfulKissStages { get; private set; }
        internal static bool HasSuccessfulKiss(LovePlusRenewalTutorialKissSession kiss)
        {
            if (kiss == null || kiss.AttemptCount == 0) return false;
            // Matching but mistimed judgements increment GoodCount, not Score.
            // Ordinary chains retain positive-round evidence after Score resets;
            // their later native milestone rewards do not erase that evidence.
            if (kiss.IsTutorial)
                return kiss.Feedback == 0 && kiss.TutorialResult == 0 && kiss.Score > 0;
            return kiss.Score > 0 || kiss.ChainCount > 0 || kiss.HighestMode > 0;
        }
        public LovePlusRenewalUiInputDriver(LovePlusDemoBootstrap demo, Action<string> capture,
            bool preferRomanticScoringRegions = false)
        {
            this.demo = demo;
            this.capture = capture;
            this.preferRomanticScoringRegions = preferRomanticScoringRegions;
        }
        private T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);

        public void Tick()
        {
            var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
            var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
            if (input == null || !input.Active || host == null) return;
            input.SetEditorSamples(true);
            var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
            var romantic = Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic");
            var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            var current = (object)touch ?? romantic ?? (object)kiss;
            if (!ReferenceEquals(owner, current))
            {
                owner = current; held = false; positions.Clear(); regionIndex = 0; lastKissState = -1;
                heldSeconds = releaseSeconds = kissSeconds = 0;
                gauge = probeGauge = romantic?.Gauge ?? 0; remaining = romantic?.RemainingSeconds ?? 0;
                if (touch != null) { TouchStages++; touch.AcceptedInput += () => Accepted++; capture("study-touch-" + TouchStages); }
                if (romantic != null) { RomanticStages++; romantic.AcceptedInput += () => Accepted++; capture("study-romantic-" + RomanticStages); }
                if (kiss != null)
                {
                    KissStages++; kiss.AcceptedInput += () => Accepted++;
                    kiss.Finished += result =>
                    {
                        GoodCountTotal += kiss.GoodCount; BadCountTotal += kiss.BadCount;
                        KissAttemptsTotal += kiss.AttemptCount;
                        if (HasSuccessfulKiss(kiss)) SuccessfulKissStages++;
                    };
                    capture("study-kiss-" + KissStages);
                }
                input.FeedEditorSample(false, false, lastPoint); return;
            }
            var busy = (bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(demo);
            bool press = false; byte region = 1;
            if (Get<string>("loverRenewalInputOwner") == null)
                press = false; //Wait for the script's reward; do not start an unrelated dialogue interrupt.
            else if (touch != null)
            {
                region = new byte[] { 1, 2, 3, 6, 9 }[touch.Snapshot.Attempts % 5];
                press = touch.AcceptsInput && host.PersonEyes == 0 && !held && !busy;
            }
            else if (romantic != null)
            {
                var elapsed = remaining - romantic.RemainingSeconds;
                region = RomanticRegions[regionIndex % RomanticRegions.Length];
                if (held && elapsed > 0)
                {
                    heldSeconds += elapsed;
                    var shouldSwitch = preferRomanticScoringRegions
                        ? romantic.StrokeGainPreview(region, .125f) == 0
                        : heldSeconds >= 4 || heldSeconds >= 1 && romantic.Gauge - probeGauge < heldSeconds * 2;
                    if (shouldSwitch || romantic.Gauge < gauge)
                    { regionIndex++; releaseSeconds = .9; heldSeconds = 0; }
                }
                if (elapsed > 0) { gauge = romantic.Gauge; remaining = romantic.RemainingSeconds; }
                // Use the read-only preview to spend the retail 60 seconds on
                // actually reachable, high-yield regions. All gains still come
                // from moving pointer samples through the normal hit resolver.
                if (preferRomanticScoringRegions && !held && releaseSeconds <= 0 && romantic.Kisses == 0)
                    for (var i = 0; i < RomanticRegions.Length; i++)
                    {
                        var index = (regionIndex + i) % RomanticRegions.Length;
                        var candidate = RomanticRegions[index];
                        if (romantic.StrokeGainPreview(candidate, .125f) != 2 ||
                            !TryFindPoint(input, candidate, false, out _)) continue;
                        regionIndex = index;
                        break;
                    }
                region = RomanticRegions[regionIndex % RomanticRegions.Length];
                if (releaseSeconds > 0) releaseSeconds -= elapsed; else press = romantic.Kisses == 0;
                if (press && !held) { probeGauge = romantic.Gauge; heldSeconds = 0; }
            }
            else if (kiss != null)
            {
                if (kiss.NativeState == 1 && lastKissState != 1) kissSeconds = 0;
                lastKissState = kiss.NativeState;
                if (kiss.AcceptingInput && !busy) kissSeconds += Time.unscaledDeltaTime;
                region = new byte[] { 1, 10, 11, 3, 3 }[kiss.Cue];
                press = kiss.AcceptingInput && kissSeconds >= (kiss.Cue == 4 ? 2.6 : 4.6) && (kiss.Cue == 4 || !held);
            }
            var point = lastPoint;
            if (press && !TryFindPoint(input, region, romantic != null && held, out point))
            {
                if (romantic != null) regionIndex++;
                var alternative = kiss == null ? (byte)0 : region == 1 ? (byte)2 : region == 10 ? (byte)12 : region == 11 ? (byte)13 : (byte)4;
                press = alternative != 0 && TryFindPoint(input, alternative, false, out point);
                if (!press) point = lastPoint;
            }
            input.FeedEditorSample(press, !press && held, point); held = press; lastPoint = point;
        }

        private bool TryFindPoint(UnityRenewalSkinshipInput input, byte region, bool moving, out Vector2 result)
        {
            var rect = Get<Camera>("worldCamera").pixelRect;
            var cameraController = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var romanticViewport = cameraController != null
                ? cameraController.ProjectedOriginalCharacterViewport()
                : rect;
            bool Usable(Vector2 point)
            {
                var delta = point - lastPoint;
                var movement = new Vector2(
                    delta.x * 240 / romanticViewport.width,
                    delta.y * 320 / romanticViewport.height).sqrMagnitude;
                return (!moving || movement > 9) && input.ResolveEditorRegion(point) == region;
            }
            if (!positions.TryGetValue(region, out var cached)) positions[region] = cached = new List<Vector2>();
            foreach (var point in cached) if (Usable(point)) { result = point; return true; }
            for (var y = rect.yMin + 4; y < rect.yMax; y += 8)
            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
            {
                var point = new Vector2(x, y); if (!Usable(point)) continue;
                if (cached.Count == 32) cached.RemoveAt(0); cached.Add(point); result = point; return true;
            }
            result = lastPoint; return false;
        }
    }
}
