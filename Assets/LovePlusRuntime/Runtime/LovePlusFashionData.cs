using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public static class LovePlusCharacterAxes
    {
        public const int CharacterCount = 3;

        public static int PresentationAxisFromStoryGirl(uint storyGirl)
        {
            switch (storyGirl)
            {
                case 0:
                    return 0; // Manaka
                case 1:
                    return 2; // Rinko
                case 2:
                    return 1; // Nene
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(storyGirl), storyGirl,
                        "LovePlus story girl must be 0 (Manaka), 1 (Rinko), or 2 (Nene).");
            }
        }

        public static int StoryGirlFromPresentationAxis(int presentationAxis)
        {
            switch (presentationAxis)
            {
                case 0: return 0; // Manaka
                case 1: return 2; // Nene
                case 2: return 1; // Rinko
                default:
                    throw new ArgumentOutOfRangeException(nameof(presentationAxis));
            }
        }

        public static string CharacterNameFromPresentationAxis(int presentationAxis)
        {
            switch (presentationAxis)
            {
                case 0:
                    return "manaka";
                case 1:
                    return "nene";
                case 2:
                    return "rinko";
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(presentationAxis), presentationAxis,
                        "LovePlus presentation axis must be 0 (Manaka), 1 (Nene), or 2 (Rinko).");
            }
        }
    }

    [Serializable]
    public sealed class LovePlusFashionDocument
    {
        public const string Schema = "loveplus-unity-fashion-v1";

        public string schema;
        public int selector_count;
        public int character_count;
        public LovePlusFashionResourceData[] resources = Array.Empty<LovePlusFashionResourceData>();
        public LovePlusFashionVariantResourceData[] variant_aux_resources =
            Array.Empty<LovePlusFashionVariantResourceData>();
        public LovePlusFashionCharacterData[] characters = Array.Empty<LovePlusFashionCharacterData>();
        public LovePlusFashionSnapshotData fashion_snapshot;
        public LovePlusFashionDemoVariantData[] demo_variants =
            Array.Empty<LovePlusFashionDemoVariantData>();
        public LovePlusFashionHairVisualVariantData[] hair_visual_variants =
            Array.Empty<LovePlusFashionHairVisualVariantData>();
        public LovePlusFashionItemVisualVariantData[] item_visual_variants =
            Array.Empty<LovePlusFashionItemVisualVariantData>();
        public LovePlusFashionInitialAppearanceData[] initial_appearances =
            Array.Empty<LovePlusFashionInitialAppearanceData>();
        public LovePlusFashionDefaultLowerData[] native_default_lower_components =
            Array.Empty<LovePlusFashionDefaultLowerData>();
        public LovePlusFashionHairDefaultData[] fashion_hair_defaults =
            Array.Empty<LovePlusFashionHairDefaultData>();
        public LovePlusFashionRoleDefaultDescriptorData role_default_descriptor;
        public LovePlusFashionVisibleHairAssemblyData visible_hair_assembly;
        public LovePlusFashionItemSelectorData[] item_selectors =
            Array.Empty<LovePlusFashionItemSelectorData>();
        public LovePlusFashionItemSelectorData[] observed_item_selectors =
            Array.Empty<LovePlusFashionItemSelectorData>();

        [JsonIgnore] private Dictionary<int, LovePlusFashionResourceData> resourcesBySelector;
        [JsonIgnore] private Dictionary<string, LovePlusFashionVariantResourceData>
            variantAuxResourcesByKey;
        [JsonIgnore] private Dictionary<string, LovePlusFashionRecordData> recordsByKey;
        [JsonIgnore] private Dictionary<string, LovePlusFashionRecordData> hairRecordsByTupleKey;
        [JsonIgnore] private Dictionary<string, LovePlusFashionDemoVariantData> demoVariantsByKey;
        [JsonIgnore] private Dictionary<string, LovePlusFashionHairVisualVariantData>
            hairVisualVariantsByKey;
        [JsonIgnore] private Dictionary<string, LovePlusFashionItemVisualVariantData>
            itemVisualVariantsByKey;
        [JsonIgnore] private Dictionary<uint, LovePlusFashionInitialAppearanceData>
            initialAppearancesByStoryGirl;
        [JsonIgnore] private Dictionary<uint, LovePlusFashionHairDefaultData>
            hairDefaultsByStoryGirl;
        [JsonIgnore] private Dictionary<uint, LovePlusFashionRoleDefaultDescriptorRowData>
            roleDefaultDescriptorsByStoryGirl;
        [JsonIgnore] private Dictionary<uint, LovePlusFashionVisibleHairAssemblyRowData>
            visibleHairAssemblyByStoryGirl;

        public static LovePlusFashionDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("LovePlus fashion JSON is empty.", nameof(json));
            }

            LovePlusFashionDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusFashionDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus fashion JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
            {
                throw new FormatException(
                    $"Unsupported LovePlus fashion schema: {document?.schema ?? "<missing>"}.");
            }
            document.ValidateAndIndex();
            return document;
        }

        public static LovePlusFashionDocument FromReader(TextReader input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            LovePlusFashionDocument document;
            try
            {
                using (var reader = new JsonTextReader(input) { CloseInput = false })
                {
                    var serializer = LovePlus.Content.LovePlusCatalogJson.CreateSerializer();
                    document = serializer.Deserialize<LovePlusFashionDocument>(reader);
                }
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus fashion JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema)
                throw new FormatException($"Unsupported LovePlus fashion schema: {document?.schema ?? "<missing>"}.");
            document.ValidateAndIndex();
            return document;
        }

        public bool TryResolveCloth(
            int characterAxis,
            uint selector,
            uint variant,
            out LovePlusFashionResolution resolution)
        {
            if (!TryGetClothRecord(characterAxis, selector, variant, out var record) ||
                !resourcesBySelector.TryGetValue((int)selector, out var resource))
            {
                resolution = null;
                return false;
            }
            LovePlusFashionResourceData linkedLeg = null;
            if (record.linked_leg_selector >= 0)
            {
                resourcesBySelector.TryGetValue(record.linked_leg_selector, out linkedLeg);
            }
            demoVariantsByKey.TryGetValue(
                DemoKey(characterAxis, selector, variant), out var demoVariant);
            variantAuxResourcesByKey.TryGetValue(
                VariantResourceKey(selector, variant), out var variantAuxResource);
            resolution = new LovePlusFashionResolution(
                characterAxis,
                selector,
                variant,
                record,
                resource,
                linkedLeg,
                variantAuxResource,
                demoVariant);
            return true;
        }

        public bool TryGetClothRecord(int characterAxis, uint selector, uint variant,
            out LovePlusFashionRecordData record)
        {
            EnsureIndexed();
            return recordsByKey.TryGetValue(RecordKey(characterAxis, "cloth", selector, variant), out record) ||
                recordsByKey.TryGetValue(RecordKey(characterAxis, "leg", selector, variant), out record);
        }

        //The actor loads the primary leg resource separately from its
        //variant auxiliary resource. FSP need not contain that leg variant.
        public bool TryResolveVisibleCloth(int characterAxis, uint selector, uint variant,
            out LovePlusFashionResolution resolution)
        {
            if (TryResolveCloth(characterAxis, selector, variant, out resolution)) return true;
            if (!TryResolveCloth(characterAxis, selector, 0, out var primary) || primary.Record.family != "leg")
                return false;
            variantAuxResourcesByKey.TryGetValue(VariantResourceKey(selector, variant), out var auxiliary);
            demoVariantsByKey.TryGetValue(DemoKey(characterAxis, selector, variant), out var demo);
            resolution = new LovePlusFashionResolution(characterAxis, selector, variant, primary.Record,
                primary.Resource, primary.LinkedLegResource, auxiliary, demo);
            return true;
        }

        public bool TryResolveOuterUnequippedCloth(
            int characterAxis,
            uint selector,
            uint variant,
            out LovePlusFashionResolution resolution)
        {
            if (!TryResolveCloth(
                    characterAxis, selector, variant, out var current))
            {
                resolution = null;
                return false;
            }
            if (!TryGetRawByte(current.Record, 8, out var outerFamily) ||
                !TryGetRawByte(current.Record, 9, out var outerStyle) ||
                outerFamily == 0 || outerStyle == 0)
            {
                resolution = current;
                return true;
            }

            var character = characters.First(value =>
                value.character_axis == characterAxis);
            for (var candidateSelector = 0;
                 candidateSelector < selector_count;
                 candidateSelector++)
            {
                var candidate = character.records.FirstOrDefault(value =>
                    value.family == "cloth" &&
                    value.selector == candidateSelector);
                if (candidate == null ||
                    !TryGetRawByte(candidate, 8, out var candidateFamily) ||
                    !TryGetRawByte(candidate, 9, out var candidateStyle) ||
                    candidateFamily != outerFamily || candidateStyle != 0)
                {
                    continue;
                }
                if (TryResolveCloth(
                        characterAxis,
                        checked((uint)candidate.selector),
                        checked((uint)candidate.variant),
                        out resolution))
                {
                    return true;
                }
            }

            resolution = current;
            return true;
        }

        public bool TryGetResource(uint selector, out LovePlusFashionResourceData resource)
        {
            EnsureIndexed();
            if (selector <= int.MaxValue)
            {
                return resourcesBySelector.TryGetValue((int)selector, out resource);
            }
            resource = null;
            return false;
        }

        public bool TryGetItemSelector(
            uint selector,
            out LovePlusFashionItemSelectorData item)
        {
            EnsureIndexed();
            if (selector < item_selectors.Length)
            {
                item = item_selectors[checked((int)selector)];
                return item != null;
            }
            item = null;
            return false;
        }

        public bool TryResolveItemVisual(
            uint storyGirl,
            uint selector,
            out LovePlusFashionItemVisualVariantData resolution)
        {
            EnsureIndexed();
            if (storyGirl >= LovePlusCharacterAxes.CharacterCount)
            {
                resolution = null;
                return false;
            }
            if (itemVisualVariantsByKey.TryGetValue(
                    ItemVisualKey(selector, storyGirl), out resolution))
            {
                return true;
            }
            return LovePlusNativeSpecialItem.TryResolve(storyGirl, selector, out resolution);
        }

        public bool TryGetInitialAppearance(
            uint storyGirl,
            out LovePlusFashionInitialAppearanceData appearance)
        {
            EnsureIndexed();
            return initialAppearancesByStoryGirl.TryGetValue(storyGirl, out appearance);
        }

        public bool TryGetFashionHairDefault(
            uint storyGirl,
            out LovePlusFashionHairDefaultData hairDefault)
        {
            EnsureIndexed();
            return hairDefaultsByStoryGirl.TryGetValue(storyGirl, out hairDefault);
        }

        public bool TryGetRoleDefaultDescriptor(
            uint storyGirl,
            out LovePlusFashionRoleDefaultDescriptorRowData descriptor)
        {
            EnsureIndexed();
            return roleDefaultDescriptorsByStoryGirl.TryGetValue(
                storyGirl,
                out descriptor);
        }

        public bool TryGetVisibleHairAssembly(
            uint storyGirl,
            out LovePlusFashionVisibleHairAssemblyRowData assembly)
        {
            EnsureIndexed();
            return visibleHairAssemblyByStoryGirl.TryGetValue(
                storyGirl,
                out assembly);
        }

        public bool TryResolveHair(
            int characterAxis,
            uint field02,
            uint field04,
            out LovePlusFashionResolution resolution)
        {
            EnsureIndexed();
            if (field02 > byte.MaxValue || field04 > byte.MaxValue ||
                !hairRecordsByTupleKey.TryGetValue(
                    HairTupleKey(characterAxis, field02, field04),
                    out var record) ||
                !resourcesBySelector.TryGetValue(record.selector, out var resource))
            {
                resolution = null;
                return false;
            }
            hairVisualVariantsByKey.TryGetValue(
                HairVisualKey(characterAxis, checked((uint)record.selector)),
                out var hairVisualVariant);
            resolution = new LovePlusFashionResolution(
                characterAxis,
                checked((uint)record.selector),
                checked((uint)record.variant),
                record,
                resource,
                null,
                null,
                null,
                hairVisualVariant);
            return true;
        }

        public bool TryGetCoordinateBodyFallback(
            uint storyGirl,
            bool hasOuterSlot,
            out uint selector)
        {
            EnsureIndexed();
            selector = 0;
            if (storyGirl >= LovePlusCharacterAxes.CharacterCount ||
                fashion_snapshot?.coordinate_body_fallback?.rows == null)
            {
                return false;
            }
            var row = fashion_snapshot.coordinate_body_fallback.rows[
                checked((int)storyGirl)];
            if (row == null)
            {
                return false;
            }
            selector = checked((uint)(hasOuterSlot
                ? row.with_outer_slot_selector
                : row.without_outer_slot_selector));
            return true;
        }

        public bool TryGetClothImplicitItems(
            uint clothSelector,
            out IReadOnlyList<int> itemSelectors)
        {
            EnsureIndexed();
            var row = fashion_snapshot?.cloth_implicit_items?.rows?
                .FirstOrDefault(value =>
                    value != null && value.cloth_selector == clothSelector);
            itemSelectors = row?.item_selectors ?? Array.Empty<int>();
            return row != null;
        }

        public bool TryGetCoordinateContextRule(
            uint storyGirl,
            uint context,
            out LovePlusFashionCoordinateContextRuleData rule)
        {
            EnsureIndexed();
            rule = fashion_snapshot?.coordinate_context_rules?.rules?
                .FirstOrDefault(value =>
                    value != null &&
                    value.story_girl_axis == storyGirl &&
                    value.context == context);
            return rule != null;
        }

        public bool TryGetCoordinateFixedComposition(
            uint storyGirl,
            uint context,
            out LovePlusFashionCoordinateCompositionData composition)
        {
            EnsureIndexed();
            composition = fashion_snapshot?.coordinate_fixed_compositions?.rows?
                .FirstOrDefault(value =>
                    value != null &&
                    value.story_girl_axis == storyGirl &&
                    value.context == context);
            return composition != null;
        }

        public bool TryGetMp3EquipmentRule(
            uint storyGirl,
            uint equip,
            out LovePlusFashionMp3EquipmentRuleData rule)
        {
            EnsureIndexed();
            rule = fashion_snapshot?.mp3_equipment?.rules?
                .FirstOrDefault(value =>
                    value != null &&
                    value.story_girl_axis == storyGirl &&
                    value.equip == equip) ??
                fashion_snapshot?.mp3_equipment?.rules?.FirstOrDefault(value =>
                    value != null &&
                    value.story_girl_axis == storyGirl &&
                    value.fallback);
            return rule != null;
        }

        private void EnsureIndexed()
        {
            if (resourcesBySelector == null)
            {
                ValidateAndIndex();
            }
        }

        private void ValidateAndIndex()
        {
            if (selector_count != 996 || character_count != 3 ||
                resources == null || resources.Length != selector_count ||
                characters == null || characters.Length != character_count ||
                fashion_snapshot == null ||
                fashion_snapshot.byte_size != 0x334 ||
                fashion_snapshot.active_character_record_offset != 0x98 ||
                fashion_snapshot.lazy_initialization == null ||
                !fashion_snapshot.lazy_initialization
                    .does_not_choose_body_or_leg_selectors ||
                fashion_snapshot.coordinate_body_fallback?.rows == null ||
                fashion_snapshot.coordinate_body_fallback.rows.Length !=
                LovePlusCharacterAxes.CharacterCount ||
                fashion_snapshot.coordinate_context_rules?.rules == null ||
                fashion_snapshot.coordinate_fixed_compositions?.rows == null ||
                fashion_snapshot.cloth_implicit_items?.rows == null ||
                fashion_snapshot.mp3_equipment?.rules == null)
            {
                throw new FormatException(
                    "LovePlus fashion data does not match the verified " +
                    "996-selector/3-character/0x334-snapshot layout.");
            }
            foreach (var rule in fashion_snapshot.coordinate_context_rules.rules)
            {
                if (rule == null ||
                    rule.story_girl_axis < 0 ||
                    rule.story_girl_axis >= LovePlusCharacterAxes.CharacterCount ||
                    rule.context < 0 ||
                    rule.context > byte.MaxValue ||
                    rule.target_slot < 0 ||
                    rule.target_slot > 3 ||
                    rule.normal_selector < 0 ||
                    rule.normal_selector >= selector_count ||
                    rule.conditional_selector < 0 ||
                    rule.conditional_selector >= selector_count)
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid original " +
                        "coordinate context rule.");
                }
            }
            foreach (var composition in
                     fashion_snapshot.coordinate_fixed_compositions.rows)
            {
                if (composition == null ||
                    composition.story_girl_axis < 0 ||
                    composition.story_girl_axis >=
                    LovePlusCharacterAxes.CharacterCount ||
                    composition.context < 0 ||
                    composition.context > byte.MaxValue ||
                    composition.assignments == null ||
                    composition.assignments.Length == 0 ||
                    composition.assignments.Any(assignment =>
                        assignment == null ||
                        assignment.slot < 0 || assignment.slot > 3 ||
                        assignment.selector < 0 ||
                        assignment.selector > short.MaxValue ||
                        assignment.variant < 0 ||
                        assignment.variant > byte.MaxValue ||
                        assignment.conditional_selector < -1 ||
                        assignment.conditional_selector > short.MaxValue))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid fixed " +
                        "coordinate composition.");
                }
            }
            foreach (var rule in fashion_snapshot.mp3_equipment.rules)
            {
                if (rule == null ||
                    rule.story_girl_axis < 0 ||
                    rule.story_girl_axis >= LovePlusCharacterAxes.CharacterCount ||
                    rule.equip < -1 ||
                    rule.equip > byte.MaxValue ||
                    rule.item_selector < 0 ||
                    rule.item_selector >= 728 ||
                    !LovePlusFashionMp3EquipmentRuleData.AllowedItemActions
                        .Contains(rule.item_action) ||
                    rule.item_body_selectors == null ||
                    rule.item_body_selectors.Any(value =>
                        value < 0 || value >= selector_count) ||
                    rule.body_selector_remaps == null ||
                    rule.body_selector_remaps.Any(value =>
                        value == null ||
                        value.from_selector < 0 ||
                        value.from_selector >= selector_count ||
                        value.to_selector < 0 ||
                        value.to_selector >= selector_count) ||
                    (rule.fallback != (rule.equip == -1)))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid original " +
                        "MP3 equipment rule.");
                }
            }
            var implicitSelectors = new HashSet<int>();
            foreach (var rule in fashion_snapshot.cloth_implicit_items.rows)
            {
                if (rule == null ||
                    rule.cloth_selector < 0 ||
                    rule.cloth_selector >= selector_count ||
                    !implicitSelectors.Add(rule.cloth_selector) ||
                    rule.item_selectors == null ||
                    rule.item_selectors.Length == 0 ||
                    rule.item_selectors.Length >
                    fashion_snapshot.cloth_implicit_items.maximum_returned_items ||
                    rule.item_selectors.Any(value => value < 0 || value >= 728))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid original " +
                        "cloth implicit-item rule.");
                }
            }
            for (var storyGirl = 0;
                 storyGirl < fashion_snapshot.coordinate_body_fallback.rows.Length;
                 storyGirl++)
            {
                var fallback =
                    fashion_snapshot.coordinate_body_fallback.rows[storyGirl];
                if (fallback == null ||
                    fallback.story_girl_axis != storyGirl ||
                    fallback.without_outer_slot_selector < 0 ||
                    fallback.without_outer_slot_selector >= selector_count ||
                    fallback.with_outer_slot_selector < 0 ||
                    fallback.with_outer_slot_selector >= selector_count)
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid original " +
                        "coordinate body fallback.");
                }
            }

            resourcesBySelector = new Dictionary<int, LovePlusFashionResourceData>(selector_count);
            for (var index = 0; index < resources.Length; index++)
            {
                var resource = resources[index];
                if (resource == null || resource.selector != index ||
                    !HasValidResourceDescriptor(resource) ||
                    !resourcesBySelector.TryAdd(resource.selector, resource))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid resource " +
                        $"row at index {index}: selector=" +
                        $"{resource?.selector.ToString() ?? "<null>"}, " +
                        $"status={resource?.status ?? "<null>"}, " +
                        $"descriptor={resource?.descriptor_type ?? "<null>"}:" +
                        $"{resource?.descriptor_name ?? "<null>"}, " +
                        $"resolution={resource?.model_resolution ?? "<null>"}, " +
                        $"geometry={resource?.geometry_action ?? "<null>"}, " +
                        $"models={resource?.model_bases?.Length.ToString() ?? "<null>"}, " +
                        $"components=" +
                        $"{resource?.model_components?.Length.ToString() ?? "<null>"}.");
                }
            }

            variantAuxResourcesByKey = new Dictionary<
                string,
                LovePlusFashionVariantResourceData>(StringComparer.Ordinal);
            if (variant_aux_resources == null ||
                variant_aux_resources.Length != 905)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain the complete " +
                    "905-row variant auxiliary resource table.");
            }
            foreach (var resource in variant_aux_resources)
            {
                if (resource == null || resource.selector < 0 ||
                    resource.selector >= selector_count ||
                    resource.variant < 0 || resource.variant > byte.MaxValue ||
                    !HasValidResourceDescriptor(resource) ||
                    !variantAuxResourcesByKey.TryAdd(
                        VariantResourceKey(
                            checked((uint)resource.selector),
                            checked((uint)resource.variant)),
                        resource))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid or duplicate " +
                        "variant auxiliary resource row.");
                }
            }

            initialAppearancesByStoryGirl =
                new Dictionary<uint, LovePlusFashionInitialAppearanceData>(
                    LovePlusCharacterAxes.CharacterCount);
            foreach (var appearance in
                     initial_appearances ??
                     Array.Empty<LovePlusFashionInitialAppearanceData>())
            {
                if (appearance == null ||
                    appearance.story_girl_axis < 0 ||
                    appearance.story_girl_axis >= LovePlusCharacterAxes.CharacterCount ||
                    appearance.character_axis !=
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                        checked((uint)appearance.story_girl_axis)) ||
                    appearance.hair_selector != -1 ||
                    appearance.hair_lookup_field_02 < 0 ||
                    appearance.hair_lookup_field_02 > byte.MaxValue ||
                    appearance.hair_lookup_field_04 < 0 ||
                    appearance.hair_lookup_field_04 > byte.MaxValue ||
                    string.IsNullOrWhiteSpace(appearance.character) ||
                    appearance.hair_source != "direct_base_package" ||
                    appearance.hair_physical_package < 0 ||
                    string.IsNullOrWhiteSpace(appearance.hair_model_base) ||
                    string.IsNullOrWhiteSpace(appearance.hair_model_component) ||
                    string.IsNullOrWhiteSpace(appearance.hair_package_index) ||
                    appearance.hair_cloth_components == null ||
                    appearance.hair_cloth_components.Length == 0 ||
                    appearance.hair_cloth_components.Any(
                        string.IsNullOrWhiteSpace) ||
                    string.IsNullOrWhiteSpace(
                        appearance.hair_length_component) ||
                    appearance.base_components == null ||
                    appearance.base_components.Length != 11 ||
                    appearance.base_components.Select(value => value?.role)
                        .Distinct(StringComparer.Ordinal).Count() != 11 ||
                    appearance.base_components.Any(value =>
                        value == null ||
                        value.physical_package < 0 ||
                        string.IsNullOrWhiteSpace(value.role) ||
                        string.IsNullOrWhiteSpace(value.model_base) ||
                        string.IsNullOrWhiteSpace(value.model_component)) ||
                    appearance.hair_color_rgb == null ||
                    appearance.hair_color_rgb.Length != 3 ||
                    appearance.hair_color_rgb.Any(
                        value => value < byte.MinValue || value > byte.MaxValue) ||
                    !initialAppearancesByStoryGirl.TryAdd(
                        checked((uint)appearance.story_girl_axis),
                        appearance))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid initial appearance.");
                }
            }
            if (initialAppearancesByStoryGirl.Count !=
                LovePlusCharacterAxes.CharacterCount)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all three initial appearances.");
            }

            hairDefaultsByStoryGirl =
                new Dictionary<uint, LovePlusFashionHairDefaultData>(
                    LovePlusCharacterAxes.CharacterCount);
            foreach (var hairDefault in
                     fashion_hair_defaults ??
                     Array.Empty<LovePlusFashionHairDefaultData>())
            {
                if (hairDefault == null ||
                    hairDefault.story_girl_axis < 0 ||
                    hairDefault.story_girl_axis >=
                    LovePlusCharacterAxes.CharacterCount ||
                    hairDefault.character_axis !=
                    LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                        checked((uint)hairDefault.story_girl_axis)) ||
                    hairDefault.hair_lookup_field_02 < 0 ||
                    hairDefault.hair_lookup_field_02 > byte.MaxValue ||
                    hairDefault.hair_lookup_field_04 < 0 ||
                    hairDefault.hair_lookup_field_04 > byte.MaxValue ||
                    hairDefault.hair_selector < 0 ||
                    hairDefault.hair_selector >= selector_count ||
                    string.IsNullOrWhiteSpace(hairDefault.character) ||
                    string.IsNullOrWhiteSpace(hairDefault.hair_model_base) ||
                    string.IsNullOrWhiteSpace(
                        hairDefault.hair_model_component) ||
                    hairDefault.hair_color_rgb == null ||
                    hairDefault.hair_color_rgb.Length != 3 ||
                    hairDefault.hair_color_rgb.Any(
                        value => value < byte.MinValue ||
                            value > byte.MaxValue) ||
                    !resourcesBySelector.TryGetValue(
                        hairDefault.hair_selector,
                        out var hairResource) ||
                    hairResource.physical_package !=
                        hairDefault.hair_physical_package ||
                    !hairResource.model_bases.SequenceEqual(
                        new[] { hairDefault.hair_model_base }) ||
                    !hairDefaultsByStoryGirl.TryAdd(
                        checked((uint)hairDefault.story_girl_axis),
                        hairDefault))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid Fashion " +
                        "hair default.");
                }
            }
            if (hairDefaultsByStoryGirl.Count !=
                LovePlusCharacterAxes.CharacterCount)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all three Fashion " +
                    "hair defaults.");
            }

            roleDefaultDescriptorsByStoryGirl =
                new Dictionary<uint, LovePlusFashionRoleDefaultDescriptorRowData>(
                    LovePlusCharacterAxes.CharacterCount);
            foreach (var descriptor in
                     role_default_descriptor?.rows ??
                     Array.Empty<LovePlusFashionRoleDefaultDescriptorRowData>())
            {
                if (descriptor == null ||
                    descriptor.story_girl_axis < 0 ||
                    descriptor.story_girl_axis >=
                        LovePlusCharacterAxes.CharacterCount ||
                    descriptor.character_axis !=
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                            checked((uint)descriptor.story_girl_axis)) ||
                    string.IsNullOrWhiteSpace(descriptor.character) ||
                    descriptor.body_selector < 0 ||
                    descriptor.body_selector >= selector_count ||
                    descriptor.leg_selector < 0 ||
                    descriptor.leg_selector >= selector_count ||
                    descriptor.hair_selector < 0 ||
                    descriptor.hair_selector >= selector_count ||
                    descriptor.body_model_bases == null ||
                    descriptor.leg_model_bases == null ||
                    descriptor.hair_model_bases == null ||
                    descriptor.hair_model_bases.Length == 0 ||
                    descriptor.hair_color_rgb == null ||
                    descriptor.hair_color_rgb.Length != 3 ||
                    descriptor.hair_color_rgb.Any(value =>
                        value < byte.MinValue || value > byte.MaxValue) ||
                    !resourcesBySelector.TryGetValue(
                        descriptor.body_selector,
                        out var bodyResource) ||
                    !resourcesBySelector.TryGetValue(
                        descriptor.leg_selector,
                        out var legResource) ||
                    !resourcesBySelector.TryGetValue(
                        descriptor.hair_selector,
                        out var hairResource) ||
                    !bodyResource.model_bases.SequenceEqual(
                        descriptor.body_model_bases) ||
                    !legResource.model_bases.SequenceEqual(
                        descriptor.leg_model_bases) ||
                    !hairResource.model_bases.SequenceEqual(
                        descriptor.hair_model_bases) ||
                    !roleDefaultDescriptorsByStoryGirl.TryAdd(
                        checked((uint)descriptor.story_girl_axis),
                        descriptor))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid native " +
                        "role default descriptor.");
                }
            }
            if (roleDefaultDescriptorsByStoryGirl.Count !=
                LovePlusCharacterAxes.CharacterCount)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all three native " +
                    "role default descriptors.");
            }

            visibleHairAssemblyByStoryGirl =
                new Dictionary<uint, LovePlusFashionVisibleHairAssemblyRowData>(
                    LovePlusCharacterAxes.CharacterCount);
            foreach (var assembly in
                     visible_hair_assembly?.rows ??
                     Array.Empty<LovePlusFashionVisibleHairAssemblyRowData>())
            {
                if (assembly == null ||
                    assembly.story_girl_axis < 0 ||
                    assembly.story_girl_axis >=
                        LovePlusCharacterAxes.CharacterCount ||
                    assembly.character_axis !=
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                            checked((uint)assembly.story_girl_axis)) ||
                    string.IsNullOrWhiteSpace(assembly.character) ||
                    assembly.resource_id <= 0 ||
                    assembly.physical_package < 0 ||
                    assembly.package_order_index_one_based <= 0 ||
                    assembly.model_bases == null ||
                    assembly.model_bases.Length == 0 ||
                    assembly.model_components == null ||
                    assembly.model_components.Length == 0 ||
                    assembly.descriptor_selector_logical_mesh_ids == null ||
                    assembly.descriptor_selector_logical_mesh_ids.Length == 0 ||
                    assembly.fixed_role_logical_mesh_ids == null ||
                    assembly.fixed_role_logical_mesh_ids.Length == 0 ||
                    assembly.shared_logical_mesh_ids == null ||
                    !assembly.shared_logical_mesh_ids.SequenceEqual(
                        assembly.descriptor_selector_logical_mesh_ids.Intersect(
                            assembly.fixed_role_logical_mesh_ids).OrderBy(value => value)) ||
                    assembly.fixed_role_unique_logical_mesh_ids == null ||
                    assembly.fixed_role_unique_logical_mesh_ids.Length == 0 ||
                    !visibleHairAssemblyByStoryGirl.TryAdd(
                        checked((uint)assembly.story_girl_axis),
                        assembly))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid visible " +
                        "hair assembly row.");
                }
            }
            if (visibleHairAssemblyByStoryGirl.Count !=
                LovePlusCharacterAxes.CharacterCount)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all three visible " +
                    "hair assembly rows.");
            }

            recordsByKey = new Dictionary<string, LovePlusFashionRecordData>(StringComparer.Ordinal);
            hairRecordsByTupleKey =
                new Dictionary<string, LovePlusFashionRecordData>(
                    StringComparer.Ordinal);
            foreach (var character in characters)
            {
                if (character == null || character.character_axis < 0 ||
                    character.character_axis >= character_count || character.records == null)
                {
                    throw new FormatException("LovePlus fashion data contains an invalid character row.");
                }
                foreach (var record in character.records)
                {
                    if (record == null || record.selector < 0 || record.selector >= selector_count)
                    {
                        throw new FormatException("LovePlus fashion data contains an invalid FSP record.");
                    }
                    var key = RecordKey(
                        character.character_axis, record.family,
                        (uint)record.selector, (uint)record.variant);
                    // Some original tables repeat a selector/variant in later compatibility rows.
                    // The ARM lookup returns the first match, so preserve that priority here.
                    if (!recordsByKey.ContainsKey(key))
                    {
                        recordsByKey.Add(key, record);
                    }
                    if (record.family == "hair")
                    {
                        if (record.field_02 < 0 ||
                            record.field_02 > byte.MaxValue ||
                            record.field_03 < 0 ||
                            record.field_03 > byte.MaxValue ||
                            record.field_04 < 0 ||
                            record.field_04 > byte.MaxValue ||
                            !hairRecordsByTupleKey.TryAdd(
                                HairTupleKey(
                                    character.character_axis,
                                    checked((uint)record.field_02),
                                    checked((uint)record.field_04)),
                                record))
                        {
                            throw new FormatException(
                                "LovePlus fashion data contains an invalid or " +
                                "duplicate hair FSP tuple.");
                        }
                    }
                }
            }

            hairVisualVariantsByKey =
                new Dictionary<string, LovePlusFashionHairVisualVariantData>(
                    StringComparer.Ordinal);
            foreach (var variant in
                     hair_visual_variants ??
                     Array.Empty<LovePlusFashionHairVisualVariantData>())
            {
                if (variant == null ||
                    variant.character_axis < 0 ||
                    variant.character_axis >= character_count ||
                    variant.selector < 0 ||
                    variant.selector >= selector_count ||
                    variant.field_02 != 6 ||
                    variant.field_04 < 0 ||
                    variant.field_04 > byte.MaxValue ||
                    variant.physical_package < 0 ||
                    string.IsNullOrWhiteSpace(variant.model_base) ||
                    variant.primary_logical_mesh_ids == null ||
                    variant.primary_logical_mesh_ids.Length == 0 ||
                    variant.fixed_physical_package < 0 ||
                    string.IsNullOrWhiteSpace(variant.fixed_model_base) ||
                    variant.fixed_logical_mesh_ids == null ||
                    variant.fixed_logical_mesh_ids.Length == 0 ||
                    variant.shared_logical_mesh_ids == null ||
                    !variant.shared_logical_mesh_ids.SequenceEqual(
                        variant.primary_logical_mesh_ids.Intersect(
                            variant.fixed_logical_mesh_ids).OrderBy(value => value)) ||
                    variant.fixed_unique_logical_mesh_ids == null ||
                    variant.fixed_unique_logical_mesh_ids.Length == 0 ||
                    variant.fixed_unique_logical_mesh_ids.Any(value =>
                        variant.shared_logical_mesh_ids.Contains(value)) ||
                    variant.portable_merge_policy !=
                        "primary_all_plus_fixed_unique" ||
                    string.IsNullOrWhiteSpace(variant.unity_resource_path) ||
                    variant.replacement_role != "hair" ||
                    !resourcesBySelector.TryGetValue(
                        variant.selector,
                        out var hairVisualResource) ||
                    hairVisualResource.physical_package !=
                        variant.physical_package ||
                    !hairVisualResource.model_bases.SequenceEqual(
                        new[] { variant.model_base }) ||
                    !hairVisualVariantsByKey.TryAdd(
                        HairVisualKey(
                            variant.character_axis,
                            checked((uint)variant.selector)),
                        variant))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid portable " +
                        "hair visual variant.");
                }
            }
            if (hairVisualVariantsByKey.Count != 9)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all nine portable " +
                    "field_02=6 hair variants.");
            }

            demoVariantsByKey = new Dictionary<string, LovePlusFashionDemoVariantData>(
                StringComparer.Ordinal);
            foreach (var variant in demo_variants ?? Array.Empty<LovePlusFashionDemoVariantData>())
            {
                if (variant == null || variant.character_axis < 0 ||
                    variant.character_axis >= character_count || variant.selector < 0 ||
                    variant.selector >= selector_count || variant.variant < 0 ||
                    string.IsNullOrWhiteSpace(variant.unity_resource_path) ||
                    !variant.HasValidReplacementRoles ||
                    !variant.HasValidExternalComponentIds ||
                    variant.required_item_selectors == null ||
                    variant.required_item_selectors.Any(value => value < 0) ||
                    variant.required_mp3_equip < -1 ||
                    variant.required_mp3_equip > byte.MaxValue ||
                    (variant.required_mp3_equip >= 0 &&
                        string.IsNullOrWhiteSpace(
                            variant.accessory_resource_path) &&
                        !variant.replacement_roles.Contains(
                            "neck_accessory",
                            StringComparer.Ordinal)) ||
                    (string.IsNullOrWhiteSpace(variant.accessory_resource_path)
                        ? variant.accessory_host_bone_slot != -1
                        : variant.accessory_host_bone_slot < 0) ||
                    !demoVariantsByKey.TryAdd(
                        DemoKey(variant.character_axis, (uint)variant.selector, (uint)variant.variant),
                        variant))
                {
                    throw new FormatException("LovePlus fashion data contains an invalid demo variant.");
                }
            }

            if (item_selectors == null || item_selectors.Length != 728)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain the complete 728-row item FSP table.");
            }
            for (var index = 0; index < item_selectors.Length; index++)
            {
                var item = item_selectors[index];
                if (item == null || item.selector != index ||
                    item.fields_07_to_10 == null ||
                    item.fields_07_to_10.Length != 4 ||
                    string.IsNullOrWhiteSpace(item.raw_hex) ||
                    item.raw_hex.Length != 26 ||
                    item.observed_call_count < 0 ||
                    item.story_girl_axes == null ||
                    item.story_girl_axes.Any(value =>
                        value < 0 || value >= character_count) ||
                    (item.observed_call_count == 0 && item.story_girl_axes.Length != 0) ||
                    (item.observed_call_count > 0 && item.story_girl_axes.Length == 0))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid item FSP row.");
                }
            }

            itemVisualVariantsByKey =
                new Dictionary<string, LovePlusFashionItemVisualVariantData>(
                    StringComparer.Ordinal);
            var allowedItemVisualStatuses = new HashSet<string>(
                new[]
                {
                    "resolved",
                    "missing_model",
                    "ambiguous_model",
                    "non_model_family"
                },
                StringComparer.Ordinal);
            var allowedAccessoryRoles = new HashSet<string>(
                new[]
                {
                    "hand_accessory",
                    "head_accessory",
                    "neck_accessory",
                    "object_prop",
                    "clothing_body",
                    "table_prop"
                },
                StringComparer.Ordinal);
            var allowedPortableItemVisualStatuses = new HashSet<string>(
                new[] { "ready", "not_staged" },
                StringComparer.Ordinal);
            foreach (var visual in
                     item_visual_variants ??
                     Array.Empty<LovePlusFashionItemVisualVariantData>())
            {
                var isModelFamily = !string.IsNullOrWhiteSpace(
                    visual?.accessory_family);
                var isResolved = visual?.status == "resolved";
                var isPortableReady =
                    visual?.portable_visual_status == "ready";
                var isSkinnedPortable = !string.IsNullOrWhiteSpace(
                    visual?.portable_source_role);
                if (visual == null ||
                    visual.selector < 0 ||
                    visual.selector >= item_selectors.Length ||
                    visual.story_girl_axis < 0 ||
                    visual.story_girl_axis >= LovePlusCharacterAxes.CharacterCount ||
                    visual.character_axis !=
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                            checked((uint)visual.story_girl_axis)) ||
                    visual.character !=
                        LovePlusCharacterAxes.CharacterNameFromPresentationAxis(
                            visual.character_axis) ||
                    visual.record_character_axis_hint < -1 ||
                    visual.record_character_axis_hint >=
                        LovePlusCharacterAxes.CharacterCount ||
                    visual.record_axis_matches_story_girl !=
                        (visual.record_character_axis_hint < 0 ||
                         visual.record_character_axis_hint ==
                            visual.story_girl_axis) ||
                    visual.item_index < 0 ||
                    visual.accessory_family_code < 0 ||
                    !allowedItemVisualStatuses.Contains(visual.status) ||
                    visual.logical_mesh_ids == null ||
                    string.IsNullOrWhiteSpace(visual.resolution_confidence) ||
                    !allowedPortableItemVisualStatuses.Contains(
                        visual.portable_visual_status) ||
                    (isModelFamily !=
                        allowedAccessoryRoles.Contains(
                            visual.replacement_role ?? string.Empty)) ||
                    (isModelFamily &&
                        string.IsNullOrWhiteSpace(visual.model_base)) ||
                    (!isModelFamily && visual.status == "resolved") ||
                    (isResolved &&
                        (visual.physical_package < 0 ||
                         string.IsNullOrWhiteSpace(visual.model_component) ||
                         visual.logical_mesh_ids.Length == 0)) ||
                    (!isResolved && visual.physical_package != -1) ||
                    (isPortableReady &&
                        (!isResolved ||
                         string.IsNullOrWhiteSpace(
                             visual.unity_resource_path) ||
                         (isSkinnedPortable
                             ? visual.portable_host_bone_slot != -1 ||
                               visual.portable_source_role !=
                                   visual.replacement_role
                             : visual.portable_host_bone_slot < 0))) ||
                    (!isPortableReady &&
                        (!string.IsNullOrEmpty(
                             visual.unity_resource_path) ||
                         visual.portable_host_bone_slot != -1 ||
                         !string.IsNullOrEmpty(
                             visual.portable_source_role) ||
                         (visual.portable_local_position != null &&
                          visual.portable_local_position.Length != 0) ||
                         !string.IsNullOrEmpty(
                             visual.portable_pose_resource_path))) ||
                    (isPortableReady &&
                        (visual.portable_local_position == null ||
                         visual.portable_local_position.Length != 3 ||
                         visual.portable_local_position.Any(value =>
                             float.IsNaN(value) || float.IsInfinity(value)))) ||
                    (!string.IsNullOrEmpty(
                         visual.portable_pose_resource_path) &&
                        (!isPortableReady ||
                         visual.replacement_role != "hand_accessory" ||
                         !visual.portable_pose_resource_path.StartsWith(
                             "LovePlusDemo/Animations/",
                             StringComparison.Ordinal))) ||
                    visual.present_box_aux_physical_package < -1 ||
                    !itemVisualVariantsByKey.TryAdd(
                        ItemVisualKey(
                            checked((uint)visual.selector),
                            checked((uint)visual.story_girl_axis)),
                        visual))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid item " +
                        $"visual resolution row: selector={visual?.selector}, " +
                        $"girl={visual?.story_girl_axis}, status={visual?.status}, " +
                        $"family={visual?.accessory_family}, " +
                        $"role={visual?.replacement_role}, " +
                        $"portable={visual?.portable_visual_status}, " +
                        $"host={visual?.portable_host_bone_slot}, " +
                        $"sourceRole={visual?.portable_source_role}, " +
                        $"aux={visual?.present_box_aux_physical_package}.");
                }
            }
            if (itemVisualVariantsByKey.Count !=
                item_selectors.Length * LovePlusCharacterAxes.CharacterCount)
            {
                throw new FormatException(
                    "LovePlus fashion data does not contain all item visual " +
                    "resolution rows.");
            }

            var observedItems = new HashSet<uint>();
            foreach (var item in
                     observed_item_selectors ?? Array.Empty<LovePlusFashionItemSelectorData>())
            {
                if (item == null || item.selector >= selector_count ||
                    item.observed_call_count <= 0 || item.story_girl_axes == null ||
                    item.story_girl_axes.Length == 0 ||
                    item.story_girl_axes.Any(value => value < 0 || value >= character_count) ||
                    !observedItems.Add(item.selector))
                {
                    throw new FormatException(
                        "LovePlus fashion data contains an invalid observed item selector.");
                }
            }
        }

        private static string RecordKey(int characterAxis, string family, uint selector, uint variant) =>
            $"{characterAxis}:{family}:{selector}:{variant}";

        private static string HairTupleKey(
            int characterAxis,
            uint field02,
            uint field04) =>
            $"{characterAxis}:{field02}:{field04}";

        private static string DemoKey(int characterAxis, uint selector, uint variant) =>
            $"{characterAxis}:{selector}:{variant}";

        private static string HairVisualKey(int characterAxis, uint selector) =>
            $"{characterAxis}:{selector}";

        private static string ItemVisualKey(uint selector, uint storyGirl) =>
            $"{selector}:{storyGirl}";

        private static string VariantResourceKey(uint selector, uint variant) =>
            $"{selector}:{variant & 0xffu}";

        private static bool HasValidResourceDescriptor(
            LovePlusFashionResourceData resource) =>
            resource != null &&
            !string.IsNullOrWhiteSpace(resource.status) &&
            !string.IsNullOrEmpty(resource.descriptor_type) &&
            !string.IsNullOrWhiteSpace(resource.model_resolution) &&
            !string.IsNullOrWhiteSpace(resource.geometry_action) &&
            resource.model_bases != null &&
            resource.model_components != null &&
            (resource.geometry_action == "model_geometry"
                ? (resource.descriptor_type == "MDL " ||
                   resource.descriptor_type == "SILM") &&
                  !string.IsNullOrWhiteSpace(resource.descriptor_name) &&
                  resource.model_bases.Length == 1 &&
                  resource.model_components.Length == 1
                : resource.model_bases.Length == 0 &&
                  resource.model_components.Length == 0);

        private static bool TryGetRawByte(
            LovePlusFashionRecordData record,
            int offset,
            out byte value)
        {
            value = 0;
            var raw = record?.raw_hex;
            var position = offset * 2;
            return raw != null && position + 2 <= raw.Length &&
                byte.TryParse(
                    raw.Substring(position, 2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out value);
        }
    }

    [Serializable]
    public class LovePlusFashionResourceData
    {
        public int selector;
        public uint resource_id;
        public int physical_package;
        public string status;
        public string descriptor_type;
        public string descriptor_name;
        public string model_resolution;
        public string geometry_action;
        public string[] model_bases = Array.Empty<string>();
        public string[] model_components = Array.Empty<string>();
        public int body_lower_slot_count = -1;
        public string[] lower_model_components = Array.Empty<string>();
        // Portable renderer dependencies do not change the native descriptor type.
        public string[] portable_model_components = Array.Empty<string>();
        public LovePlusFashionTextureOverrideData[] texture_overrides =
            Array.Empty<LovePlusFashionTextureOverrideData>();
    }

    [Serializable]
    public sealed class LovePlusFashionDefaultLowerData
    {
        public int story_girl_axis;
        // Original slots 11 down to 5, not filename or model-catalog order.
        public string[] model_components = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusFashionTextureOverrideData
    {
        public string name;
        public string path;
        public int target_package;
        public string[] mip_paths = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusFashionVariantResourceData :
        LovePlusFashionResourceData
    {
        public int variant;
    }

    [Serializable]
    public sealed class LovePlusFashionCharacterData
    {
        public string character;
        public int character_axis;
        public LovePlusFashionRecordData[] records = Array.Empty<LovePlusFashionRecordData>();
    }

    [Serializable]
    public sealed class LovePlusFashionRecordData
    {
        public int selector;
        public int alternate_selector;
        public int variant;
        public string family;
        public int section;
        public int type;
        public int linked_leg_selector;
        public int field_02 = -1;
        public int field_03 = -1;
        public int field_04 = -1;
        public string raw_hex;
    }

    [Serializable]
    public sealed class LovePlusFashionDemoVariantData
    {
        private static readonly HashSet<string> AllowedReplacementRoles =
            new HashSet<string>(
                new[]
                {
                    "hair",
                    "body",
                    "lower_00",
                    "lower_01",
                    "lower_02",
                    "lower_03",
                    "lower_04",
                    "lower_05",
                    "lower_06",
                    "neck_accessory",
                },
                StringComparer.Ordinal);

        public int character_axis;
        public int selector;
        public int variant;
        public int linked_leg_selector;
        public string unity_resource_path;
        public string[] replacement_roles = { "body", "lower_06" };
        public string[] external_component_ids = Array.Empty<string>();
        public int[] required_item_selectors = Array.Empty<int>();
        public int required_mp3_equip = -1;
        public string accessory_resource_path;
        public int accessory_host_bone_slot = -1;

        public bool HasValidReplacementRoles =>
            replacement_roles != null &&
            replacement_roles.Length > 0 &&
            replacement_roles.Distinct(StringComparer.Ordinal).Count() ==
                replacement_roles.Length &&
            replacement_roles.All(AllowedReplacementRoles.Contains);

        public bool HasValidExternalComponentIds =>
            external_component_ids != null &&
            external_component_ids.All(value => !string.IsNullOrWhiteSpace(value)) &&
            external_component_ids.Distinct(StringComparer.Ordinal).Count() ==
                external_component_ids.Length;

        public bool RequiredItemsSatisfied(ISet<uint> items)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }
            return required_item_selectors.All(value => items.Contains((uint)value));
        }

        public bool AccessoryRequirementsSatisfied(
            ISet<uint> items,
            uint mp3Equip)
        {
            return RequiredItemsSatisfied(items) &&
                (required_mp3_equip < 0 ||
                    mp3Equip == checked((uint)required_mp3_equip));
        }
    }

    [Serializable]
    public sealed class LovePlusFashionHairVisualVariantData
    {
        public int character_axis;
        public int selector;
        public int field_02;
        public int field_04;
        public int physical_package;
        public string model_base;
        public int[] primary_logical_mesh_ids = Array.Empty<int>();
        public int fixed_physical_package;
        public string fixed_model_base;
        public int[] fixed_logical_mesh_ids = Array.Empty<int>();
        public int[] shared_logical_mesh_ids = Array.Empty<int>();
        public int[] fixed_unique_logical_mesh_ids = Array.Empty<int>();
        public string portable_merge_policy;
        public string unity_resource_path;
        public string replacement_role;
    }

    [Serializable]
    public sealed class LovePlusFashionInitialAppearanceData
    {
        public int story_girl_axis;
        public string character;
        public int character_axis;
        public int hair_lookup_field_02;
        public int hair_lookup_field_04;
        public int hair_selector;
        public int hair_physical_package;
        public string hair_model_base;
        public string hair_model_component;
        public int[] hair_color_rgb = Array.Empty<int>();
        public string hair_record_raw_hex;
        public string hair_source;
        public string hair_package_index;
        public string[] hair_cloth_components = Array.Empty<string>();
        public string hair_length_component;
        public string[] body_cloth_components = Array.Empty<string>();
        public LovePlusFashionBaseComponentData[] base_components =
            Array.Empty<LovePlusFashionBaseComponentData>();
    }

    [Serializable]
    public sealed class LovePlusFashionBaseComponentData
    {
        public string role;
        public int physical_package;
        public string model_base;
        public string model_component;
    }

    [Serializable]
    public sealed class LovePlusFashionHairDefaultData
    {
        public int story_girl_axis;
        public string character;
        public int character_axis;
        public int hair_lookup_field_02;
        public int hair_lookup_field_04;
        public int hair_selector;
        public int hair_physical_package;
        public string hair_model_base;
        public string hair_model_component;
        public int[] hair_color_rgb = Array.Empty<int>();
        public string hair_record_raw_hex;
    }

    [Serializable]
    public sealed class LovePlusFashionRoleDefaultDescriptorData
    {
        public string initializer_runtime_address_hex;
        public string rgb_writer_runtime_address_hex;
        public LovePlusFashionRoleDefaultDescriptorRowData[] rows =
            Array.Empty<LovePlusFashionRoleDefaultDescriptorRowData>();
        public string startup_semantics;
    }

    [Serializable]
    public sealed class LovePlusFashionRoleDefaultDescriptorRowData
    {
        public int story_girl_axis;
        public string character;
        public int character_axis;
        public int body_selector;
        public string[] body_model_bases = Array.Empty<string>();
        public int leg_selector;
        public string[] leg_model_bases = Array.Empty<string>();
        public int hair_selector;
        public string[] hair_model_bases = Array.Empty<string>();
        public int[] hair_color_rgb = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusFashionVisibleHairAssemblyData
    {
        public string assembler_runtime_address_hex;
        public string base_resource_load_runtime_address_hex;
        public string base_resource_table_runtime_address_hex;
        public string primary_selector_to_resource_runtime_address_hex;
        public string auxiliary_hair_resource_runtime_address_hex;
        public LovePlusFashionVisibleHairAssemblyRowData[] rows =
            Array.Empty<LovePlusFashionVisibleHairAssemblyRowData>();
        public string[] normal_flags_zero_submission_order = Array.Empty<string>();
        public string verified_conclusion;
    }

    [Serializable]
    public sealed class LovePlusFashionVisibleHairAssemblyRowData
    {
        public int story_girl_axis;
        public string character;
        public int character_axis;
        public uint resource_id;
        public string resource_id_hex;
        public int physical_package;
        public int package_order_index_one_based;
        public string package_order_asset;
        public string[] model_bases = Array.Empty<string>();
        public string[] model_components = Array.Empty<string>();
        public LovePlusFashionFixedAuxiliaryData fixed_role_auxiliary;
        public int[] descriptor_selector_logical_mesh_ids = Array.Empty<int>();
        public int[] fixed_role_logical_mesh_ids = Array.Empty<int>();
        public int[] shared_logical_mesh_ids = Array.Empty<int>();
        public int[] fixed_role_unique_logical_mesh_ids = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusFashionFixedAuxiliaryData
    {
        public uint resource_id;
        public int physical_package;
    }

    [Serializable]
    public sealed class LovePlusFashionSnapshotData
    {
        public int byte_size;
        public int active_character_record_offset;
        public LovePlusFashionSnapshotLazyInitializationData lazy_initialization;
        public LovePlusFashionCoordinateBodyFallbackData coordinate_body_fallback;
        public LovePlusFashionCoordinateContextRulesData coordinate_context_rules;
        public LovePlusFashionCoordinateCompositionsData
            coordinate_fixed_compositions;
        public LovePlusFashionClothImplicitItemsData cloth_implicit_items;
        public LovePlusFashionMp3EquipmentRulesData mp3_equipment;
    }

    [Serializable]
    public sealed class LovePlusFashionClothImplicitItemsData
    {
        public string lookup_runtime_address_hex;
        public string insertion_runtime_address_hex;
        public int maximum_returned_items;
        public LovePlusFashionClothImplicitItemRuleData[] rows =
            Array.Empty<LovePlusFashionClothImplicitItemRuleData>();
    }

    [Serializable]
    public sealed class LovePlusFashionClothImplicitItemRuleData
    {
        public int cloth_selector;
        public int[] item_selectors = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusFashionSnapshotLazyInitializationData
    {
        public bool does_not_choose_body_or_leg_selectors;
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateBodyFallbackData
    {
        public LovePlusFashionCoordinateBodyFallbackRowData[] rows =
            Array.Empty<LovePlusFashionCoordinateBodyFallbackRowData>();
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateBodyFallbackRowData
    {
        public int story_girl_axis;
        public string character;
        public int without_outer_slot_selector;
        public int with_outer_slot_selector;
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateContextRulesData
    {
        public LovePlusFashionCoordinateContextRuleData[] rules =
            Array.Empty<LovePlusFashionCoordinateContextRuleData>();
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateContextRuleData
    {
        public int context;
        public int story_girl_axis;
        public string character;
        public int target_slot;
        public int normal_selector;
        public int conditional_selector;
        public string portable_default_branch;
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateCompositionsData
    {
        public LovePlusFashionCoordinateCompositionData[] rows =
            Array.Empty<LovePlusFashionCoordinateCompositionData>();
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateCompositionData
    {
        public int context;
        public int story_girl_axis;
        public string character;
        public string portable_default_branch;
        public LovePlusFashionCoordinateAssignmentData[] assignments =
            Array.Empty<LovePlusFashionCoordinateAssignmentData>();
    }

    [Serializable]
    public sealed class LovePlusFashionCoordinateAssignmentData
    {
        public int slot;
        public int selector;
        public int variant;
        public int conditional_selector = -1;
        public string conditional_policy;
        public string variant_policy;
    }

    [Serializable]
    public sealed class LovePlusFashionMp3EquipmentRulesData
    {
        public LovePlusFashionMp3EquipmentRuleData[] rules =
            Array.Empty<LovePlusFashionMp3EquipmentRuleData>();
    }

    [Serializable]
    public sealed class LovePlusFashionMp3EquipmentRuleData
    {
        public static readonly HashSet<string> AllowedItemActions =
            new HashSet<string>(
                new[] { "add", "add_if_body_selector", "remove" },
                StringComparer.Ordinal);

        public int story_girl_axis;
        public string character;
        public int equip;
        public bool fallback;
        public string owner_state_offset_hex;
        public int item_selector;
        public string item_record_raw_hex;
        public string item_action;
        public int[] item_body_selectors = Array.Empty<int>();
        public LovePlusFashionSelectorRemapData[] body_selector_remaps =
            Array.Empty<LovePlusFashionSelectorRemapData>();

        public bool AddsItemFor(uint bodySelector) =>
            item_action == "add" ||
            (item_action == "add_if_body_selector" &&
             item_body_selectors.Contains(checked((int)bodySelector)));

        public bool TryMapBody(uint selector, out uint mapped)
        {
            var row = body_selector_remaps.FirstOrDefault(value =>
                value.from_selector == checked((int)selector));
            mapped = row == null
                ? selector
                : checked((uint)row.to_selector);
            return row != null;
        }
    }

    [Serializable]
    public sealed class LovePlusFashionSelectorRemapData
    {
        public int from_selector;
        public int to_selector;
    }

    [Serializable]
    public sealed class LovePlusFashionItemSelectorData
    {
        public uint selector;
        public int field_02_s16;
        public int field_04_s16;
        public int field_06_signed;
        public int[] fields_07_to_10 = Array.Empty<int>();
        public int field_11_signed;
        public int field_12;
        public string raw_hex;
        public int observed_call_count;
        public int[] story_girl_axes = Array.Empty<int>();
    }

    [Serializable]
    public sealed class LovePlusFashionItemVisualVariantData
    {
        public int selector;
        public int story_girl_axis;
        public int character_axis;
        public string character;
        public int record_character_axis_hint;
        public bool record_axis_matches_story_girl;
        public int item_index;
        public int accessory_family_code;
        public string accessory_family;
        public string replacement_role;
        public string status;
        public int physical_package = -1;
        public string model_base;
        public string model_component;
        public int[] logical_mesh_ids = Array.Empty<int>();
        public string resolution_confidence;
        public string portable_visual_status;
        public string unity_resource_path;
        public int portable_host_bone_slot = -1;
        public string portable_pose_resource_path;
        public float[] portable_local_position = Array.Empty<float>();
        public string portable_source_role;
        public string portable_source_model_component;
        public int present_box_aux_physical_package = -1;
    }

    public sealed class LovePlusFashionItemVisualState
    {
        public LovePlusFashionItemVisualState(
            uint storyGirlAxis,
            IEnumerable<uint?> itemSlots,
            IEnumerable<uint> handledByClothSelectors,
            uint? presentBoxSelector = null,
            bool presentBoxVisible = true,
            IEnumerable<uint> additionalActiveItems = null,
            bool hasCommittedFashion = false,
            IEnumerable<uint> suppressedItems = null)
        {
            if (storyGirlAxis >= LovePlusCharacterAxes.CharacterCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(storyGirlAxis), storyGirlAxis,
                    "LovePlus story girl axis must be 0..2.");
            }
            StoryGirlAxis = storyGirlAxis;
            ItemSlots = (itemSlots ??
                    throw new ArgumentNullException(nameof(itemSlots)))
                .ToArray();
            if (ItemSlots.Count != 7)
            {
                throw new ArgumentException(
                    "LovePlus item owner must contain seven slots.",
                    nameof(itemSlots));
            }
            PresentBoxSelector = presentBoxSelector;
            PresentBoxVisible = presentBoxVisible;
            HasCommittedFashion = hasCommittedFashion;
            var suppressed = new HashSet<uint>(
                suppressedItems ?? Array.Empty<uint>());
            GeneratedItems = (additionalActiveItems ?? Array.Empty<uint>()).ToArray();
            // 0x5bb7f8..0x5bbb34 processes GeneratedItems[0..2] before Items[0..6].
            ActiveItems = GeneratedItems
                .Concat(ItemSlots
                    .Where(value => value.HasValue)
                    .Select(value => value.Value))
                .Where(value => !suppressed.Contains(value))
                .Distinct()
                .ToArray();
            HandledByClothSelectors = new HashSet<uint>(
                handledByClothSelectors ?? Array.Empty<uint>());
        }

        public uint StoryGirlAxis { get; }
        public IReadOnlyList<uint?> ItemSlots { get; }
        public IReadOnlyList<uint> GeneratedItems { get; }
        public IReadOnlyList<uint> ActiveItems { get; }
        public ISet<uint> HandledByClothSelectors { get; }
        public uint? PresentBoxSelector { get; }
        public bool PresentBoxVisible { get; }
        public bool HasCommittedFashion { get; }
    }

    public sealed class LovePlusFashionResolution
    {
        internal LovePlusFashionResolution(
            int characterAxis,
            uint selector,
            uint variant,
            LovePlusFashionRecordData record,
            LovePlusFashionResourceData resource,
            LovePlusFashionResourceData linkedLegResource,
            LovePlusFashionVariantResourceData variantAuxResource,
            LovePlusFashionDemoVariantData demoVariant,
            LovePlusFashionHairVisualVariantData hairVisualVariant = null)
        {
            CharacterAxis = characterAxis;
            Selector = selector;
            Variant = variant;
            Record = record;
            Resource = resource;
            LinkedLegResource = linkedLegResource;
            VariantAuxResource = variantAuxResource;
            DemoVariant = demoVariant;
            HairVisualVariant = hairVisualVariant;
        }

        public int CharacterAxis { get; }
        public uint Selector { get; }
        public uint Variant { get; }
        public LovePlusFashionRecordData Record { get; }
        public LovePlusFashionResourceData Resource { get; }
        public LovePlusFashionResourceData LinkedLegResource { get; }
        public LovePlusFashionVariantResourceData VariantAuxResource { get; }
        public LovePlusFashionDemoVariantData DemoVariant { get; }
        public LovePlusFashionHairVisualVariantData HairVisualVariant { get; }
    }

    public sealed class LovePlusFashionVisualState
    {
        public LovePlusFashionVisualState(
            LovePlusFashionResolution resolution,
            LovePlusFashionResolution hairResolution,
            IEnumerable<uint> activeItems,
            IEnumerable<uint> hairColor,
            uint suntanMode,
            uint? suntanStrength,
            uint mp3Equip,
            IEnumerable<LovePlusFashionResolution> clothResolutions = null,
            byte colorKind = 0,
            uint hairVariant = 0)
        {
            Resolution = resolution ?? throw new ArgumentNullException(nameof(resolution));
            HairResolution = hairResolution;
            ClothResolutions = (clothResolutions ?? new[] { resolution })
                .Where(value => value != null)
                .ToArray();
            if (ClothResolutions.Count == 0 ||
                ClothResolutions.Any(value =>
                    value.CharacterAxis != resolution.CharacterAxis))
            {
                throw new ArgumentException(
                    "LovePlus cloth resolutions must contain the active " +
                    "character resolution.",
                    nameof(clothResolutions));
            }
            ActiveItems = (activeItems ?? throw new ArgumentNullException(nameof(activeItems)))
                .OrderBy(value => value)
                .ToArray();
            HairColor = (hairColor ?? throw new ArgumentNullException(nameof(hairColor)))
                .ToArray();
            if (HairColor.Count != 3 || HairColor.Any(value => value > byte.MaxValue))
            {
                throw new ArgumentException(
                    "LovePlus hair color must contain three byte values.",
                    nameof(hairColor));
            }
            SuntanMode = suntanMode;
            SuntanStrength = suntanStrength;
            Mp3Equip = mp3Equip;
            ColorKind = colorKind;
            HairVariant = hairVariant;
        }

        public LovePlusFashionResolution Resolution { get; }
        public IReadOnlyList<LovePlusFashionResolution> ClothResolutions { get; }
        public LovePlusFashionResolution HairResolution { get; }
        public IReadOnlyList<uint> ActiveItems { get; }
        public IReadOnlyList<uint> HairColor { get; }
        public uint SuntanMode { get; }
        public uint? SuntanStrength { get; }
        public uint Mp3Equip { get; }
        public byte ColorKind { get; }
        public uint HairVariant { get; }
        public bool AccessoryVisible => Resolution.DemoVariant != null &&
            !string.IsNullOrWhiteSpace(
                Resolution.DemoVariant.accessory_resource_path) &&
            Resolution.DemoVariant.AccessoryRequirementsSatisfied(
                new HashSet<uint>(ActiveItems),
                Mp3Equip);
    }

    public sealed class LovePlusCommittedFashionState
    {
        public LovePlusCommittedFashionState(
            uint storyGirlAxis,
            LovePlusFashionResolution resolution,
            LovePlusFashionResolution hairResolution,
            IEnumerable<uint> activeItems,
            IEnumerable<uint> hairColor,
            uint suntanMode,
            uint? suntanStrength,
            uint coordinateContext,
            uint mp3Equip,
            uint coatEquip,
            uint outerEquip,
            IEnumerable<LovePlusFashionResolution> clothResolutions = null,
            IEnumerable<uint> generatedItems = null,
            byte colorKind = 0,
            uint hairVariant = 0)
        {
            if (storyGirlAxis >= LovePlusCharacterAxes.CharacterCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(storyGirlAxis), storyGirlAxis,
                    "LovePlus story girl axis must be 0..2.");
            }
            StoryGirlAxis = storyGirlAxis;
            Resolution = resolution ??
                throw new ArgumentNullException(nameof(resolution));
            ClothResolutions = (clothResolutions ?? new[] { resolution })
                .Where(value => value != null)
                .ToArray();
            if (ClothResolutions.Count == 0 ||
                ClothResolutions.Any(value =>
                    value.CharacterAxis != resolution.CharacterAxis))
            {
                throw new ArgumentException(
                    "LovePlus committed cloth resolutions must share the " +
                    "active character axis.",
                    nameof(clothResolutions));
            }
            HairResolution = hairResolution;
            GeneratedItems = (generatedItems ?? Array.Empty<uint>()).ToArray();
            NativeActiveItemOrder = (activeItems ?? throw new ArgumentNullException(nameof(activeItems))).ToArray();
            ActiveItems = NativeActiveItemOrder
                .OrderBy(value => value)
                .ToArray();
            HairColor = (hairColor ??
                    throw new ArgumentNullException(nameof(hairColor)))
                .ToArray();
            if (HairColor.Count != 3 ||
                HairColor.Any(value => value > byte.MaxValue))
            {
                throw new ArgumentException(
                    "LovePlus hair color must contain three byte values.",
                    nameof(hairColor));
            }
            SuntanMode = suntanMode;
            SuntanStrength = suntanStrength;
            CoordinateContext = coordinateContext;
            Mp3Equip = mp3Equip;
            CoatEquip = coatEquip;
            OuterEquip = outerEquip;
            ColorKind = colorKind;
            HairVariant = hairVariant;
        }

        public uint StoryGirlAxis { get; }
        public LovePlusFashionResolution Resolution { get; }
        public IReadOnlyList<LovePlusFashionResolution> ClothResolutions { get; }
        public LovePlusFashionResolution HairResolution { get; }
        public IReadOnlyList<uint> GeneratedItems { get; }
        public IReadOnlyList<uint> ActiveItems { get; }
        public IReadOnlyList<uint> NativeActiveItemOrder { get; }
        public IReadOnlyList<uint> HairColor { get; }
        public uint SuntanMode { get; }
        public uint? SuntanStrength { get; }
        public uint CoordinateContext { get; }
        public uint Mp3Equip { get; }
        public uint CoatEquip { get; }
        public uint OuterEquip { get; }
        public byte ColorKind { get; }
        public uint HairVariant { get; }
    }

    public sealed class LovePlusFashionAppearanceState
    {
        public LovePlusFashionAppearanceState(
            uint storyGirlAxis,
            LovePlusFashionResolution hairResolution,
            IEnumerable<uint> hairColor,
            uint suntanMode,
            uint? suntanStrength,
            IEnumerable<uint> generatedItems = null,
            byte colorKind = 0,
            uint hairVariant = 0)
        {
            if (storyGirlAxis >= LovePlusCharacterAxes.CharacterCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(storyGirlAxis), storyGirlAxis,
                    "LovePlus story girl axis must be 0..2.");
            }
            StoryGirlAxis = storyGirlAxis;
            HairResolution = hairResolution;
            GeneratedItems = (generatedItems ?? Array.Empty<uint>()).ToArray();
            HairColor = (hairColor ??
                    throw new ArgumentNullException(nameof(hairColor)))
                .ToArray();
            if (HairColor.Count != 3 ||
                HairColor.Any(value => value > byte.MaxValue))
            {
                throw new ArgumentException(
                    "LovePlus hair color must contain three byte values.",
                    nameof(hairColor));
            }
            SuntanMode = suntanMode;
            SuntanStrength = suntanStrength;
            ColorKind = colorKind;
            HairVariant = hairVariant;
        }

        public uint StoryGirlAxis { get; }
        public LovePlusFashionResolution HairResolution { get; }
        public IReadOnlyList<uint> GeneratedItems { get; }
        public IReadOnlyList<uint> HairColor { get; }
        public uint SuntanMode { get; }
        public uint? SuntanStrength { get; }
        public byte ColorKind { get; }
        public uint HairVariant { get; }
    }

    public static class LovePlusScriptClothingSeen
    {
        // 422b60 enumerates the heroine's selectors at 7ab854 and their
        // actual FSP palettes, in order. Each entry stores selector | variant<<16
        // at its index in Style+298. This is the entire table, not the Date pool.
        private static readonly uint[][] packedByIndex =
        {
            new uint[]
            {
                0x00006c, 0x00006d, 0x000064, 0x000065, 0x000068, 0x00006e, 0x00006f, 0x000070,
                0x650070, 0x000071, 0x000072, 0x650072, 0x0001ea, 0x0001eb, 0x0001ec, 0x0001ed,
                0x0001ee, 0x0001ef, 0x0001f0, 0x0001f1, 0x0001f2, 0x0001f3, 0x0001f4, 0x0001f5,
                0x00004f, 0x65004f, 0x000050, 0x650050, 0x000188, 0x650188, 0x660188, 0x670188,
                0x680188, 0x690188, 0x000189, 0x650189, 0x660189, 0x670189, 0x680189, 0x690189,
                0x0001d2, 0x0101d2, 0x0201d2, 0x0001d3, 0x0101d3, 0x0201d3, 0x0001d4, 0x0101d4,
                0x0201d4, 0x0001d5, 0x0101d5, 0x0201d5, 0x00018e, 0x000054, 0x000055,
            },
            new uint[]
            {
                0x0000bd, 0x0000be, 0x0000bf, 0x0000c0, 0x0000c1, 0x6500c1, 0x0000c2, 0x6500c2,
                0x0000c3, 0x00022a, 0x00022b, 0x00022c, 0x00022d, 0x00022e, 0x00022f, 0x000230,
                0x000231, 0x000232, 0x000233, 0x000234, 0x000235, 0x0000a2, 0x6500a2, 0x0000a3,
                0x6500a3, 0x000198, 0x650198, 0x660198, 0x670198, 0x680198, 0x690198, 0x000199,
                0x650199, 0x660199, 0x670199, 0x680199, 0x690199, 0x000212, 0x010212, 0x020212,
                0x000213, 0x010213, 0x020213, 0x000214, 0x010214, 0x020214, 0x000215, 0x010215,
                0x020215, 0x0000a9, 0x0000aa,
            },
            new uint[]
            {
                0x00010f, 0x000112, 0x000113, 0x000114, 0x000115, 0x000116, 0x650116, 0x000117,
                0x000118, 0x650118, 0x00026c, 0x00026d, 0x00026e, 0x00026f, 0x000270, 0x000271,
                0x000272, 0x000273, 0x000274, 0x000275, 0x000276, 0x000277, 0x0000f4, 0x6500f4,
                0x0000f5, 0x6500f5, 0x0001a7, 0x6501a7, 0x6601a7, 0x6701a7, 0x6801a7, 0x6901a7,
                0x0001a8, 0x6501a8, 0x6601a8, 0x6701a8, 0x6801a8, 0x6901a8, 0x000254, 0x010254,
                0x020254, 0x000255, 0x010255, 0x020255, 0x000256, 0x010256, 0x020256, 0x000257,
                0x010257, 0x020257, 0x0001ad, 0x0000f9, 0x0000fa, 0x0000fb,
            },
        };

        public static void Record(LovePlusLoverAppearanceState owner, uint girl, int selector, uint variant)
        {
            if (owner == null || girl >= packedByIndex.Length || selector < 0) return;
            var index = Array.IndexOf(packedByIndex[girl], (uint)(ushort)selector | (variant & 0xffu) << 16);
            // A pre-parity save can lack the entire history. A single
            // witnessed outfit does not establish the unknown prior bits.
            if (index < 0 || owner.clothing_seen_298 == null) return;
            if (owner.clothing_seen_298.Length != 4)
                throw new InvalidOperationException("The Lover Style clothing seen bank has the wrong size.");
            owner.clothing_seen_298[index / 32] |= 1u << (index % 32);
        }
    }

    public interface IScenarioFashionSink
    {
        void SetCloth(uint selector, uint variant, uint girlAxis);
        void Commit(uint girlAxis);
        void AddItem(uint selector, uint girlAxis);
        void RemoveItem(uint selector, uint girlAxis);
        void ClearItems(uint girlAxis);
        void SetHair(uint? fieldOne, uint? fieldTwo, uint girlAxis);
        void SetHairColor(uint value0, uint value1, uint value2, uint girlAxis);
        void SetSuntan(uint mode, uint? strength, uint girlAxis);
        void Coordinate(uint context, uint girlAxis);
        void SetLockMode(uint mode, uint girlAxis);
        void SetMp3Equip(uint equip, uint girlAxis);
        void SetCoatEquip(uint equip, uint girlAxis);
        void SetOuterEquip(uint equip, uint girlAxis);
        void InitializePresentBox(bool visible, uint girlAxis);
        void SetPresentBoxVisible(bool visible, uint girlAxis);
    }

    public interface IScenarioFashionOffCleanupSink
    {
        void ClearPresentBoxItemsOnOff(uint girlAxis);
    }

    public interface IScenarioDramaHairSink
    {
        void SetDramaHair(uint girlAxis);
    }

    public interface IScenarioFashionRelationshipSink
    {
        LovePlusSavedAppearance ReadScriptRelationshipAppearance(uint girlAxis);
    }
}
