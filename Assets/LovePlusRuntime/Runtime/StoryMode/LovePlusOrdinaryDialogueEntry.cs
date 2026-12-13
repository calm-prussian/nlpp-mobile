using System;

namespace LovePlus.Scenario
{
    /// <summary>D2 entry shared by DatePlay and a live scheduled scene. This
    /// selects the original reaction and requests t/k/a912; it never completes
    /// a touch/kiss or resumes a dialogue on behalf of the presentation.</summary>
    public sealed class LovePlusOrdinaryDialogueEntry
    {
        private readonly ScenarioRuntime runtime;
        private readonly LovePlusLoverSkinshipHost host;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverSkinshipControlOwner control;
        private readonly LovePlusLoverScriptProcessState process;
        private readonly LovePlusLegacySkinshipResources resources;
        private readonly LovePlusLoverDateSession date;
        private readonly LovePlusLegacyOrdinaryInput input;
        private readonly long started;
        private bool prepared;
        public uint PreviousReaction { get; private set; }
        public bool? FaceStrengthSamplingRequested { get; private set; }

        public LovePlusOrdinaryDialogueEntry(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            LovePlusLoverSkinshipControlOwner control, LovePlusLoverScriptProcessState process,
            LovePlusLegacySkinshipResources resources, long started, uint previousReaction = 0,
            LovePlusLoverDateSession date = null)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            host = runtime.LoverSkinshipHost ?? throw new InvalidOperationException("No live interaction host.");
            this.lover = lover ?? throw new ArgumentNullException(nameof(lover));
            this.control = control ?? throw new ArgumentNullException(nameof(control));
            var child = control.OrdinaryReaction;
            input = new LovePlusLegacyOrdinaryInput(child.Mode, child.InputPreviousMode,
                child.InputEntryCountdown, child.InputEntryResult);
            this.process = process ?? throw new ArgumentNullException(nameof(process));
            this.resources = resources ?? throw new ArgumentNullException(nameof(resources));
            this.date = date;
            if (date != null && (!ReferenceEquals(date.State, runtime.GameState) ||
                !ReferenceEquals(date.Progression.LoverMode, lover)))
                throw new InvalidOperationException("Dialogue entry must share its DatePlay transaction.");
            this.started = started;
            PreviousReaction = previousReaction;
        }

        public bool CanEnter => !prepared && runtime.Status == ScenarioRuntimeStatus.Suspended &&
            runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && runtime.CommandTalkScriptToken == 0 &&
            ReferenceEquals(runtime.LoverSkinshipHost, host) &&
            ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, process) &&
            process.LipSyncMode == 0 &&
            process.Interrupt != 0 && !process.InterruptConsumed && process.Situation != 1 && process.Situation != 3 &&
            resources.Ready && resources.Girl == lover.GirlId;

        public bool CanDisplayIndicator => !prepared &&
            runtime.Status is ScenarioRuntimeStatus.Running or ScenarioRuntimeStatus.Suspended &&
            runtime.PendingTicket?.Kind != ScenarioTicketKind.Choice &&
            runtime.CommandTalkScriptToken == 0 &&
            ReferenceEquals(runtime.LoverSkinshipHost, host) &&
            ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, process) &&
            process.LipSyncMode == 0 &&
            process.Interrupt != 0 && !process.InterruptConsumed && process.Situation != 1 && process.Situation != 3 &&
            resources.Ready && resources.Girl == lover.GirlId;

        public LovePlusLegacyJudgeContext CreateJudgeContext(Func<long> milliseconds)
        {
            var reaction = control.OrdinaryReaction;
            return new LovePlusLegacyJudgeContext
            {
                HasPlayerOwner = true, Points = control.LegacyPoints, DateSkill24 = date?.Date.CheckDateEffect(24) == true,
                CharacterType = (uint)lover.CharacterType.Value, Feeling = (short)lover.Feeling.Value,
                Level14 = reaction.Level14, Stage108 = reaction.Stage108, Count10A = reaction.Count10A,
                Count10C = reaction.Count10C, Count10E = reaction.Count10E, ValueEC = reaction.ValueEC,
                Relationship40 = lover.SharedByte40 ?? throw new InvalidOperationException("Missing original relationship40."),
                StartedMilliseconds = started, CurrentMilliseconds = milliseconds ?? throw new ArgumentNullException(nameof(milliseconds)),
                //556e10 selectors32/33 explicitly accept an absent DatePlay.
                DateEvaluation = date?.Evaluation.Points, RandomBelow = bound => runtime.GameState.NextRandom(bound)
            };
        }

        public bool TryPrepareTap(int region, short nativeY, LovePlusLegacyJudgeContext context,
            uint touchConditions, Func<bool> umbrellaAllowed, out ulong route)
        {
            route = 0;
            FaceStrengthSamplingRequested = null;
            if (!CanEnter || region <= 0 || region >= 24) return false;
            if (context == null || !ReferenceEquals(context.Points, control.LegacyPoints) || umbrellaAllowed == null)
                throw new InvalidOperationException("Dialogue input lost its actual reaction/presentation owners.");
            var reaction = control.OrdinaryReaction;
            if (!input.Tap(region, nativeY, reaction.VoiceSelectionMode, out var request)) return false;
            //566378 schedules its next update before any reaction selection.
            //The deadline belongs to that presentation controller, but its RNG
            //draw must still precede the shared FEE/voice draws.
            context.RandomBelow(500);
            //Resolve the personality before changing points or consuming input.
            var target = LovePlusOrdinaryInterruptRules.Route(lover.GirlId, lover.CharacterType.Value);
            var selected = LovePlusLegacyReactionSelection.Select(resources, request.Mode, request.Action,
                request.Axis, request.Region, request.Variant, control.OrdinaryReaction.ConditionMode, context,
                new LovePlusLegacySkinshipVoiceSelection.Input(context.CharacterType, 3,
                    (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value), 1, (sbyte)request.Region),
                reaction.VoiceSelectionMode, PreviousReaction, (touchConditions & 1) != 0 ? 1 : (touchConditions & 2) != 0 ? 2 : 0,
                (touchConditions & 8) != 0, (touchConditions & 16) != 0, context.RandomBelow);
            //35c794 uses561698's actual eye sample while the Renewal data
            //owner is loaded. The host just sampled that same shared owner.
            var entered = control.TryEnterOrdinaryInput(input, request.Region,
                unchecked((uint)host.PersonEyes), context.RandomBelow);
            //566994 passes kind4 on accepted entry, which stops +5c sampling.
            //A matched ordinary reaction runs the kind1/2/3 colour-cache path.
            if (entered || selected.JudgeRow >= 0) FaceStrengthSamplingRequested = !entered;
            reaction.LastTouchPosition = unchecked((sbyte)request.Region);
            reaction.CachedReaction = unchecked((short)selected.Reaction);
            LovePlusLegacyReactionEffects.Apply(selected.Commands, selected.Values, control.OrdinaryReaction,
                control.LegacyPoints, context.DateSkill24, context.CurrentMilliseconds() - started,
                lover.ApplyDateFeelingDelta, lover.AddLegacyPersonalityFirst, lover.AddLegacyPersonalitySecond);
            if (selected.HasResponse) PreviousReaction = selected.Reaction;
            if (!entered) return false;
            prepared = true;
            var umbrella = umbrellaAllowed();
            var accepted = !umbrella && host.PersonEyes < 4;
            if (!umbrella && !accepted) runtime.GameState.WriteGlobal(4, 1);
            runtime.GameState.WriteGlobal(3, accepted ? 0u : 1u);
            process.ConsumeInterrupt();
            route = target;
            return true;
        }
    }
}
