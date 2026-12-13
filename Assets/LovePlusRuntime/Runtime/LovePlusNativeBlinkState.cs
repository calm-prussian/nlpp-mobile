using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // Eyelid owner 0x223f28, 0x223a5c and 0x223b40. The manager's gaze
    // switch requests this blink; 0x725880 reads its weight, not body blending.
    public sealed class LovePlusNativeBlinkState
    {
        private sealed class Document
        {
            public string schema;
            public int[] pairs, intervals;
            public float default_period;
        }
        private static Document data;
        private uint face = 64;
        private int pair = 9;
        private uint pendingActiveFace;
        public int Pair => pair;
        public uint? ActiveFace { get; private set; }
        public int Phase { get; private set; }
        public int Remaining { get; private set; }
        public int HoldRemaining { get; private set; }
        public int Cycle { get; private set; }
        public float Period { get; private set; }
        public float Elapsed { get; private set; }
        public float Weight { get; private set; }
        public bool Pending { get; private set; }
        public bool Requested, HoldClosed, Disabled;
        public int CompletedCount { get; private set; }

        // Native 0x220a8c (called from 0x224894 before 0x224164 blink tick):
        // Exact body-motion resource ID -> inclusive [start, end] frame windows
        // (uint.MaxValue = unbounded) that force HoldClosed = true, Disabled = false, Requested = true.
        private static readonly System.Collections.Generic.Dictionary<uint, (uint Start, uint End)[]> BodyMotionClosedEyeWindows =
            new System.Collections.Generic.Dictionary<uint, (uint Start, uint End)[]>
            {
                { 0x0b100001u, new[] { (20u, 90u) } },
                { 0x0b110001u, new[] { (15u, 55u) } },
                { 0x0b120001u, new[] { (25u, 70u) } },
                { 0x0b160001u, new[] { (380u, 411u) } },
                { 0x0b160002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b170001u, new[] { (330u, 402u) } },
                { 0x0b170002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b180001u, new[] { (335u, 400u) } },
                { 0x0b180002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b190001u, new[] { (0u, 30u) } },
                { 0x0b1a0001u, new[] { (175u, 257u) } },
                { 0x0b1a0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b1b0001u, new[] { (215u, 225u) } },
                { 0x0b1b0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b1c0001u, new[] { (260u, 284u) } },
                { 0x0b1c0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b1d0001u, new[] { (175u, 257u) } },
                { 0x0b1e0001u, new[] { (220u, 246u) } },
                { 0x0b1e0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b1f0001u, new[] { (235u, 263u) } },
                { 0x0b1f0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b200001u, new[] { (240u, 278u) } },
                { 0x0b200002u, new[] { (0u, uint.MaxValue) } },
                { 0x0b210001u, new[] { (0u, 35u) } },
                { 0x0b360001u, new[] { (0u, 24u), (100u, 180u), (225u, uint.MaxValue) } },
                { 0x0b380001u, new[] { (0u, 95u), (285u, 391u) } },
                { 0x0b3a0001u, new[] { (0u, 59u), (340u, 413u) } },
                { 0x0da90001u, new[] { (468u, 519u) } },
                { 0x0da90002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dab0001u, new[] { (480u, 548u) } },
                { 0x0dab0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dad0001u, new[] { (480u, 559u) } },
                { 0x0dad0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0daf0001u, new[] { (300u, 369u) } },
                { 0x0daf0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0db20001u, new[] { (300u, 385u) } },
                { 0x0db90001u, new[] { (110u, 190u) } },
                { 0x0db90002u, new[] { (0u, uint.MaxValue) } },
                { 0x0db90003u, new[] { (332u, 400u) } },
                { 0x0dbb0001u, new[] { (16u, 81u) } },
                { 0x0dbb0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dbb0003u, new[] { (213u, 235u) } },
                { 0x0dbc0001u, new[] { (32u, 99u) } },
                { 0x0dbc0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dbc0003u, new[] { (211u, 230u) } },
                { 0x0dbd0001u, new[] { (32u, 98u) } },
                { 0x0dbd0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dbd0003u, new[] { (211u, 230u) } },
                { 0x0dbe0001u, new[] { (30u, 99u) } },
                { 0x0dbe0002u, new[] { (0u, uint.MaxValue) } },
                { 0x0dbe0003u, new[] { (201u, 235u) } },
                { 0x0dbf0001u, new[] { (0u, uint.MaxValue) } },
                { 0x0dc00001u, new[] { (15u, 83u) } },
                { 0x0dc10001u, new[] { (10u, 80u) } },
                { 0x0dc20001u, new[] { (15u, 90u) } },
                { 0x0dc30001u, new[] { (15u, 90u) } },
            };

        public static bool IsBodyMotionClosedEyeFrame(uint nativeResourceId, uint frame)
        {
            if (nativeResourceId == 0 || !BodyMotionClosedEyeWindows.TryGetValue(nativeResourceId, out var windows))
                return false;
            for (var index = 0; index < windows.Length; index++)
            {
                if (frame >= windows[index].Start && frame <= windows[index].End)
                    return true;
            }
            return false;
        }

        public void ApplyBodyMotionClosedEyeWindow(uint nativeResourceId, float bodyFrame)
        {
            var frame = bodyFrame <= 0f ? 0u : (uint)bodyFrame;
            if (IsBodyMotionClosedEyeFrame(nativeResourceId, frame))
            {
                HoldClosed = true;
                Disabled = false;
                Requested = true;
            }
            else
            {
                HoldClosed = false;
            }
        }

        // Native 0x223ddc..0x223ef0 -> 0x6a0f64(0x8c014c) -> 0x6b4900(op 10, TEV Constant 4).
        // Applies only to Manaka (storyGirl 0) and Nene (storyGirl 2); skipped when pair >= 8 or Pending.
        public int? HighlightState
        {
            get
            {
                if (pair >= 8 || Pending) return null;
                if (pair == 7 || (pair != 2 && Weight <= 0.1f)) return 0;
                return Weight <= 0.5f ? 1 : 2;
            }
        }

        public static Vector4 HighlightConstant(int state)
        {
            // 0x752238 initializes 0x8c014c to 0.7f per RGB channel; 0x6a0f64 truncates 0.7f * 255 = 178.5f to 178.
            const float value = 178f / 255f;
            if (state == 0) return new Vector4(value, 0f, 0f, 1f);
            if (state == 1) return new Vector4(0f, value, 0f, 1f);
            if (state == 2) return new Vector4(0f, 0f, value, 1f);
            throw new ArgumentOutOfRangeException(nameof(state));
        }

        public LovePlusNativeBlinkState()
        {
            if (data != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeBlink");
            data = asset == null ? null : JsonConvert.DeserializeObject<Document>(asset.text);
            if (data?.schema != "loveplus-native-blink-v1" || data.pairs?.Length != 64 || data.intervals?.Length != 10)
                throw new InvalidDataException("Original eyelid timing table is missing.");
        }

        public void SetFace(uint selector)
        {
            if (selector >= 64) return;
            face = selector;
            SelectPair(data.pairs[selector], selector);
        }

        // 0x1fc2e8 ->0x22484c ->0x223a5c directly selects an eyelid
        // resource pair, bypassing the composite face channel mask. The
        // original face selector remains the blink timing/hold owner.
        public void SetPair(int next, float? milliseconds = null)
        {
            if (next == pair || next < 0 || next >= 8) return;
            var representative = Array.IndexOf(data.pairs, next);
            if (representative < 0) throw new InvalidDataException("Native eyelid pair has no face resource mapping.");
            SelectPair(next, (uint)representative);
            if (milliseconds.HasValue) Period = milliseconds.Value;
        }

        private void SelectPair(int next, uint representative)
        {
            if (next == pair || next < 0 || next >= 8) return;
            pendingActiveFace = representative;
            if (pair >= 8) ActiveFace = representative;
            else Pending = true;
            pair = next;
            Period = data.default_period;
        }

        public void Tick(float milliseconds, Func<int, int> random = null)
        {
            if (pair >= 8) return;
            if (Phase == 0)
            {
                if (Remaining >= 0 && !Pending && !Requested)
                {
                    if (!Disabled) Remaining = unchecked((short)(int)(Remaining - (face == 24 ? 2 : 1) * milliseconds));
                }
                else
                {
                    Remaining = data.intervals[Cycle];
                    HoldRemaining = face == 26 && Cycle != 0 && Cycle != 3 && Cycle != 6 && Cycle != 7 ?
                        (random ?? LovePlus.Scenario.LovePlusNativePresentationRandom.Next)(2000) + 3000 : 0;
                    Elapsed = 0;
                    Phase = 1;
                    Cycle = (Cycle + 1) % 10;
                }
            }
            else if (Phase == 1)
            {
                Elapsed += milliseconds;
                if (Elapsed < Period) Weight = Elapsed / Period;
                else
                {
                    Weight = 1;
                    Requested = false;
                    if (!HoldClosed)
                    {
                        Elapsed = 0;
                        Phase = HoldRemaining == 0 ? 2 : 10;
                        if (Pending) { ActiveFace = pendingActiveFace; Pending = false; }
                    }
                }
            }
            else if (Phase == 2)
            {
                Elapsed += milliseconds;
                if (Elapsed < Period) Weight = 1 - Elapsed / (Period * 2);
                else
                {
                    Elapsed = Weight = 0;
                    Phase = 0;
                    CompletedCount++;
                }
            }
            else if (Phase == 10)
            {
                if (HoldRemaining < 1) { Phase = 2; HoldRemaining = 0; }
                else HoldRemaining = unchecked((short)(HoldRemaining - (short)(int)milliseconds));
            }
        }
    }
}
