using System;

namespace LovePlus.Scenario
{
    // Per-girl native continuations retain three distinct model observations.
    // LoopPhase is725238; Completed is1fca4c(0); CyclicOwner is725174.
    public static class LovePlusPhotographyActionWait
    {
        // 001b78b4 / 001a0ac4 / 00189f64 startle 330->331 (bank +0x8d2*4=9032),
        // wind-blow 380->381 (bank +0xa5a*4=10600) & recovery 381->382 (bank +0xabc*4=10992),
        // close-range 502->503 (bank +0xf54*4=15696) & 503->504 (bank +0xfb6*4=16088).
        private const int Startle330BankOffset = 9032;
        private const int Wind380BankOffset = 10600;
        private const int Wind381BankOffset = 10992;
        private const int CloseRange502BankOffset = 15696;
        private const int CloseRange503BankOffset = 16088;
        private static readonly int[][][] Startle330Voices =
        {
            new[]
            {
                new[] { 10119, 24090, 11739, 6833, 23891, 25169, 25170, 25171 },
                new[] { 11761, 25080, 25037, 7533, 7596, 25169, 25170, 25171 },
                new[] { 11761, 25080, 25037, 7533, 7596, 25169, 25170, 25171 },
                new[] { 6861, 7532, 10183, 7674, 25169, 25170, 25171 },
            },
            new[]
            {
                new[] { 44866, 38291, 38293, 38396, 53192, 53326, 53327, 53328 },
                new[] { 44866, 38291, 38389, 52105, 38288, 53326, 53327, 53328 },
                new[] { 44866, 38291, 38389, 52105, 38288, 53326, 53327, 53328 },
                new[] { 47052, 44923, 38289, 53236, 53326, 53327, 53328 },
            },
            new[]
            {
                new[] { 66733, 66745, 66642, 66567, 76558, 81446, 81447, 81448 },
                new[] { 66640, 66669, 66733, 66643, 66668, 81446, 81447, 81448 },
                new[] { 66640, 66669, 66733, 66643, 66668, 81446, 81447, 81448 },
                new[] { 66673, 66567, 65245, 65296, 81446, 81447, 81448 },
            },
        };
        private static readonly int[][] Wind380Reaction0Voices =
        {
            new[] { 24090, 7719, 6833, 11739 },
            new[] { 53695, 35836, 47053, 34369 },
            new[] { 66669, 66651, 63032, 81330 },
        };
        private static readonly int[][] Wind380OtherVoices =
        {
            new[] { 11761, 8662, 7596, 6833, 23891 },
            new[] { 47053, 34369, 53238, 35057, 53694 },
            new[] { 66733, 66651, 81330, 63032, 66640 },
        };
        private static readonly int[][] Wind381Reaction0Voices =
        {
            new[] { 25054, 25081, 25082, 19036 },
            new[] { 41134, 51477, 37062, 37063 },
            new[] { 81358, 81331, 81359, 80230 },
        };
        private static readonly int[][] Wind381OtherVoices =
        {
            new[] { 25054, 25081, 25082, 25083, 19036 },
            new[] { 53239, 53211, 40291, 38458, 53210 },
            new[] { 81359, 81331, 62474, 66677, 66532 },
        };
        private static readonly int[] Wind381NeneReaction1NormalVoices = { 81331, 62474, 66677, 66532 };
        private static readonly int[][] CloseRange502Entries =
        {
            new[] { 10006, 12, 0, 0, 25000, 21, 0, 0, 25043, 21, 0, 0 },
            new[] { 38238, 12, 0, 0, 53222, 21, 0, 0, 53120, 21, 0, 0 },
            new[] { 66819, 12, 0, 0, 81318, 21, 0, 0, 81321, 21, 0, 0 },
        };
        private static readonly int[][] CloseRange503Entries =
        {
            new[] { 25042, 5, 0, 0 },
            new[] { 53199, 5, 0, 0 },
            new[] { 61647, 5, 0, 0 },
        };

        public readonly struct ModelStatus
        {
            public readonly bool LoopPhase, Completed, CyclicOwner;
            private readonly byte motionReadyMask;
            public bool IsMotion1169Ready => (motionReadyMask & 1) == 0 ? (LoopPhase || Completed || CyclicOwner) : (motionReadyMask & 2) != 0;
            public bool IsMotion1170Ready => (motionReadyMask & 4) == 0 ? (LoopPhase || Completed || CyclicOwner) : (motionReadyMask & 8) != 0;
            public ModelStatus(bool loopPhase, bool completed, bool cyclicOwner)
            { LoopPhase = loopPhase; Completed = completed; CyclicOwner = cyclicOwner; motionReadyMask = 0; }
            public ModelStatus(bool loopPhase, bool completed, bool cyclicOwner, bool motion1169Ready, bool motion1170Ready)
            {
                LoopPhase = loopPhase; Completed = completed; CyclicOwner = cyclicOwner;
                motionReadyMask = (byte)(1 | (motion1169Ready ? 2 : 0) | 4 | (motion1170Ready ? 8 : 0));
            }
        }
        public static LovePlusPhotographyIdle.Output Advance(LovePlusPhotographyIdle.State state,
            int girl, int reaction, int pose, byte awareness, bool headFacing,
            bool turnSide, bool audioBusy, ModelStatus model, bool bodyFacing = false)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (girl < 0 || girl > 2 || reaction < 0 || reaction > 3 || pose < 0 || pose > 9 || awareness > 2)
                throw new ArgumentOutOfRangeException();
            var output = new LovePlusPhotographyIdle.Output();
            var closePose = pose == 6 || pose == 7;
            var bias = closePose ? 0 : 1000;
            var action = state.NextAction - bias;
            if (action == 900)
            {
                state.CurrentAction = 900;
                state.NextAction = Idle(awareness, headFacing) + bias;
                return output;
            }
            if (action == 330)
            {
                state.CurrentAction = 330;
                state.SpeechCooldown = 60f;
                output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(closePose ? 1335 : 36, 1000, 0));
                state.HeadState = 80;
                state.EyeState = 80;
                SelectUniformBank(state, Startle330BankOffset, Startle330Voices[girl][reaction], 6, true, output);
                state.ActionTimer = 3f;
                state.NextAction = 331 + bias;
                return output;
            }
            if (action == 380)
            {
                state.CurrentAction = 380;
                state.SpeechCooldown = 60f;
                if (closePose)
                {
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(1174, 1000, 0));
                }
                else
                {
                    var windMotion = (state.Counter % 2u) == 0u ? 1163 : 1164;
                    state.Counter = unchecked(state.Counter + 1u);
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(windMotion, 1000, 0));
                }
                var windHead = reaction == 3 ? 60 : 10;
                state.HeadState = windHead;
                state.EyeState = windHead;
                SelectUniformBank(state, Wind380BankOffset,
                    reaction == 0 ? Wind380Reaction0Voices[girl] : Wind380OtherVoices[girl],
                    reaction == 0 ? 33 : 30, false, output);
                state.ActionTimer = 1f;
                state.NextAction = 381 + bias;
                return output;
            }
            if (action == 500)
            {
                state.CurrentAction = 500;
                state.SpeechCooldown = 60f;
                output.SetSuspended = true;
                state.ActionTimer = 1f;
                state.NextAction = 501 + bias;
                return output;
            }
            if (action == 502)
            {
                AdvanceCloseFade(state, model.IsMotion1169Ready, 0xce, 1083, output);
            }
            else if (action == 504)
            {
                AdvanceCloseFade(state, model.IsMotion1170Ready, 0xdc, 500, output);
            }
            if (action == 401 || action == 411 || action == 421)
            {
                if (model.LoopPhase || model.Completed || girl == 0 && model.CyclicOwner)
                {
                    var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                        ref state.PreviousMotion, ref state.BaselineDelay, ref state.Counter);
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value, 1000, 0));
                    state.NextAction = action + 8 + bias;
                }
                return output;
            }
            if (state.ActionTimer > 0) return output;
            var any = model.LoopPhase || model.Completed || model.CyclicOwner;
            var ordinary = model.LoopPhase || model.Completed;
            var ready = false;
            switch (action)
            {
                case 19: case 81: ready = true; break;
                case 23:
                    if (closePose && model.LoopPhase)
                    { output.ReleaseMotion = true; state.NextAction = 21; }
                    return output;
                case 32: case 34:
                    if (model.LoopPhase)
                    { output.ReleaseMotion = true; state.ActionTimer = 1; state.NextAction = 35 + bias; }
                    return output;
                case 33:
                    if (model.Completed)
                    {
                        output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(
                            (closePose ? 1333 : 1331) - (turnSide ? 1 : 0), 1000, 0));
                        state.ActionTimer = 1; state.NextAction = 34 + bias;
                    }
                    return output;
                case 35:
                    if (model.Completed)
                    {
                        var motion = LovePlusPhotographyBaseline.Select(pose, awareness, reaction, true,
                            ref state.PreviousMotion, ref state.BaselineDelay, ref state.Counter);
                        output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(motion.Value, 1000, 0));
                        state.HeadState = 70; state.EyeState = 80;
                        state.ActionTimer = state.Counter % 4 + 3;
                        state.Counter = unchecked(state.Counter + 1);
                        state.NextAction = 36 + bias;
                    }
                    return output;
                case 462: case 472: case 482: case 492:
                    if (!audioBusy) state.NextAction = action + 7 + bias;
                    return output;
                case 501:
                    if (audioBusy) return output;
                    state.BodyState = 20;
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(1169, 1000, 0));
                    state.HeadState = 10;
                    state.EyeState = 10;
                    state.CloseFadePhase = 0;
                    state.ActionTimer = 1f;
                    state.NextAction = 502 + bias;
                    return output;
                case 502:
                    if (audioBusy || !any || state.CloseFadePhase < 2) return output;
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(1179, 1000, 0));
                    SelectCloseRangeBank(state, CloseRange502BankOffset, CloseRange502Entries[girl], output);
                    state.ActionTimer = 5f;
                    state.NextAction = 503 + bias;
                    return output;
                case 503:
                    if (audioBusy || !any) return output;
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(1170, 1000, 0));
                    state.CloseFadePhase = 0;
                    SelectCloseRangeBank(state, CloseRange503BankOffset, CloseRange503Entries[girl], output);
                    state.ActionTimer = 1f;
                    state.NextAction = 504 + bias;
                    return output;
                case 504:
                    if (audioBusy || !any || state.CloseFadePhase < 2) return output;
                    output.SetSuspended = false;
                    state.BodyState = 0;
                    state.NextAction = Idle(awareness, headFacing) + bias;
                    return output;
                case 36:
                    state.NextAction = 30 + bias;
                    return output;
                case 91: case 609: ready = !audioBusy && any; break;
                case 101: ready = !audioBusy; break;
                case 123:
                    if (!audioBusy && any) state.NextAction = 120 + bias;
                    return output;
                case 139: case 179: case 199:
                    ready = closePose && girl != 0 ? ordinary : any; break;
                case 149: ready = closePose && (girl == 0 ? any : ordinary); break;
                case 169: case 189: return output;
                case 209: ready = any; break;
                case 219: ready = closePose || (girl == 1 ? ordinary : any); break;
                case 229: ready = closePose || (girl == 0 ? any : ordinary); break;
                case 309: case 311: case 321: case 331: case 359: case 361: case 371:
                    ready = girl == 0 ? any : ordinary; break;
                case 381:
                    if (audioBusy || !(girl == 0 ? any : ordinary)) return output;
                    if (bodyFacing)
                    {
                        state.NextAction = Idle(awareness, headFacing) + bias;
                        return output;
                    }
                    output.BeforeVoiceMotions.Add(new LovePlusPhotographySpeechPlan.Motion(closePose ? 1173 : 15, 1000, 0));
                    state.HeadState = 80;
                    state.EyeState = 80;
                    var wind381Voices = reaction == 0
                        ? Wind381Reaction0Voices[girl]
                        : (girl == 2 && reaction == 1 && !closePose ? Wind381NeneReaction1NormalVoices : Wind381OtherVoices[girl]);
                    SelectUniformBank(state, Wind381BankOffset, wind381Voices,
                        reaction == 0 ? 25 : (reaction == 3 ? 12 : 21), true, output);
                    if (girl == 1 && reaction == 0 && (output.Voice == 37062 || output.Voice == 37063))
                        output.Motions.Add(new LovePlusPhotographySpeechPlan.Motion(71, 1000, 0));
                    state.ActionTimer = 1f;
                    state.NextAction = 382 + bias;
                    return output;
                case 382:
                    ready = !audioBusy && (girl == 0 ? any : ordinary); break;
                default: throw new NotSupportedException("This original photography continuation has not been restored.");
            }
            if (ready)
            {
                //1cdc90 and the other two girl dispatchers reset the body
                //turn owner after the ordinary low-camera reaction finishes.
                if (action == 609 && !closePose) state.BodyState = 0;
                state.NextAction = Idle(awareness, headFacing) + bias;
            }
            return output;
        }
        private static void AdvanceCloseFade(LovePlusPhotographyIdle.State state, bool motionReady,
            int fadeInTriggerTicks, int fadeInMilliseconds, LovePlusPhotographyIdle.Output output)
        {
            if (state.CloseFadePhase == 0)
            {
                if (!motionReady) return;
                state.CloseFadePhase = 1;
                state.CloseFadeTicks = 0;
                output.WhiteFadeOut = true;
                output.WhiteFadeMilliseconds = 500;
            }
            else if (state.CloseFadePhase == 1)
            {
                state.CloseFadeTicks += 2;
                if (state.CloseFadeTicks == fadeInTriggerTicks)
                {
                    state.CloseFadePhase = 2;
                    output.WhiteFadeOut = false;
                    output.WhiteFadeMilliseconds = fadeInMilliseconds;
                }
            }
        }
        private static void SelectUniformBank(LovePlusPhotographyIdle.State state, int bankOffset, int[] voices,
            int face, bool temporaryFace, LovePlusPhotographyIdle.Output output)
        {
            if (!state.Banks.TryGetValue(bankOffset, out var bank))
            {
                bank = new LovePlusPhotographyVoiceBank();
                state.Banks.Add(bankOffset, bank);
            }
            bank.BeginCandidates();
            for (var i = 0; i < voices.Length; i++)
                bank.Add(new LovePlusPhotographyVoiceBank.Candidate(voices[i], face, 0, 0));
            var selected = bank.Select(ref state.Counter);
            output.Voice = selected.Voice;
            output.Face = selected.Face;
            output.FaceSecondary = selected.FaceSecondary;
            if (temporaryFace)
            {
                output.TemporaryFace = true;
                state.FaceTimer = 2f;
            }
        }
        private static void SelectCloseRangeBank(LovePlusPhotographyIdle.State state, int bankOffset, int[] entries,
            LovePlusPhotographyIdle.Output output)
        {
            if (!state.Banks.TryGetValue(bankOffset, out var bank))
            {
                bank = new LovePlusPhotographyVoiceBank();
                state.Banks.Add(bankOffset, bank);
            }
            bank.BeginCandidates();
            for (var i = 0; i < entries.Length; i += 4)
                bank.Add(new LovePlusPhotographyVoiceBank.Candidate(entries[i], entries[i + 1], entries[i + 2], (byte)entries[i + 3]));
            var selected = bank.Select(ref state.Counter);
            output.Voice = selected.Voice;
            output.Face = selected.Face;
            output.FaceSecondary = selected.FaceSecondary;
            output.TemporaryFace = true;
            state.FaceTimer = 2f;
        }
        private static int Idle(byte awareness, bool headFacing) =>
            awareness == 2 ? (headFacing ? 110 : 120) : (headFacing ? 40 : 20);
    }
}
