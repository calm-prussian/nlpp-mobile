using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Retail6d357c/6d29c0/6cfab4 read-only ability allocation view.
    /// TextResource numbers are hexadecimal category IDs, not decimal labels.</summary>
    public sealed partial class LovePlusLoverDateAbilityPreview
    {
        public sealed class Context
        {
            internal Context(int map, DateTime clock, int originalMapAxis, int[] requirements,
                ushort? mapTextTable, int? mapTextIndex)
            {
                Map = map; RequirementClock = clock; OriginalMapAxis = originalMapAxis;
                RequiredGrades = Array.AsReadOnly((int[])requirements.Clone());
                MapTextTable = mapTextTable; MapTextIndex = mapTextIndex;
            }
            public int Map { get; }
            public DateTime RequirementClock { get; }
            public int OriginalMapAxis { get; }
            public IReadOnlyList<int> RequiredGrades { get; }
            public ushort? MapTextTable { get; }
            public int? MapTextIndex { get; }
        }

        public sealed class PlanSlot
        {
            internal PlanSlot(int effect) { EffectId = effect; IconIndex = effect < 0 ? (int?)null : IconIndices[effect]; }
            public int EffectId { get; }
            public int? IconIndex { get; }
            public bool IsEmpty => EffectId < 0;
            //3402ac's freshly zeroed level array uses full opacity for each
            //present effect; it does not invent disabled or stronger badges.
            public byte DisplayState => 0;
        }

        public sealed class Detail
        {
            internal Detail(int effect) { EffectId = effect; }
            public int EffectId { get; }
            public int IconIndex => IconIndices[EffectId];
            public ushort TitleTable => 0x6200;
            public int TitleIndex => EffectId;
            public ushort BodyTable => 0x6201;
            public int BodyIndex => EffectId;
        }

        public sealed class Reward
        {
            internal Reward(int skill) { SkillId = skill; }
            public int SkillId { get; }
            public ushort TitleTable => 0x6202;
            public int TitleIndex => SkillId;
        }

        private static readonly IReadOnlyList<Detail> details = CreateDetails();
        public Context Location { get; private set; }
        public IReadOnlyList<int> AvailableGrades { get; private set; }
        public IReadOnlyList<int> SelectedGrades { get; private set; }
        public LovePlusLoverDatePowerRules.Result Power { get; private set; }
        public IReadOnlyList<PlanSlot> PlanSlots { get; private set; }
        public IReadOnlyList<Reward> Rewards { get; private set; }
        public IReadOnlyList<Detail> Details => details;
        public bool MeetsRequirements { get; private set; }
        public int? RecommendedAxis { get; private set; }
        public int? RecommendedGrade { get; private set; }

        public static LovePlusLoverDateAbilityPreview Create(int[] selected, int[] available, int[] biorhythm,
            int dateType, bool meetsRequirements, bool alternateSkills, Context context = null)
        {
            if (available == null || available.Length != 4) throw new ArgumentException("Four available grades are required.");
            if (selected == null || selected.Length != 4) throw new ArgumentException("Four selected grades are required.");
            for (var axis = 0; axis < 4; axis++)
                if (available[axis] < 0 || available[axis] > 6 || selected[axis] < 0 || selected[axis] > available[axis])
                    throw new ArgumentOutOfRangeException(nameof(selected));
            if (context != null)
            {
                var required = true;
                for (var axis = 0; axis < 4; axis++)
                    if (selected[axis] < context.RequiredGrades[axis]) required = false;
                if (required != meetsRequirements)
                    throw new InvalidOperationException("Ability preview lost its original requirement owner.");
            }
            var power = LovePlusLoverDatePowerRules.Evaluate(selected, biorhythm, dateType, meetsRequirements, alternateSkills);
            var slots = new PlanSlot[12];
            var next = 0;
            for (var effect = 0; effect < 18 && next < slots.Length; effect++)
                if (power.HasEffect(effect)) slots[next++] = new PlanSlot(effect);
            while (next < slots.Length) slots[next++] = new PlanSlot(-1);
            var rewards = new List<Reward>();
            foreach (var skill in power.Skills) if (skill != 28) rewards.Add(new Reward(skill));
            var result = new LovePlusLoverDateAbilityPreview
            {
                Location = context, AvailableGrades = Array.AsReadOnly((int[])available.Clone()),
                SelectedGrades = Array.AsReadOnly((int[])selected.Clone()), Power = power,
                PlanSlots = Array.AsReadOnly(slots), Rewards = rewards.AsReadOnly(), MeetsRequirements = meetsRequirements
            };
            if (context != null)
            {
                var first = -1;
                for (var axis = 0; axis < 4 && first < 0; axis++)
                    if (context.RequiredGrades[axis] >= 0) first = axis;
                result.RecommendedAxis = first < 0 ? 0 : first;
                //6d29c0 reads the original MapParam axis for the count. For
                //programme axis-1, actual363ce0's prologue left savedLR006d2a98
                //at callerSP-4: callerSP[-1] is0 even with a poisoned stack.
                result.RecommendedGrade = first < 0 ? 6 : context.OriginalMapAxis >= 0 && context.OriginalMapAxis < 4
                    ? context.RequiredGrades[context.OriginalMapAxis] : context.OriginalMapAxis == -1 ? 0 : (int?)null;
            }
            return result;
        }

        private static IReadOnlyList<Detail> CreateDetails()
        {
            var result = new Detail[18];
            for (var effect = 0; effect < result.Length; effect++) result[effect] = new Detail(effect);
            return Array.AsReadOnly(result);
        }
    }
}
