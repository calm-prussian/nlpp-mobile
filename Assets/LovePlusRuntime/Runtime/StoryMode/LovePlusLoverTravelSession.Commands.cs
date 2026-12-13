using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private LovePlusLoverFashionCheckContext fashionCheck;
        public LovePlusLoverFashionCheckContext FashionCheck => fashionCheck;
        public LovePlusLoverTravelCoordinate.Prepared HomeOutfit { get; private set; }
        public LovePlusLoverScriptProcessState Process { get; } = new LovePlusLoverScriptProcessState();

        //4c5238 selects27..32 again on the newly constructed TripHome Fashion
        //owner. The archive's two saved descriptors are not this live owner.
        private void PrepareHomeOutfit(DateTime? scriptClock = null, int? requestedDay = null)
        {
            var lover = Progression.LoverMode;
            Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var value) ? value :
                throw new InvalidOperationException("Original secondary item ownership is unavailable.");
            HomeOutfit = LovePlusLoverTravelCoordinate.Prepare((uint)lover.GirlId, Kind,
                requestedDay ?? (State.ReadU8Flag(0x0400083c) > 1 ? 1 : 0), scriptClock ?? Departure,
                (int)State.ReadU8Flag(0x04000885u + (uint)Kind), lover.CharacterType.Value,
                lover.Feeling.Value, lover.Appearance, lover.FashionRelationship, owns,
                lover.Inventory.ReadDateAccessoryOwnership, State.NextRandom, 1,
                unchecked((short)new LovePlusPlayerAbilityState(State).Get(3)), State.ReadBitFlag(0x0400069e) != 0, HomeOutfit?.Casual);
        }
        public void ConfigureCommands(NativeCommandRegistry commands, DateTime clock,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance = null,
            Action<LovePlusLoverTravelCoordinate.Prepared> presentOutfit = null,
            Func<uint, bool> fashionLocked = null,
            Func<uint, int, LovePlusCoordinateAppearance> captureWardrobe = null,
            Action<LovePlusCoordinateAppearance> restoreLockedReplayOutfit = null)
        {
            if (commands == null || !HomeOpened || HomeOutfit == null) throw new InvalidOperationException("Travel Home appearance must be prepared first.");
            fashionCheck?.Dispose();
            fashionCheck = new LovePlusLoverFashionCheckContext(girl =>
            {
                if (girl != Progression.LoverMode.GirlId) throw new NotSupportedException("Travel has no Fashion owner for another girl.");
                return new LovePlusLoverFashionCheckAppearance(() => unchecked((short)HomeOutfit.Coordinate.AccessoryToCheck),
                    () => HomeOutfit.Coordinate.ChangeFlags);
            }, () => Enumerable.Range(0, 4).Select(axis => LovePlusAbilityDisplay.GetHeartCount(
                LovePlusLightweightQueryCommands.ReadAbilityAxis(State, axis) ??
                throw new NotSupportedException("Travel FashionCheck ability axis is unknown."))).ToArray(),
                () => LovePlusLoverDateStageRules.Clock.FromDateTime(clock), new LovePlusLoverFashionHistory(State));
            fashionCheck.Configure(commands);
            Process.Configure(commands);
            LovePlusScriptCalendarCommands.ConfigureDay(commands, () => clock);
            commands.Register(663, c => LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, 663), replace: true);
            LovePlusTravelTicketValidity.Configure(commands, () => runtime?.ScriptInputClock, Process.Replay,
                validate: c =>
                {
                    if (IsDisposed || !HasActiveScript || !ReferenceEquals(c.Runtime, runtime) ||
                        !ReferenceEquals(c.Runtime.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Travel ticket validity belongs to a retired Process.");
                });
            commands.Register(43, c =>
            {
                var completed = ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                if (!LovePlusFashionDisplayCommands.TryReadCoordinate(c, out var context, out var girl) || girl >= 3)
                    return completed;
                if (IsDisposed || !ReferenceEquals(c.GameState, State) ||
                    !ReferenceEquals(c.Runtime.LoverScriptProcess, Process) ||
                    (runtime != null && !ReferenceEquals(c.Runtime, runtime)))
                    throw new InvalidOperationException("Travel coordinate requires the actual TripHome Process.");
                if (girl != Progression.LoverMode.GirlId)
                    throw new NotSupportedException("Travel coordinate requested another unbound Fashion owner.");
                var locked = fashionLocked?.Invoke(girl) == true;
                if (!locked)
                {
                    var scriptClock = c.Runtime.ScriptInputClock ??
                        throw new InvalidOperationException("Travel coordinate requires the actual Process clock.");
                    if (context == 4)
                        PrepareTravelSwimsuit(scriptClock, LovePlusNativeLocationCoordinate.NormalizeBackground(
                            LovePlusReviewedStateQueryCommands.EffectiveBackground(c.Runtime, () => Process.CurrentBackground)));
                    else if (context <= 2)
                        PrepareTravelOrdinaryFashion(context, scriptClock);
                    else if (context == 26)
                        PrepareTravelSpecialFashion(scriptClock);
                    else if (context >= 27 && context <= 32 && (context - 27) / 2 + 1 == Kind)
                        PrepareHomeOutfit(scriptClock, (context - 27) % 2);
                    else throw new NotSupportedException("Travel coordinate requested another unbound Fashion context.");
                }
                //3f2884/3f02c4 copy the archived descriptor after 419320, even under a Fashion lock.
                LovePlusCoordinateAppearance archived = null;
                if (IsReplay)
                {
                    if (context == 4) archived = replaySwimsuit;
                    else if (context is >= 27 and <= 32) archived = replayDayOutfit;
                }
                if (archived != null)
                {
                    var pending = archived.Copy();
                    HomeOutfit.Visible = pending;
                    HomeOutfit.Coordinate.Appearance = pending;
                    if (locked) restoreLockedReplayOutfit?.Invoke(pending);
                }
                if (!locked) presentOutfit?.Invoke(HomeOutfit);
                if (context == 4 && Process.Replay != 1 && ReferenceEquals(c.Runtime, runtime))
                {
                    //3f2884 ->59ffd4 qualifies the filtered descriptor
                    //immediately, independently of the coordinate lock.
                    var background = LovePlusReviewedStateQueryCommands.BackgroundOverride(c.Runtime);
                    var appearance = captureWardrobe?.Invoke(girl, background) ??
                        LovePlusVisibleFashion.PrepareLover(girl, HomeOutfit.Visible, background, 0,
                            0, 1, null, Progression.LoverMode.Appearance,
                            LovePlusFashionDisplayCommands.ReadSpecialItemMask(c.Runtime, girl));
                    if (LovePlusVisibleFashion.IsRecordedSwimsuit(girl, appearance))
                        recordedSwimsuit = appearance.Copy();
                }
                return completed;
            }, replace: true);
            LovePlusRelationshipParameterCommands.Configure(commands, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = 0, Lover = Progression.LoverMode,
                Friends = Progression.Relationship, PlayerState = State, PlayerAxes = Progression.FriendMode.MailCallbacks,
                Validate = () =>
                {
                    if (IsDisposed || !HomeOpened)
                        throw new InvalidOperationException("Travel relationship parameters belong to a retired Home.");
                }
            });
            commands.Register(190, c =>
            {
                if (LovePlusFashionFeedbackPreferenceCommands.TryExecuteBound(c, out var bound)) return bound;
                //420c38 immediately returns for the real travel Fashion+40=null.
                if (HomeOutfit.Coordinate.Temporary != null)
                    throw new InvalidOperationException("Travel fashion preference has an unexpected temporary outfit owner.");
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
            commands.Register(1165, c =>
            {
                if (IsDisposed || !HasActiveScript || !ReferenceEquals(c.Runtime, runtime) ||
                    !ReferenceEquals(c.Runtime.LoverScriptProcess, Process))
                    throw new InvalidOperationException("Travel selection logging belongs to a retired Process.");
                return LovePlusProcessSelectionLogCommands.ExecuteToggle(c);
            }, replace: true);
            //3f55cc case(native-301)74/75/76/77/7b are actual no-ops
            //for every arity. Original ARM checks retain the result buffer and
            //all owners; in particular417 must not update a generic key.
            foreach (var native in new uint[] { 417, 418, 419, 420, 424 })
                commands.Register(native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            commands.Register(425, c =>
            {
                if (c.Arguments.Count == 0) return ScenarioCommandResult.Completed();
                var selector = c.RequireLastArgument();
                if (selector != 1 && selector != 3) return ScenarioCommandResult.Completed();
                if (!ReferenceEquals(c.Runtime.LoverScriptProcess, Process))
                    return ScenarioCommandResult.Completed();
                if (IsDisposed || !HasActiveScript || !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("The travel calendar belongs to the active B5 Process.");
                var captured = c.Runtime.ScriptInputClock ??
                    throw new NotSupportedException("The B5 Process has no captured calendar.");
                var calendar = new LovePlusLoverCalendar(profile, Progression.ProfileConfessionDate, Progression.LoverMode.GirlId);
                return ScenarioCommandResult.Completed(calendar.IsTodaySpecial(captured, selector) ? 1u : 0u);
            }, replace: true);
            commands.Register(198, context =>
            {
                if (LovePlusLightweightQueryCommands.TryExecuteBound(context, 198, out var result)) return result;
                if (context.Arguments.Count == 0 || context.RequireLastArgument() >= 3) return ScenarioCommandResult.Completed();
                if (context.RequireLastArgument() != Progression.LoverMode.GirlId)
                    throw new NotSupportedException("Travel clothing query has no requested girl's Fashion owner.");
                //3eaad4 obtains the current descriptor;422d9c tests its body.
                var cloth = unchecked((ushort)RequireVisible(context.RequireLastArgument(), visibleAppearance).Cloth[0]);
                return ScenarioCommandResult.Completed(LovePlusTitleNativeDocument.Load().special_clothing_selectors.Contains((uint)cloth) ? 1u : 0u);
            }, replace: true);
            commands.Register(199, c =>
            {
                if (LovePlusLightweightQueryCommands.TryExecuteBound(c, 199, out var result)) return result;
                if (c.Arguments.Count == 0 || c.RequireLastArgument() >= 3) return ScenarioCommandResult.Completed();
                return ScenarioCommandResult.Completed(RequireVisible(c.RequireLastArgument(), visibleAppearance).Cloth[3] != -1 ? 1u : 0u);
            }, replace: true);
            ConfigureMemorialCommands(commands, clock);
        }
        private LovePlusCoordinateAppearance RequireVisible(uint girl, Func<uint, LovePlusCoordinateAppearance> source)
        {
            if (girl != Progression.LoverMode.GirlId || source == null)
                throw new InvalidOperationException("Travel clothing query needs its actual currently visible Fashion owner.");
            return source(girl) ?? throw new InvalidOperationException("Travel visible Fashion descriptor is unavailable.");
        }
    }
}
