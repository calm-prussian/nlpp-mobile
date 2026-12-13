using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // Original1866d8 priority and emotion decisions after geometric observation.
    // The observation bytes remain separate from physical text/audio input.
    public sealed class LovePlusPhotographyDecision
    {
        public readonly byte[] Flags = new byte[0x22]; // +48..+69
        public readonly Dictionary<int, float> Timers = new Dictionary<int, float>();
        public int Girl, Pose, CurrentAction, NextAction;
        public bool Suspended, AudioBusy, RecognizerPresent, CameraAutoDetect;
        public byte RecognizedEvent;
        public bool SustainedAmplitude, EventFifteenWithAmplitude, ShutterChance;
        public bool DetectionChance, ReactionFlag;
        public float Cooldown, CameraY;
        public bool GlobalAware, GlobalRecognition;
        public readonly List<int> EmotionChanges = new List<int>();
        private bool B(int offset) => Flags[offset - 0x48] != 0;
        private bool One(int offset) => Flags[offset - 0x48] == 1;
        private byte Awareness { get => Flags[0]; set => Flags[0] = value; }
        private float T(int offset) => Timers.TryGetValue(offset, out var value) ? value : 0;
        private void Set(int offset, float value) => Timers[offset] = value;
        private void Queue(int action) => NextAction = action + (Pose == 6 || Pose == 7 ? 0 : 1000);
        private void Delta(int delta) => EmotionChanges.Add(delta);

        public void Advance(float seconds)
        {
            EmotionChanges.Clear();
            GlobalAware = Awareness == 2;
            if (B(0x4a) && Awareness != 2) Awareness = 1;
            if (T(0x7c) >= 8 && Awareness != 0) Awareness = 0;
            GlobalRecognition = false;
            if (AudioBusy || Suspended) return;
            var current = CurrentAction;
            var idle = current == 20 || current == 40 || current == 110 || current == 120;
            var special = current == 500 || current == 600;
            var holding = current == 160 || current == 170 || current == 180 || current == 190 || current == 90;
            GlobalRecognition = RecognizerPresent && (Cooldown <= 0 || current == 150);
            if (LovePlusPhotographySpeechPriority.TrySelect(Girl, Pose, current, Cooldown,
                RecognizerPresent, RecognizedEvent, EventFifteenWithAmplitude, SustainedAmplitude,
                false, false, out var speech))
            { NextAction = speech; FinishInactivity(seconds); return; }
            if (idle)
            {
                var desired = Awareness == 2 ? (One(0x4a) ? 110 : 120) : (One(0x4a) ? 40 : 20);
                if (current != desired)
                { Delta(0); Set(0x88, 0); Set(0x90, 6); Queue(desired); FinishInactivity(seconds); return; }
            }
            if (Cooldown <= 0 && current != 30 && Awareness != 2 && !B(0x4a) && One(0x62))
            { Delta(-1); Queue(30); FinishInactivity(seconds); return; }
            if (current == 30 && Awareness != 2 && One(0x4a))
            { Queue(80); FinishInactivity(seconds); return; }
            if (!special && current != 10 && Awareness != 2 &&
                (One(0x4a) || !B(0x4a) && CameraAutoDetect && DetectionChance) && One(0x52))
            { Delta(0); Awareness = 2; Set(0x7c, 0); Queue(10); FinishInactivity(seconds); return; }
            if (Cooldown <= 0 && current != 130 && Awareness == 2 && !B(0x4a) && One(0x63))
            { Awareness = 0; Queue(130); FinishInactivity(seconds); return; }
            if (!special && Awareness == 2 && One(0x52) && ShutterChance && !B(0x55) && One(0x54))
            {
                if (current != 210 && !B(0x4a))
                { Delta(0); Queue(210); FinishInactivity(seconds); return; }
                if (current != 200 && One(0x4a))
                { Delta(8); Queue(200); FinishInactivity(seconds); return; }
                if (current != 220 && One(0x4a) && One(0x4c))
                { Delta(16); Queue(220); FinishInactivity(seconds); return; }
            }
            if (Cooldown <= 0 && !special && !holding && current != 10 && current != 140 &&
                Awareness == 2 && One(0x4a) && One(0x52) && One(0x56) && !B(0x58))
            { Delta(8); Queue(140); FinishInactivity(seconds); return; }
            if (!special)
            {
                if ((Cooldown <= 0 || current == 140) && !holding && current != 150 &&
                    Awareness == 2 && One(0x4a) && One(0x52) && One(0x58))
                { Set(0x94, 0); Queue(150); FinishInactivity(seconds); return; }
                if (current != 160 && Awareness == 2 && One(0x4a) && One(0x52) && One(0x5a) && !B(0x5c))
                { Delta(0); Queue(160); if (ReactionFlag) { Suspended = true; Queue(460); } FinishInactivity(seconds); return; }
                if (current != 170 && Awareness == 2 && One(0x4a) && One(0x52) && One(0x5c))
                { Set(0x98, 0); Queue(170); if (ReactionFlag) { Suspended = true; Queue(470); } FinishInactivity(seconds); return; }
                var closePose = Pose == 6 || Pose == 7;
                if (current != 600 && ((!closePose && CameraY <= 60) || (closePose && One(0x4a) && CameraY <= 40)))
                { Delta(-16); Set(0xa0, 0); Queue(600); if (ReactionFlag) { Suspended = true; Queue(480); } FinishInactivity(seconds); return; }
                if (current != 180 && Awareness == 2 && (!closePose || One(0x4a)) &&
                    One(0x52) && One(0x5e) && !B(0x60))
                { Delta(0); Queue(180); if (ReactionFlag) { Suspended = true; Queue(480); } FinishInactivity(seconds); return; }
                if (current != 190 && Awareness == 2 && (!closePose || One(0x4a)) && One(0x52) && One(0x60))
                { Set(0x9c, 0); Queue(190); if (ReactionFlag) { Suspended = true; Queue(490); } FinishInactivity(seconds); return; }
                if (NearlyZero(T(0x8c)) && current != 90 && One(0x4a) && !B(0x52) && One(0x67))
                { Delta(0); Set(0x84, 0); Set(0x8c, 5); Queue(90); FinishInactivity(seconds); return; }
            }
            if (idle && NearlyZero(T(0x90)) && current != 100 && Awareness != 2 && One(0x68))
            { Set(0x88, 0); Set(0x90, 6); Queue(100); FinishInactivity(seconds); return; }
            if ((current == 140 || current == 150 || current == 160 || current == 170 || current == 180 || current == 190) &&
                (!One(0x52) || !One(0x56) && !One(0x5a) && !One(0x5e))) Queue(900);
            if (current == 150) RepeatedDelta(0x94, 1, seconds);
            else if (current == 170) RepeatedDelta(0x98, -1, seconds);
            else if (current == 190) RepeatedDelta(0x9c, -1, seconds);
            else if (current == 600) RepeatedDelta(0xa0, -8, seconds);
            FinishInactivity(seconds);
        }
        private void RepeatedDelta(int offset, int delta, float seconds)
        {
            var value = F(seconds + T(offset)); Set(offset, value);
            if (value >= 1) { Delta(delta); Set(offset, 0); }
        }
        private void FinishInactivity(float seconds)
        {
            if (B(0x62))
            {
                var value = F(seconds + T(0xa4)); Set(0xa4, value);
                if (value < 1) return;
                Delta(-1);
            }
            Set(0xa4, 0);
        }
        private static bool NearlyZero(float value) => Math.Abs(value) <= F(F(Math.Abs(value) + 1) * 1.1920929e-7f);
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
