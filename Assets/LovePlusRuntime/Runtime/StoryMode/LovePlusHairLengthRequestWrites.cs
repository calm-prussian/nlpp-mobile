using System;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Only the fields347/932 authorize in a narrow phone/Quiz
    /// activity. No other appearance, growth or parameter writes are added to
    /// that activity's existing publication contract.</summary>
    public sealed class LovePlusHairLengthRequestWrites
    {
        private readonly LovePlusLoverModeState source, work;
        private readonly JObject baseline;
        private bool request, reset, validated, committed;

        public LovePlusHairLengthRequestWrites(LovePlusLoverModeState source, LovePlusLoverModeState work)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.work = work ?? throw new ArgumentNullException(nameof(work));
            baseline = Fields(source);
        }

        public void RecordWrite(uint native, LovePlusLoverModeState owner)
        {
            ValidateOwner(owner);
            if (native == 347) request = true;
            else if (native == 932) reset = true;
            else throw new ArgumentOutOfRangeException(nameof(native));
        }

        public void ValidateOwner(LovePlusLoverModeState owner)
        {
            if (validated || committed || !ReferenceEquals(owner, work))
                throw new InvalidOperationException("Hair length activity retired or has begun publication.");
        }

        public void ValidateCommit()
        {
            if (committed) throw new InvalidOperationException("Hair length activity already published.");
            if (request || reset)
            {
                if (source.FashionRelationship?.flags_84?.Length != 20 || work.FashionRelationship?.flags_84?.Length != 20 ||
                    request && (source.Appearance == null || work.Appearance == null))
                    throw new NotSupportedException("The actual hair length publication fields are unavailable.");
                if (source.NativeMode != work.NativeMode || source.GirlId != work.GirlId || source.HasNativeRecord != work.HasNativeRecord ||
                    !JToken.DeepEquals(Selected(baseline), Selected(Fields(source))))
                    throw new InvalidOperationException("The source hair length fields changed during the activity.");
            }
            validated = true;
        }

        public void Commit()
        {
            if (!validated || committed) throw new InvalidOperationException("Hair length publication requires a validated activity.");
            if (request)
            {
                source.Appearance.hair_211 = work.Appearance.hair_211;
                source.Appearance.cooldown_31a = work.Appearance.cooldown_31a;
                source.FashionRelationship.growth_value_7c = work.FashionRelationship.growth_value_7c;
                source.FashionRelationship.growth_previous_7e = work.FashionRelationship.growth_previous_7e;
                source.FashionRelationship.flags_84[1] = work.FashionRelationship.flags_84[1];
                source.FashionRelationship.flags_84[2] = work.FashionRelationship.flags_84[2];
            }
            if (reset) source.FashionRelationship.flags_84[19] = work.FashionRelationship.flags_84[19];
            committed = true;
        }

        //Quiz already allows Appearance for937. Its other Relationship fields
        //remain protected; permit only writes explicitly registered by347/932.
        public void RestoreProtectedFields(LovePlusLoverModeSnapshot value, LovePlusLoverModeSnapshot expected)
        {
            if (!request && !reset) return;
            if (request)
            {
                value.fashion_relationship.growth_value_7c = expected.fashion_relationship.growth_value_7c;
                value.fashion_relationship.growth_previous_7e = expected.fashion_relationship.growth_previous_7e;
                value.fashion_relationship.flags_84[1] = expected.fashion_relationship.flags_84[1];
                value.fashion_relationship.flags_84[2] = expected.fashion_relationship.flags_84[2];
            }
            if (reset) value.fashion_relationship.flags_84[19] = expected.fashion_relationship.flags_84[19];
        }

        private JObject Selected(JObject value)
        {
            var selected = new JObject();
            if (request)
                foreach (var field in new[] { "hair211", "cooldown", "growth", "previous", "flag1", "flag2" })
                    selected[field] = value[field].DeepClone();
            if (reset) selected["flag19"] = value["flag19"].DeepClone();
            return selected;
        }

        private static JObject Fields(LovePlusLoverModeState value) => new JObject
        {
            ["hair211"] = Token(value.Appearance?.hair_211), ["cooldown"] = Token(value.Appearance?.cooldown_31a),
            ["growth"] = Token(value.FashionRelationship?.growth_value_7c),
            ["previous"] = Token(value.FashionRelationship?.growth_previous_7e),
            ["flag1"] = Flag(value, 1), ["flag2"] = Flag(value, 2), ["flag19"] = Flag(value, 19)
        };
        private static JToken Flag(LovePlusLoverModeState value, int index)
            => Token(value.FashionRelationship?.flags_84?.Length == 20 ? value.FashionRelationship.flags_84[index] : (sbyte?)null);
        private static JToken Token(object value) => value == null ? JValue.CreateNull() : JToken.FromObject(value);
    }
}
