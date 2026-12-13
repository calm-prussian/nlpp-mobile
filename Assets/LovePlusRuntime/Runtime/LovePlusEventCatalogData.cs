using System;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusEventCatalogDocument
    {
        public const string Schema = "loveplus-event-catalog-v1";

        public string schema;
        public LovePlusEventDefinitionData[] definitions =
            Array.Empty<LovePlusEventDefinitionData>();

        public static LovePlusEventCatalogDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus event catalog JSON is empty.", nameof(json));
            }

            LovePlusEventCatalogDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusEventCatalogDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus event catalog JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus event catalog schema: {document?.schema ?? "<missing>"}.");
            }
            document.definitions ??= Array.Empty<LovePlusEventDefinitionData>();
            return document;
        }

        public LovePlusEventCatalog ToRuntimeCatalog()
        {
            return new LovePlusEventCatalog(
                definitions.Select(value => value?.ToRuntimeDefinition() ??
                    throw new FormatException("Event catalog contains a null definition.")));
        }
    }

    [Serializable]
    public sealed class LovePlusEventDefinitionData
    {
        public string event_id;
        public string scene_id;
        public string source_object_id;
        public string scenario_ir;
        public int object_index;
        public int entry_selector;
        public int not_before_day;
        public int not_after_day;
        public int day_part = -1;
        public int girl_selector = -1;
        public int minimum_friendship = -1;
        public int minimum_tokimeki = -1;
        public int priority;
        public bool repeatable;
        public LovePlusFlagRequirementData[] required_bit_flags =
            Array.Empty<LovePlusFlagRequirementData>();
        public LovePlusEventEvidenceData evidence;

        internal LovePlusEventDefinition ToRuntimeDefinition()
        {
            var expectedObjectId = $"{scene_id}:object:{object_index:D4}";
            if (source_object_id != expectedObjectId)
            {
                throw new FormatException(
                    $"Event {event_id ?? "<missing>"} source object is {source_object_id ?? "<missing>"}; expected {expectedObjectId}.");
            }
            if (string.IsNullOrWhiteSpace(scenario_ir))
            {
                throw new FormatException(
                    $"Event {event_id ?? "<missing>"} has no Scenario IR resource path.");
            }
            if (evidence == null || string.IsNullOrWhiteSpace(evidence.object_identity) ||
                string.IsNullOrWhiteSpace(evidence.runtime) ||
                string.IsNullOrWhiteSpace(evidence.eligibility) ||
                string.IsNullOrWhiteSpace(evidence.original_event_role))
            {
                throw new FormatException(
                    $"Event {event_id ?? "<missing>"} has incomplete scheduling evidence.");
            }

            var requirements = (required_bit_flags ?? Array.Empty<LovePlusFlagRequirementData>())
                .Select(value => value?.ToRuntimeRequirement() ??
                    throw new FormatException($"Event {event_id} has a null bit-flag requirement."))
                .ToArray();
            return new LovePlusEventDefinition(
                event_id,
                scene_id,
                object_index,
                entry_selector,
                not_before_day,
                not_after_day,
                day_part,
                girl_selector,
                minimum_friendship,
                minimum_tokimeki,
                priority,
                repeatable,
                requirements,
                scenario_ir);
        }
    }

    [Serializable]
    public sealed class LovePlusFlagRequirementData
    {
        public uint flag_id;
        public uint expected_value;

        internal LovePlusFlagRequirement ToRuntimeRequirement() =>
            new LovePlusFlagRequirement(flag_id, expected_value);
    }

    [Serializable]
    public sealed class LovePlusEventEvidenceData
    {
        public string object_identity;
        public string runtime;
        public string eligibility;
        public string original_event_role;
    }
}
