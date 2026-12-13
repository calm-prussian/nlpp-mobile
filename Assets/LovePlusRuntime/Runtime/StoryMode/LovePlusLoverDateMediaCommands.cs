using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverDateMediaCommands
    {
        public static uint MovieGenre(uint movie) => movie < 12 ? movie % 6 : uint.MaxValue;
        public static uint MovieTaste(uint genre, uint girl, Func<uint, uint> character)
        {
            if (genre >= 6 || girl >= 3) return 0;
            if (character == null) throw new NotSupportedException("Movie taste requires the actual relationship owner.");
            return LovePlusLoverDateDestinationRules.NextSpotTaste(10201 + genre, girl, character(girl));
        }
        public static uint CdTaste(uint item, uint girl)
        {
            var index = unchecked((short)item);
            var bit = girl & 255;
            return index >= 0 && index < CdTasteMasks.Length && bit < 32 &&
                (CdTasteMasks[index] & (1u << (int)bit)) != 0 ? 1u : 0u;
        }

        internal static ScenarioCommandResult ReadBoundMovieTaste(NativeCommandContext context)
        {
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(context.Runtime, out var inputs) ||
                !inputs.ProcessPresent || !inputs.RelationshipPresent)
                return ScenarioCommandResult.Completed();
            inputs.Validate?.Invoke();
            return ReadMovieTaste(context, girl => LovePlusRelationshipParameterCommands.CharacterType(inputs, girl));
        }

        private static ScenarioCommandResult ReadMovieTaste(NativeCommandContext context, Func<uint, uint> character)
            => ScenarioCommandResult.Completed(MovieTaste(
                context.Arguments.Count < 2 ? 0u : context.RequireArgument(context.Arguments.Count - 2),
                context.Arguments.Count == 0 ? 0u : context.RequireLastArgument(), character));

        internal static ScenarioCommandResult ReadGenre(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Arguments.Count == 0 ? 0u : MovieGenre(context.RequireLastArgument()));

        internal static ScenarioCommandResult ReadCdTaste(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Arguments.Count < 2 ? 0u :
                CdTaste(context.RequireArgument(context.Arguments.Count - 2), context.RequireLastArgument()));

        internal static ScenarioCommandResult WithoutInventory(NativeCommandContext context)
        {
            if (context.Runtime.LoverDateStageContext != null)
                throw new NotSupportedException("This Date has no bound media inventory or candidates.");
            return ScenarioCommandResult.Completed();
        }

        public static void Configure(NativeCommandRegistry commands, LovePlusLoverDateScriptState date,
            LovePlusLoverItemInventory inventory, Func<uint, uint> character, byte replay = 0,
            Func<bool, IReadOnlyList<int>, ScenarioCommandResult> showSelection = null,
            Action<uint> playMusic = null)
        {
            if (commands == null || date == null || inventory == null) throw new ArgumentNullException();
            foreach (var native in new uint[] { 805, 807 })
            {
                var dvd = native == 805;
                commands.Register(native, context =>
                {
                    // Original queries use ScriptProcess+298 !=0, independently
                    //of Date replay. Menus exist only for at least two items.
                    if (replay != 0) return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                    var owned = inventory.mediaOwned;
                    if (owned == null || owned.Length != 36)
                        throw new NotSupportedException("The original category1 media inventory is unavailable.");
                    var count = Enumerable.Range(dvd ? 30 : 0, dvd ? 6 : 30).Count(item => owned[item]);
                    if (count <= 1) return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
                    if (showSelection == null) throw new NotSupportedException("The original media selector has no presentation host.");
                    date.RefreshMediaCandidates(dvd, inventory);
                    var snapshot = date.CaptureSnapshot();
                    var items = dvd ? snapshot.dvd_candidates.Take(count).ToArray() : snapshot.cd_candidates.Take(count).Select(value => (int)value).ToArray();
                    var result = showSelection(dvd, Array.AsReadOnly(items));
                    var ticket = result.Ticket;
                    if (!result.IsSuspended || ticket.Kind != ScenarioTicketKind.Choice ||
                        ticket.Payload != count || ticket.ChoiceListKind != ScenarioChoiceListKind.NativeMenu ||
                        ticket.ResumeValueBinding != ScenarioResumeValueBinding.ArgumentSlot0)
                        throw new InvalidOperationException("The original media menu must wait for argument[0] writeback.");
                    //805/807 are void handlers: UI writes argument[0], while
                    //the native stack retains the original argument count.
                    return ScenarioCommandResult.Suspended(ticket, (uint)context.Arguments.Count);
                }, replace: true);
            }
            commands.Register(832, ReadGenre, replace: true);
            commands.Register(831, context => ReadMovieTaste(context, character), replace: true);
            commands.Register(833, ReadCdTaste, replace: true);
            commands.Register(939, context =>
            {
                if (context.Arguments.Count != 0)
                {
                    var item = unchecked((byte)context.RequireLastArgument());
                    if (item < CdMusic.Length && CdMusic[item] != uint.MaxValue)
                    {
                        if (playMusic == null) throw new NotSupportedException("The original CD command has no audio host.");
                        playMusic(CdMusic[item]);
                    }
                }
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
