using System;

namespace LovePlus.Scenario
{
    /// <summary>Original88/91/92 reads for a live mode2 Relationship owner.
    /// Shared by date/travel hosts, without borrowing either host's process.</summary>
    public sealed class LovePlusLoverRelationshipReadContext
    {
        private readonly LovePlusLoverModeState lover;
        private readonly Func<uint, LovePlusRelationshipState> friends;

        public LovePlusLoverRelationshipReadContext(LovePlusLoverModeState lover,
            Func<uint, LovePlusRelationshipState> friends = null)
        {
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            if (!lover.IsActive || !lover.Feeling.HasValue || !lover.CharacterType.HasValue)
                throw new InvalidOperationException("Relationship reads require the actual active Lover owner.");
            this.friends = friends;
        }

        public uint RawFeeling(uint girl) => girl >= 3 ? 0u : unchecked((uint)(short)
            (lover.NativeMode == 2 && girl == (uint)lover.GirlId ? lover.Feeling.Value : Friend(girl).Feeling));

        public uint CharacterType(uint girl) => girl >= 3 ? 0u : (uint)
            (lover.NativeMode == 2 && girl == (uint)lover.GirlId ? lover.CharacterType.Value : Friend(girl).CharacterType);

        public uint ScriptCharacterNumber(uint girl) => girl >= 3 ? 0u :
            (uint)LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(girl, (int)CharacterType(girl));

        private LovePlusRelationshipState Friend(uint girl) => friends?.Invoke(girl) ??
            throw new InvalidOperationException("Relationship query requires the selected girl's actual Friend record.");

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            //268d84 selects the matching Lover only in mode2; mode3 reads
            //the selected Friend record even while a retained partner exists.
            LovePlusRelationshipParameterCommands.Configure(commands,
                new LovePlusRelationshipParameterCommands.Inputs { Lover = lover, Friends = friends }, 88, 91, 92);
        }
    }
}
