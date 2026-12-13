using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyReactionStateSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_REACTION_STATE_PASS checks=" + Verify());
        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/legacy_reaction_commands_native.json"));
            var checks = 0;
            foreach (var row in proof["rows"])
            {
                var before = row[2];
                var owner = new LovePlusLegacyReactionState
                {
                    Mode = (byte)row[0], FirstControllerState = (byte)before[0], SecondControllerState = (byte)before[1],
                    Success = (byte)before[2], SkinshipPhase = (byte)before[3], ApproachType = (byte)before[4],
                    SkinshipEndType = (byte)before[5], ConditionMode = (byte)before[6],
                    TemporaryRelationshipChange = (byte)before[7], PreviousRelationshipChange = (byte)before[8]
                };
                var relationship = (byte)before[9];
                var flags = (uint)before[10];
                owner.ApplyCommands(row[1].Select(x => (byte)x).ToArray(), () => relationship, value => relationship = value,
                    flag => flags |= 1u << (int)(flag & 31));
                var actual = new uint[] { owner.FirstControllerState, owner.SecondControllerState, owner.Success, owner.SkinshipPhase,
                    owner.ApproachType, owner.SkinshipEndType, owner.ConditionMode, owner.TemporaryRelationshipChange,
                    owner.PreviousRelationshipChange, relationship, flags };
                if (!actual.SequenceEqual(row[3].Select(x => (uint)x)))
                    throw new InvalidOperationException("Original557ef0 six-command state differs: " + row);
                checks++;
            }
            return checks;
        }
    }
}
