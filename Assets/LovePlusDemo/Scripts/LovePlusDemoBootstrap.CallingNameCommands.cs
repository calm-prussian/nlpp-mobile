using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime callingNameRuntime;
        private Func<uint, uint?> callingNameVoiceResolver;
        private Func<uint, uint?> callingNamePreviousVoiceResolver;
        private ScenarioRuntime callingNameMenuRuntime;
        private ScenarioAsyncTicket callingNameMenuTicket;
        private GameObject callingNameMenuRoot;

        private void ConfigureCallingNameOwners(ScenarioRuntime runtime, LovePlusLoverModeState fallbackLover,
            LovePlusPlayerProfile profile, Action validateOwner, Func<int?> readWallet = null,
            ScenarioGameState conversationState = null, bool? conversationPresent = null,
            ScenarioGameState specialItemState = null, bool? specialItemPresent = null)
        {
            RetireCallingNameCommands();
            callingNameRuntime = runtime;
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var relationship) ||
                !LovePlusSharedFlagCommands.TryGetBoundInputs(runtime, out var flags))
                throw new NotSupportedException("Calling names require the actual Process relationship and flag owners.");
            var lover = relationship.Lover ?? fallbackLover;
            var playerState = relationship.PlayerState;
            var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            void Validate()
            {
                validateOwner();
                relationship.Validate?.Invoke(); flags.Validate?.Invoke();
                if (!ReferenceEquals(callingNameRuntime, runtime))
                    throw new InvalidOperationException("The calling-name scene has retired.");
            }
            void SetText(int slot, string value)
            {
                Validate();
                if (sceneScriptText == null || sceneScriptText.IsDisposed ||
                    !ReferenceEquals(sceneScriptTextState, runtime.GameState))
                    throw new NotSupportedException("Calling names have no current44-slot text interface.");
                sceneScriptText.SetNativeSlot(slot, value);
            }
            var herInputs = new LovePlusLoverHerNameSession.Inputs
            {
                RelationshipPresent = relationship.RelationshipPresent,
                PlayerPresent = relationship.PlayerPresent,
                BitPresent = flags.BitOwnerPresent, U8Present = flags.U8OwnerPresent,
                MapPresent = callingNameGlobalMapObserved ? callingNameGlobalMapSource != null : (bool?)null,
                ReadGlobalMapCount = (group, spot) => ReadCallingNameMapCount(group, spot),
                ReadAbilityAxis = axis => playerState == null ? null : LovePlusLightweightQueryCommands.ReadAbilityAxis(playerState, axis),
                ReadU8Flag = id => flags.U8State == null ? null : unchecked((byte)flags.U8State.ReadU8Flag(id)),
                ReadBitFlag = id => (flags.BitState ?? throw new NotSupportedException("The Process Bit bank is unknown.")).ReadBitFlag(id),
                WriteBitFlag = (id, value) => (flags.BitState ?? throw new NotSupportedException("The Process Bit bank is unknown.")).WriteBitFlag(id, value),
                ClearPendingKiss = () => LovePlusKissSessionCounters.ClearPendingForCallingName(playerState ??
                    throw new NotSupportedException("The actual Player pending-kiss owner is unknown.")),
                ReadSelectedGirl = () =>
                {
                    if (lover.NativeMode != 2 && lover.NativeMode != 3) return -1;
                    if (!lover.HasNativeRecord) throw new NotSupportedException("The selected Relationship girl is unknown.");
                    return lover.GirlId;
                },
                NextRandom = bound => LovePlusScriptRandomCommands.ReadBounded(runtime, bound), Validate = Validate
            };
            var her = activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.HerNameConversation : null;
            her ??= new LovePlusLoverHerNameSession(runtime.GameState, lover, catalog, SetText);
            her.RebindInputs(herInputs);
            //Construction of this managed wrapper never creates the native
            //+178 child; IsCreated becomes true only after native334.
            var player = activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.PlayerNameConversation : null;
            if (player == null && relationship.PlayerPresent && playerState != null && profile != null)
                player = new LovePlusLoverPlayerNameSession(playerState, lover, profile, catalog, SetText);
            if (player != null)
            {
                var playerOwner = player;
                player.RebindInputs(new LovePlusLoverPlayerNameSession.Inputs
                {
                    ReadFriendshipLevel = girl =>
                    {
                        Validate();
                        if (!relationship.RelationshipPresent || (lover.NativeMode != 2 && lover.NativeMode != 3)) return 0;
                        if (!lover.HasNativeRecord) throw new NotSupportedException("The Lover calling-name record is unknown.");
                        return lover.GirlId == girl ? LovePlusLoverFeelingTick.FriendshipLevel(unchecked((uint)(lover.Friendship ??
                            throw new NotSupportedException("The actual Lover friendship is unknown.")))) : 0;
                    },
                    ResetDailyRelationship = girl =>
                    {
                        Validate();
                        if (!relationship.RelationshipPresent || (lover.NativeMode != 2 && lover.NativeMode != 3)) return;
                        if (!lover.HasNativeRecord) throw new NotSupportedException("The Lover calling-name record is unknown.");
                        if (lover.GirlId == girl)
                            (lover.DailyRelationship ?? throw new NotSupportedException("The actual Lover name timers are unknown.")).ResetCounters();
                    },
                    Random = bound => LovePlusScriptRandomCommands.ReadBounded(runtime, bound),
                    WriteBitFlag = (id, value) =>
                    {
                        Validate();
                        if (flags.BitOwnerPresent == false) return;
                        if (flags.BitOwnerPresent != true || flags.BitState == null)
                            throw new NotSupportedException("The Process Bit bank is unknown.");
                        flags.BitState.WriteBitFlag(id, value);
                    },
                    ReadNicknameQualification = index =>
                    {
                        Validate();
                        if (index == 8)
                        {
                            if (flags.BitOwnerPresent == false) return true;
                            if (flags.BitOwnerPresent != true || flags.BitState == null)
                                throw new NotSupportedException("The Process nickname Bit owner is unknown.");
                            return flags.BitState.ReadBitFlag(0x04000022) != 0;
                        }
                        if (index == 4 || index == 12)
                        {
                            //Process+94 Conversation is independent of the
                            //Player used for the NameCode and four abilities.
                            if (conversationPresent == false) return true;
                            if (conversationPresent != true || conversationState == null)
                                throw new NotSupportedException("The actual Process Conversation owner is unknown.");
                            if (!new LovePlusLoverStatisticsState(conversationState).TryReadCallingNameCount(out var conversations))
                                throw new NotSupportedException("The actual Process Conversation counter is unknown.");
                            return LovePlusLoverPlayerNameSession.EvaluateCounterQualification(index, conversations);
                        }
                        if (index == 18)
                        {
                            var balance = readWallet != null ? readWallet() : fallbackLover.Wallet?.balance;
                            if (!balance.HasValue) throw new NotSupportedException("The actual Player wallet is unknown.");
                            return LovePlusLoverPlayerNameSession.EvaluateCounterQualification(index, unchecked((uint)balance.Value));
                        }
                        if (index == 14 || index == 20)
                        {
                            if (specialItemPresent == false) return true;
                            if (specialItemPresent != true || specialItemState == null)
                                throw new NotSupportedException("The actual Process SpecialItem owner is unknown.");
                            var special = new LovePlusLoverSpecialItemState(specialItemState);
                            if (index == 14)
                            {
                                if (!special.TryOwns(6, out var acquired))
                                    throw new NotSupportedException("The actual Process SpecialItem acquired bank is unknown.");
                                return acquired;
                            }
                            var owned = 0;
                            for (uint item = 1; item < 167; item++)
                            {
                                if (!special.TryOwns(item, out var hasItem))
                                    throw new NotSupportedException("The actual Process SpecialItem bank is unknown.");
                                if (hasItem) owned++;
                            }
                            return owned > 49;
                        }
                        var map = PlayerCallingNameMapRequirement(index);
                        if (map.HasValue)
                        {
                            var gate = LovePlusGirlsRoomQueryCommands.ObserveProcessMapPresence(runtime) ??
                                throw new NotSupportedException("The actual Process+b4 Map gate is unknown.");
                            if (!gate) return true;
                            if (!callingNameGlobalMapObserved) throw new NotSupportedException("The actual global Map is unknown.");
                            if (callingNameGlobalMapSource == null) return true;
                            return ReadCallingNameMapCount(map.Value.group, map.Value.spot) > map.Value.threshold;
                        }
                        return playerOwner.EvaluateQualificationDefault(index);
                    }
                });
            }
            var herOwner = her;
            LovePlusCallingNameCommands.Bind(runtime, new LovePlusCallingNameCommands.Inputs
            {
                ProcessPresent = true,
                ProcessOwner = (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime,
                HerSession = her, PlayerSession = player,
                CreatePlayer = () => throw new NotSupportedException("Calling names require the actual Player and Profile owners."),
                RefreshHerNames = herOwner.CommitSelected,
                ShowHer = owner => owner == null ? throw new NotSupportedException("Original HerName selection has no candidate child.") :
                    ShowLoverCallingNameSelection(959, owner.Candidates.Count, owner.Label),
                ShowPlayer = owner => owner == null ? throw new NotSupportedException("Original PlayerName selection has no candidate child.") :
                    ShowLoverCallingNameSelection(973, owner.Candidates.Count, owner.Label),
                ReadCafeToken = () => runtime.LoverOrdinaryEvents?.CafeToken ??
                    (activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.Talk?.CafeToken :
                        activePlayMode == DemoPlayMode.CallingDate ? callingDateSession.SelectedCafeToken :
                        activePlayMode == DemoPlayMode.LoverArchiveReplay ? loverArchiveEvent?.CafeToken : null),
                CloseSelection = _ => CloseCallingNameSelection(runtime), Validate = Validate
            });
        }

        private byte ReadCallingNameMapCount(uint group, int spot)
        {
            if (!callingNameGlobalMapObserved) throw new NotSupportedException("The actual global calling-name Map is unknown.");
            return callingNameGlobalMapSource == null ? (byte)0 : LovePlusFriendSpotCounts.Read(callingNameGlobalMapSource, group, spot);
        }

        private static (uint group, int spot, int threshold)? PlayerCallingNameMapRequirement(int index) => index switch
        {
            2 => (2u, 10202, 1), 6 => (0u, 10603, 49), 7 => (0u, 10603, 29),
            10 => (2u, 10204, 19), 15 => (2u, 206, 19), 16 => (2u, 307, 9), 17 => (2u, 10201, 19),
            21 => (0u, 11101, 29), 22 => (0u, 11103, 29), 23 => (0u, 11102, 29), _ => null
        };

        private void RefreshCallingNameVoiceBinding()
        {
            if (callingNameRuntime == null || scenarioPresentation == null) return;
            var runtime = callingNameRuntime;
            if (ReferenceEquals(scenarioPresentation.SpecialVoiceResolver, callingNameVoiceResolver)) return;
            callingNamePreviousVoiceResolver = scenarioPresentation.SpecialVoiceResolver;
            var previous = callingNamePreviousVoiceResolver;
            callingNameVoiceResolver = selector =>
            {
                var child = LovePlusCallingNameCommands.PlayerForProcess(runtime);
                if (child?.IsCreated == true)
                    return activePlayMode == DemoPlayMode.LoverDate ? child.ResolveNativeDateVoice(selector) : child.ResolveNativeVoice(selector);
                return previous?.Invoke(selector);
            };
            scenarioPresentation.SpecialVoiceResolver = callingNameVoiceResolver;
        }

        private void CloseCallingNameSelection(ScenarioRuntime runtime)
        {
            if (!ReferenceEquals(callingNameMenuRuntime, runtime)) return;
            if (callingNameMenuRoot != null && ReferenceEquals(loverDateMenu, callingNameMenuRoot)) HideLoverDateMenu();
            callingNameMenuRuntime = null; callingNameMenuTicket = null; callingNameMenuRoot = null;
        }

        private void RetireCallingNameCommands()
        {
            var runtime = callingNameRuntime;
            LovePlusCallingNameCommands.Retire(runtime);
            CloseCallingNameSelection(runtime);
            if (scenarioPresentation != null && ReferenceEquals(scenarioPresentation.SpecialVoiceResolver, callingNameVoiceResolver))
                scenarioPresentation.SpecialVoiceResolver = callingNamePreviousVoiceResolver;
            callingNameRuntime = null; callingNameVoiceResolver = callingNamePreviousVoiceResolver = null;
        }
    }
}
