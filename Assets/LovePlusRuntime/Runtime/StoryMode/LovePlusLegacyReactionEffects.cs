using System;

namespace LovePlus.Scenario
{
    /// <summary>555ef4 consumes immediate effects before557ef0 runs deferred
    /// transition commands. Callbacks must mutate the bound original owners.</summary>
    public static class LovePlusLegacyReactionEffects
    {
        public static void Apply(byte[] commands, short[] values, LovePlusLegacyReactionState state,
            LovePlusLegacySkinshipPoints points, bool dateSkill24, long elapsedMilliseconds,
            Action<int> feelingDelta, Action<int> relationshipField28Delta, Action<int> relationshipField2CDelta)
        {
            if (commands == null || commands.Length != 6 || values == null || values.Length != 6 || state == null || points == null)
                throw new ArgumentException("Original six-command reaction and live old interaction state are required.");
            for (var slot = 0; slot < 6; slot++)
            {
                var command = commands[slot]; var value = values[slot];
                switch (command)
                {
                    case 1: case 2: points.Apply(2, value, dateSkill24); break;
                    case 3: case 4: points.Apply(1, value, dateSkill24); break;
                    case 5: case 6: points.Apply(3, value, dateSkill24); break;
                    case 7: case 8: points.Apply(4, value, dateSkill24); break;
                    case 9: case 10:
                        (feelingDelta ?? throw new InvalidOperationException("Actual relationship feeling owner is not bound."))(value); break;
                    case 11: case 12: break; //Original consumes these without another mutation.
                    case 13: case 14: points.ApplyReserve(value, dateSkill24, state.ReserveBoost50); break;
                    case 15: case 16: case 17: case 18:
                        (relationshipField2CDelta ?? throw new InvalidOperationException("Actual relationship+0c virtual2c owner is not bound."))(command <= 16 ? value : -value); break;
                    case 19: case 20: case 21: case 22:
                        (relationshipField28Delta ?? throw new InvalidOperationException("Actual relationship+0c virtual28 owner is not bound."))(command <= 20 ? value : -value); break;
                    case 25: state.Stage108 = 4; break;
                    case 26: state.Stage108 = 3; break;
                    case 27: state.Stage108 = 2; break;
                    case 28: state.Stage108 = 1; break;
                    case 29: state.Stage108 = 0; break;
                    case 30: state.ValueEC = (uint)Math.Max(0, Math.Min(65535, unchecked((int)state.ValueEC + value))); break;
                    case 31: state.ValueEC = 0; break;
                    case 32: state.TransitionFlags[5] = true; break;
                    case 33: state.Level14 = (byte)Math.Min(255, state.Level14 + 1); break;
                    case 34: state.Level14 = 0; break;
                    case 37: state.Count10E = 0; state.Stage108 = 0; break;
                    case 38: points.ApplyReserve(unchecked((int)(elapsedMilliseconds / 1000) << 2), dateSkill24, state.ReserveBoost50); break;
                    case 39: state.Count10A = (ushort)Math.Max(0, Math.Min(65535, state.Count10A + value)); break;
                    case 40: state.Count10A = 0; state.Stage108 = 0; break;
                    case 41: state.Flag110 = 1; state.Stage108 = 0; break;
                    case 42: state.Count10C = (ushort)Math.Max(0, Math.Min(65535, state.Count10C + value)); break;
                    case 43: state.Count10C = 0; state.Stage108 = 0; break;
                    case 46: state.ConditionMode = 0; break;
                    case 47: state.ConditionMode = 1; break;
                    case 48: state.ConditionMode = 2; break;
                    case 49: case 50: case 51: case 52: case 53: state.TransitionFlags[command - 49] = true; break;
                    default: continue;
                }
                commands[slot] = 0; values[slot] = 0;
            }
        }
    }
}
