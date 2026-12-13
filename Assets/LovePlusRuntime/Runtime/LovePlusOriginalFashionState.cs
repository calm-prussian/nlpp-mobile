using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// A state-only reconstruction of the original Fashion owner fields touched by
    /// native commands 0x24..0x31. It deliberately does not publish Unity visuals.
    /// </summary>
    public sealed class LovePlusOriginalFashionState
    {
        private sealed class CharacterState
        {
            public readonly short?[] ClothSelectors = new short?[4];
            public readonly byte[] ClothVariants = new byte[4];
            public readonly short?[] ItemSelectors = new short?[7];
            public sbyte HairField02;
            public sbyte HairField04;
            public short? HairSelector;
            public readonly byte[] HairColor = new byte[3];
            public sbyte SuntanMode;
            public byte SuntanLevel;
            public byte CoordinateContext;
            public byte LockMode;
            public byte Mp3Equip;
            public byte CoatEquip;
            public byte OuterEquip;
        }

        private readonly CharacterState[] characters =
        {
            new CharacterState(),
            new CharacterState(),
            new CharacterState()
        };
        private readonly LovePlusFashionDocument database;
        private readonly LovePlusFashionCoordinateResolver coordinateResolver;
        private readonly ScenarioGameState savedState;

        public LovePlusOriginalFashionState(LovePlusFashionDocument fashionDatabase, ScenarioGameState gameState = null)
        {
            database = fashionDatabase ??
                throw new ArgumentNullException(nameof(fashionDatabase));
            coordinateResolver = new LovePlusFashionCoordinateResolver(database);
            savedState = gameState ?? new ScenarioGameState();
            Reset();
        }

        public bool PresentBoxVisible { get; private set; }

        /// <summary>
        /// Selects the branch used by the recovered present-box initializer. Zero
        /// matches the portable startup state; one is exposed for parity testing.
        /// </summary>
        public byte PresentBoxRuntimeParity { get; set; }

        public void Reset()
        {
            for (var index = 0; index < characters.Length; index++)
            {
                characters[index] = CreateInitialCharacter(checked((uint)index));
            }
            PresentBoxVisible = false;
            PresentBoxRuntimeParity = 0;
        }

        public LovePlusOriginalFashionSnapshot Capture(uint storyGirlAxis)
        {
            var state = RequireCharacter(storyGirlAxis);
            return new LovePlusOriginalFashionSnapshot(
                storyGirlAxis,
                state.ClothSelectors,
                state.ClothVariants,
                state.ItemSelectors,
                state.HairField02,
                state.HairField04,
                state.HairSelector,
                state.HairColor,
                state.SuntanMode,
                state.SuntanLevel,
                state.CoordinateContext,
                state.LockMode,
                state.Mp3Equip,
                state.CoatEquip,
                state.OuterEquip);
        }

        public LovePlusOriginalFashionTransition Execute(
            uint functionId,
            IReadOnlyList<uint> arguments)
        {
            if (arguments == null)
            {
                throw new ArgumentNullException(nameof(arguments));
            }
            if (functionId < 36u || functionId > 49u)
            {
                return null;
            }

            var targetGirl = TargetGirl(functionId, arguments);
            var before = targetGirl.HasValue
                ? Capture(targetGirl.Value)
                : null;
            var presentBefore = PresentBoxVisible;
            var note = ExecuteFashionCommand(functionId, arguments);
            var after = targetGirl.HasValue
                ? Capture(targetGirl.Value)
                : null;
            return new LovePlusOriginalFashionTransition(
                functionId,
                targetGirl,
                before,
                after,
                presentBefore,
                PresentBoxVisible,
                functionId is 37 or 38 or 45 or 46 or 48 or 49 ? (uint)arguments.Count : 1u,
                note);
        }

        public string FormatAllCharacters()
        {
            var lines = new List<string>
            {
                "原版 Fashion owner 镜像（状态层，尚未驱动模型）"
            };
            for (var index = 0; index < characters.Length; index++)
            {
                lines.Add(Capture(checked((uint)index)).FormatCompact());
            }
            lines.Add(
                $"礼盒显隐请求 visible={(PresentBoxVisible ? 1 : 0)} " +
                $"runtimeParity={PresentBoxRuntimeParity & 1}");
            return string.Join("\n", lines);
        }

        private string ExecuteFashionCommand(
            uint functionId,
            IReadOnlyList<uint> arguments)
        {
            switch (functionId)
            {
                case 36:
                    return SetCloth(arguments);
                case 37:
                    return AddItem(arguments);
                case 38:
                    return RemoveItem(arguments);
                case 39:
                    return ClearItems(arguments);
                case 40:
                    return SetHairType(arguments);
                case 41:
                    return SetHairColor(arguments);
                case 42:
                    return SetSuntan(arguments);
                case 43:
                    return Coordinate(arguments);
                case 44:
                    return SetLockMode(arguments);
                case 45:
                    return SetMp3Equip(arguments);
                case 46:
                    return SetCoatEquip(arguments);
                case 47:
                    return SetOuterEquip(arguments);
                case 48:
                    return InitializePresentBox(arguments);
                case 49:
                    return SetPresentBoxVisible(arguments);
                default:
                    return "原版成功 no-op";
            }
        }

        private string SetCloth(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out var girl, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            var selector = ToS16(arguments[arguments.Count - 2]);
            var variant = arguments.Count >= 3
                ? ToU8(arguments[arguments.Count - 3])
                : (byte)0;
            state.CoordinateContext = 0;
            if (selector < 0 || !database.TryResolveCloth(
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                    checked((uint)selector),
                    variant,
                    out var resolution))
            {
                return $"cloth {selector}/v{variant} 未解析；coordinate 已清零";
            }
            var slot = ClothSlotForRecord(resolution.Record);
            state.ClothSelectors[slot] = selector;
            state.ClothVariants[slot] = variant;
            if (slot == 0 || slot == 3)
            {
                for (var itemSlot = 4; itemSlot <= 6; itemSlot++)
                {
                    state.ItemSelectors[itemSlot] = null;
                }
            }
            if (resolution.Record.linked_leg_selector >= 0)
            {
                state.ClothSelectors[2] =
                    checked((short)resolution.Record.linked_leg_selector);
                state.ClothVariants[2] = 0;
            }
            if (slot == 3 && !state.ClothSelectors[0].HasValue &&
                database.TryGetCoordinateBodyFallback(
                    girl,
                    state.ClothSelectors[1].HasValue,
                    out var fallbackSelector))
            {
                state.ClothSelectors[0] = checked((short)fallbackSelector);
                state.ClothVariants[0] = 0;
                if (database.TryResolveCloth(
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                        fallbackSelector,
                        0,
                        out var fallback) &&
                    fallback.Record.linked_leg_selector >= 0)
                {
                    state.ClothSelectors[2] = checked(
                        (short)fallback.Record.linked_leg_selector);
                    state.ClothVariants[2] = 0;
                }
            }
            return $"cloth slot {slot} ← {selector}/v{variant}";
        }

        private string AddItem(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            return AddItemToState(
                state,
                ToS16(arguments[arguments.Count - 2]));
        }

        private static string AddItemToState(CharacterState state, short selector)
        {
            if (selector == -1) return "item -1：空槽标记";
            if (state.ItemSelectors.Any(value => value == selector))
            {
                return $"item {selector} 已存在：原版成功 no-op";
            }
            for (var slot = 4; slot <= 6; slot++)
            {
                if (!state.ItemSelectors[slot].HasValue)
                {
                    state.ItemSelectors[slot] = selector;
                    return $"item slot {slot} ← {selector}";
                }
            }
            state.ItemSelectors[4] = selector;
            return $"item slot 4 ← {selector}";
        }

        private string RemoveItem(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            var selector = ToS16(arguments[arguments.Count - 2]);
            var slot = Array.IndexOf(state.ItemSelectors, selector == -1 ? (short?)null : selector);
            if (slot < 0) return $"item {selector} 不存在：原版成功 no-op";
            state.ItemSelectors[slot] = null;
            return $"item slot {slot} 已清除";
        }

        private string ClearItems(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 1, out _, out var state))
            {
                return "argc < 1 或 girl 无效：原版成功 no-op";
            }
            Array.Clear(state.ItemSelectors, 0, state.ItemSelectors.Length);
            return "item slots 0..6 全部清空";
        }

        private string SetHairType(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 1, out var girl, out var state))
            {
                return "argc < 1 或 girl 无效：原版成功 no-op";
            }
            database.TryGetFashionHairDefault(girl, out var defaults);
            var saved = savedState.ReadSavedAppearance(girl);
            state.HairField02 = ToS8(LovePlusSavedAppearance.ResolveHairArgument(
                arguments.Count >= 2 ? arguments[arguments.Count - 2] : (uint?)null,
                saved?.hair_field02) ?? unchecked((uint)defaults.hair_lookup_field_02));
            state.HairField04 = ToS8(LovePlusSavedAppearance.ResolveHairArgument(
                arguments.Count >= 3 ? arguments[arguments.Count - 3] : (uint?)null,
                saved?.hair_field04) ?? unchecked((uint)defaults.hair_lookup_field_04));
            if (state.HairField02 >= 0 && state.HairField04 >= 0 &&
                database.TryResolveHair(
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                    checked((uint)state.HairField02),
                    checked((uint)state.HairField04),
                    out var resolution))
            {
                state.HairSelector = checked((short)resolution.Selector);
                return $"hair selector ← {resolution.Selector}";
            }
            state.HairSelector = null;
            return "hair tuple 未解析；保留 tuple，selector 置空";
        }

        private string SetHairColor(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 4, out _, out var state))
            {
                return "argc < 4 或 girl 无效：原版成功 no-op";
            }
            state.HairColor[0] = ToU8(arguments[arguments.Count - 2]);
            state.HairColor[1] = ToU8(arguments[arguments.Count - 3]);
            state.HairColor[2] = ToU8(arguments[arguments.Count - 4]);
            return $"hair RGB ← {string.Join("/", state.HairColor)}";
        }

        private string SetSuntan(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out var girl, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            LovePlusSavedAppearance.Resolve(arguments[arguments.Count - 2],
                arguments.Count >= 3 ? arguments[arguments.Count - 3] : (uint?)null,
                savedState.ReadSavedAppearance(girl), out var mode, out var level);
            state.SuntanMode = mode;
            state.SuntanLevel = level;
            return $"suntan ← {state.SuntanMode}/{state.SuntanLevel}";
        }

        private string Coordinate(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out var girl, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            var context = ToU8(arguments[arguments.Count - 2]);
            var result = coordinateResolver.Resolve(
                girl, context, state.LockMode);
            if (result.Locked)
            {
                return $"lock={state.LockMode}：coordinate {context} 被原版拦截";
            }
            state.CoordinateContext = result.Context;
            if (result.Resolved)
            {
                foreach (var assignment in result.Assignments)
                {
                    state.ClothSelectors[assignment.Slot] =
                        checked((short)assignment.Selector);
                    state.ClothVariants[assignment.Slot] =
                        checked((byte)assignment.Variant);
                }
                return $"context {context}；{result.Branch} " +
                    string.Join(", ", result.Assignments.Select(value =>
                        $"slot {value.Slot} ← {value.Selector}/v{value.Variant}"));
            }
            return $"context {context}；{result.Branch}，未伪造 composition";
        }

        private string SetLockMode(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            state.LockMode = ToU8(arguments[arguments.Count - 2]);
            return $"lock raw byte ← {state.LockMode}";
        }

        private string SetMp3Equip(IReadOnlyList<uint> arguments)
        {
            if (arguments.Count < 1)
            {
                return "argc < 1：原版成功 no-op";
            }
            characters[1].Mp3Equip = ToU8(arguments[arguments.Count - 1]);
            return $"固定 story girl 1 MP3 ← {characters[1].Mp3Equip}";
        }

        private string SetCoatEquip(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            state.CoatEquip = ToU8(arguments[arguments.Count - 2]);
            return $"coat raw byte ← {state.CoatEquip}";
        }

        private string SetOuterEquip(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            state.OuterEquip = arguments[arguments.Count - 2] == 0 ? (byte)0 : (byte)1;
            return $"outer bool byte ← {state.OuterEquip}";
        }

        private string InitializePresentBox(IReadOnlyList<uint> arguments)
        {
            if (!TryGetGirl(arguments, 2, out _, out var state))
            {
                return "argc < 2 或 girl 无效：原版成功 no-op";
            }
            var option = arguments[arguments.Count - 2] != 0;
            var selector = PresentBoxRuntimeParity == 0
                ? (short)(option ? 2 : 1)
                : (short)(option ? 1 : 0);
            return "present-box " + AddItemToState(state, selector);
        }

        private string SetPresentBoxVisible(IReadOnlyList<uint> arguments)
        {
            if (arguments.Count < 2)
            {
                return "argc < 2：原版成功 no-op";
            }
            PresentBoxVisible = arguments[arguments.Count - 2] != 0;
            return $"礼盒显隐请求 visible ← {(PresentBoxVisible ? 1 : 0)}；girl 参数被忽略";
        }

        private CharacterState CreateInitialCharacter(uint storyGirlAxis)
        {
            if (!database.TryGetInitialAppearance(storyGirlAxis, out var appearance) ||
                !database.TryGetFashionHairDefault(storyGirlAxis, out var hairDefault))
            {
                throw new InvalidOperationException(
                    $"Fashion initial state is missing for story girl {storyGirlAxis}.");
            }
            var state = new CharacterState
            {
                HairField02 = checked((sbyte)hairDefault.hair_lookup_field_02),
                HairField04 = checked((sbyte)hairDefault.hair_lookup_field_04),
                HairSelector = null
            };
            for (var index = 0; index < state.HairColor.Length; index++)
            {
                state.HairColor[index] =
                    checked((byte)appearance.hair_color_rgb[index]);
            }
            return state;
        }

        private static uint? TargetGirl(
            uint functionId,
            IReadOnlyList<uint> arguments)
        {
            if (functionId == 45u)
            {
                return arguments.Count >= 1 ? 1u : (uint?)null;
            }
            if (functionId == 49u)
            {
                return null;
            }
            var minimum = functionId == 39u || functionId == 40u ? 1 :
                functionId == 41u ? 4 : 2;
            if (arguments.Count < minimum)
            {
                return null;
            }
            var girl = arguments[arguments.Count - 1];
            return girl < LovePlusCharacterAxes.CharacterCount
                ? girl
                : (uint?)null;
        }

        private bool TryGetGirl(
            IReadOnlyList<uint> arguments,
            int minimumArguments,
            out uint girl,
            out CharacterState state)
        {
            if (arguments.Count >= minimumArguments)
            {
                girl = arguments[arguments.Count - 1];
                if (girl < checked((uint)characters.Length))
                {
                    state = characters[checked((int)girl)];
                    return true;
                }
            }
            girl = 0;
            state = null;
            return false;
        }

        private CharacterState RequireCharacter(uint storyGirlAxis)
        {
            if (storyGirlAxis >= characters.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(storyGirlAxis), storyGirlAxis,
                    "LovePlus story girl axis must be 0..2.");
            }
            return characters[checked((int)storyGirlAxis)];
        }

        private static int ClothSlotForRecord(
            LovePlusFashionRecordData record)
        {
            if (record.family == "leg")
            {
                return 2;
            }
            switch (record.type)
            {
                case 2:
                    return 1;
                case 3:
                    return 3;
                case 0:
                case 1:
                case 4:
                    return 0;
                default:
                    return 2;
            }
        }

        private static byte ToU8(uint value) => checked((byte)(value & 0xffu));
        private static sbyte ToS8(uint value) => unchecked((sbyte)(value & 0xffu));
        private static short ToS16(uint value) => unchecked((short)(value & 0xffffu));
    }

    public sealed class LovePlusOriginalFashionSnapshot
    {
        internal LovePlusOriginalFashionSnapshot(
            uint storyGirlAxis,
            IEnumerable<short?> clothSelectors,
            IEnumerable<byte> clothVariants,
            IEnumerable<short?> itemSelectors,
            sbyte hairField02,
            sbyte hairField04,
            short? hairSelector,
            IEnumerable<byte> hairColor,
            sbyte suntanMode,
            byte suntanLevel,
            byte coordinateContext,
            byte lockMode,
            byte mp3Equip,
            byte coatEquip,
            byte outerEquip)
        {
            StoryGirlAxis = storyGirlAxis;
            ClothSelectors = clothSelectors.ToArray();
            ClothVariants = clothVariants.ToArray();
            ItemSelectors = itemSelectors.ToArray();
            HairField02 = hairField02;
            HairField04 = hairField04;
            HairSelector = hairSelector;
            HairColor = hairColor.ToArray();
            SuntanMode = suntanMode;
            SuntanLevel = suntanLevel;
            CoordinateContext = coordinateContext;
            LockMode = lockMode;
            Mp3Equip = mp3Equip;
            CoatEquip = coatEquip;
            OuterEquip = outerEquip;
        }

        public uint StoryGirlAxis { get; }
        public IReadOnlyList<short?> ClothSelectors { get; }
        public IReadOnlyList<byte> ClothVariants { get; }
        public IReadOnlyList<short?> ItemSelectors { get; }
        public sbyte HairField02 { get; }
        public sbyte HairField04 { get; }
        public short? HairSelector { get; }
        public IReadOnlyList<byte> HairColor { get; }
        public sbyte SuntanMode { get; }
        public byte SuntanLevel { get; }
        public byte CoordinateContext { get; }
        public byte LockMode { get; }
        public byte Mp3Equip { get; }
        public byte CoatEquip { get; }
        public byte OuterEquip { get; }

        public string FormatCompact()
        {
            var name = StoryGirlAxis == 0 ? "爱花" :
                StoryGirlAxis == 1 ? "凛子" : "宁宁";
            var cloth = string.Join(
                "/",
                ClothSelectors.Select((value, index) => value.HasValue
                    ? $"{value.Value}:v{ClothVariants[index]}"
                    : "-"));
            var items = string.Join(
                "/",
                ItemSelectors.Select(value => value?.ToString() ?? "-"));
            return
                $"G{StoryGirlAxis}{name} cloth[{cloth}] item[{items}] " +
                $"hair={HairField02}/{HairField04}" +
                (HairSelector.HasValue ? $"→{HairSelector.Value}" : "→base") +
                $" RGB={string.Join("/", HairColor)} tan={SuntanMode}/{SuntanLevel} " +
                $"coord={CoordinateContext} lock={LockMode} " +
                $"equip={Mp3Equip}/{CoatEquip}/{OuterEquip}";
        }

        internal bool StateEquals(LovePlusOriginalFashionSnapshot other)
        {
            return other != null &&
                ClothSelectors.SequenceEqual(other.ClothSelectors) &&
                ClothVariants.SequenceEqual(other.ClothVariants) &&
                ItemSelectors.SequenceEqual(other.ItemSelectors) &&
                HairField02 == other.HairField02 &&
                HairField04 == other.HairField04 &&
                HairSelector == other.HairSelector &&
                HairColor.SequenceEqual(other.HairColor) &&
                SuntanMode == other.SuntanMode &&
                SuntanLevel == other.SuntanLevel &&
                CoordinateContext == other.CoordinateContext &&
                LockMode == other.LockMode &&
                Mp3Equip == other.Mp3Equip &&
                CoatEquip == other.CoatEquip &&
                OuterEquip == other.OuterEquip;
        }
    }

    public sealed class LovePlusOriginalFashionTransition
    {
        internal LovePlusOriginalFashionTransition(
            uint functionId,
            uint? storyGirlAxis,
            LovePlusOriginalFashionSnapshot before,
            LovePlusOriginalFashionSnapshot after,
            bool presentBoxVisibleBefore,
            bool presentBoxVisibleAfter,
            uint returnValue,
            string note)
        {
            FunctionId = functionId;
            StoryGirlAxis = storyGirlAxis;
            Before = before;
            After = after;
            PresentBoxVisibleBefore = presentBoxVisibleBefore;
            PresentBoxVisibleAfter = presentBoxVisibleAfter;
            ReturnValue = returnValue;
            Note = note;
        }

        public uint FunctionId { get; }
        public uint? StoryGirlAxis { get; }
        public LovePlusOriginalFashionSnapshot Before { get; }
        public LovePlusOriginalFashionSnapshot After { get; }
        public bool PresentBoxVisibleBefore { get; }
        public bool PresentBoxVisibleAfter { get; }
        public string Note { get; }
        public uint ReturnValue { get; }

        public bool Changed =>
            (Before != null && !Before.StateEquals(After)) ||
            PresentBoxVisibleBefore != PresentBoxVisibleAfter;

        public string FormatCompact()
        {
            var girl = StoryGirlAxis.HasValue
                ? $"G{StoryGirlAxis.Value} "
                : string.Empty;
            return $"原版 {girl}{(Changed ? "Δ" : "no-op")}：{Note}";
        }
    }
}
