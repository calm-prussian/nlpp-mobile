using System;

namespace LovePlus.Scenario
{
    /// <summary>Relationship commands for an active mode2 Lover date. The owner
    /// must be the transaction copy; completion of a stage does not publish it.</summary>
    public sealed class LovePlusLoverDateRelationshipContext
    {
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverDateScriptState date;
        private readonly int dateType;
        private readonly Func<uint, LovePlusRelationshipState> friends;
        private readonly LovePlusFriendMailCallbackState callbacks;
        private SpotRelationshipInputs spotRelationship;

        /// <summary>The Date+4 / Context+10 pointers read only by native175.
        /// A missing observation is unknown; an observed null pointer keeps
        /// the original personality-zero fallback.</summary>
        public sealed class SpotRelationshipInputs
        {
            public bool? ContextPresent;
            public Func<LovePlusLoverModeState> Relationship;
            public Func<uint, LovePlusRelationshipState> Friends;
        }

        public LovePlusLoverDateRelationshipContext(LovePlusLoverModeState lover,
            LovePlusLoverDateScriptState date, int dateType,
            Func<uint, LovePlusRelationshipState> friendRelationships = null,
            LovePlusFriendMailCallbackState playerCallbacks = null)
        {
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            if (!lover.IsActive || !lover.Feeling.HasValue || !lover.CharacterType.HasValue)
                throw new InvalidOperationException("Date relationship bindings require a known active Lover record.");
            if (dateType < 0 || dateType > 3) throw new ArgumentOutOfRangeException(nameof(dateType));
            this.dateType = dateType;
            friends = friendRelationships;
            callbacks = playerCallbacks;
            BindSpotRelationship(new SpotRelationshipInputs
            {
                ContextPresent = true, Relationship = () => this.lover, Friends = friends
            });
        }

        public void BindSpotRelationship(SpotRelationshipInputs inputs)
        {
            if (inputs == null) throw new ArgumentNullException(nameof(inputs));
            spotRelationship = new SpotRelationshipInputs { ContextPresent = inputs.ContextPresent,
                Relationship = inputs.Relationship, Friends = inputs.Friends };
        }

        public uint FeelingLevel(uint girl)
        {
            if (girl >= 3) return 0;
            if (lover.NativeMode == 2 && girl == (uint)lover.GirlId)
                return (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value);
            var other = OtherRelationship(girl);
            return (uint)LovePlusGirlFeelingRules.Level(other.CharacterType, other.Feeling);
        }

        private LovePlusRelationshipState OtherRelationship(uint girl) => friends?.Invoke(girl) ??
            throw new InvalidOperationException("Date requested a Friend relationship owner that has not been bound.");

        public void AddFeeling(uint girl, uint rawDelta)
        {
            //410254 with Date present selects268f5c, so another girl is ignored
            //even though read commands can still resolve her Friend record.
            if (girl != (uint)lover.GirlId) return;
            var delta = (int)unchecked((short)rawDelta);
            if (delta < 0 && date.GetFlag(22) != 0)
            {
                date.SetFlag(22, false);
                return;
            }
            if (date.CheckDateEffect(10)) delta = unchecked((short)(delta * 3));
            lover.ApplyDateFeelingDelta(delta);
            if (dateType == 3 && LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value) < 2)
                lover.ApplyDateFeelingLevel(2);
        }

        public bool LikesSpot(uint girl, int spot)
        {
            if (girl >= 3) return false;
            return LovePlusLoverDateDestinationRules.LikesSpotWithoutMapOverrides(spot, girl,
                ReadDatePersonality(girl));
        }

        private int ReadDatePersonality(uint girl)
        {
            //175/869 use the Date Context; 149 uses ScriptProcess+74.
            if (!spotRelationship.ContextPresent.HasValue)
                throw new NotSupportedException("The Date Context pointer is unknown.");
            if (!spotRelationship.ContextPresent.Value) return 0;
            var owner = (spotRelationship.Relationship ?? throw new NotSupportedException(
                "The Date Relationship pointer is unknown."))();
            return owner == null ? 0 : ReadPersonality(girl, owner, spotRelationship.Friends);
        }

        private static int ReadPersonality(uint girl, LovePlusLoverModeState owner,
            Func<uint, LovePlusRelationshipState> friendRelationships)
        {
            if (girl >= 3) return 0; //268d84 returns NULL; 149 still runs the MapParam query.
            if (owner?.NativeMode == 2 && girl == (uint)owner.GirlId)
                return owner.CharacterType ?? throw new NotSupportedException("The Lover personality is unknown.");
            return (friendRelationships ?? throw new NotSupportedException(
                "The requested Friend record is unknown."))(girl)?.CharacterType ?? 0;
        }

        public uint DiningTaste(uint girl)
        {
            if (girl >= 3) return 0;
            return LovePlusLoverDateDestinationRules.DiningTaste(
                unchecked((uint)date.DiningMap), girl, unchecked((uint)ReadDatePersonality(girl)));
        }

        internal static ScenarioCommandResult ExecuteNextSpotTaste(NativeCommandContext context)
        {
            var count = context.Arguments.Count;
            if (count == 0) return ScenarioCommandResult.Completed(1);
            var runtime = context.Runtime;
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var inputs))
            {
                if (LovePlusScriptProcessCommands.GetProcess(runtime) != null)
                    throw new NotSupportedException("Native149's ScriptProcess relationship pointer has not been observed.");
                return ScenarioCommandResult.Completed(1);
            }
            inputs.Validate?.Invoke();
            if (!inputs.ProcessPresent) return ScenarioCommandResult.Completed(1);
            var girl = context.RequireLastArgument();
            var spot = count < 2 ? 0u : context.RequireArgument(count - 2);
            var character = inputs.RelationshipPresent ? ReadPersonality(girl, inputs.Lover, inputs.Friends) : 0;
            return ScenarioCommandResult.Completed(LovePlusLoverDateDestinationRules.NextSpotTaste(spot, girl,
                unchecked((uint)character)));
        }

        public LovePlusRelationshipParameterCommands.Inputs ParameterInputs(byte replay,
            ScenarioGameState playerState = null, Action validate = null) => new LovePlusRelationshipParameterCommands.Inputs
        {
            Replay = replay, ContextMode = 0, Lover = lover, Friends = friends,
            PlayerState = playerState, PlayerAxes = callbacks,
            DatePresent = true, DateScript = date, DateFeelingDelta = AddFeeling, Validate = validate
        };

        public void Configure(NativeCommandRegistry commands, bool scriptReplay = false, byte? rawReplay = null)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            LovePlusRelationshipParameterCommands.Configure(commands,
                ParameterInputs(rawReplay ?? (scriptReplay ? (byte)1 : (byte)0)),
                83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 94, 95, 100, 101);
            commands.Register(869, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                DiningTaste(c.RequireLastArgument())), replace: true);
            commands.Register(175, c => ScenarioCommandResult.Completed(c.Arguments.Count == 2 &&
                LikesSpot(c.RequireLastArgument(), unchecked((short)c.RequireArgument(0))) ? 1u : 0u), replace: true);
            //149 has no replay gate. A one-word call supplies girl and map0;
            //additional leading words are discarded by the original dispatcher.
            commands.Register(149, ExecuteNextSpotTaste, replace: true);
        }
    }
}
