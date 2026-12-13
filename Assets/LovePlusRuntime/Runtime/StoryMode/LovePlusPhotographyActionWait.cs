using System;

namespace LovePlus.Scenario
{
    // Per-girl native continuations retain three distinct model observations.
    // LoopPhase is725238; Completed is1fca4c(0); CyclicOwner is725174.
    public static class LovePlusPhotographyActionWait
    {
        public readonly struct ModelStatus
        {
            public readonly bool LoopPhase, Completed, CyclicOwner;
            public ModelStatus(bool loopPhase, bool completed, bool cyclicOwner)
            { LoopPhase = loopPhase; Completed = completed; CyclicOwner = cyclicOwner; }
        }
        public static LovePlusPhotographyIdle.Output Advance(LovePlusPhotographyIdle.State state,
            int girl, int reaction, int pose, byte awareness, bool headFacing,
            bool turnSide, bool audioBusy, ModelStatus model)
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
                case 309: case 311: case 321: case 359: case 361: case 371:
                    ready = girl == 0 ? any : ordinary; break;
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
        private static int Idle(byte awareness, bool headFacing) =>
            awareness == 2 ? (headFacing ? 110 : 120) : (headFacing ? 40 : 20);
    }
}
