using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed class LovePlusOriginalFashionComponent
    {
        public LovePlusOriginalFashionComponent(
            string key,
            string role,
            string source,
            short? selector,
            byte variant,
            int? physicalPackage,
            IEnumerable<string> models,
            IEnumerable<string> assets,
            string detail)
        {
            Key = RequireText(key, nameof(key));
            Role = RequireText(role, nameof(role));
            Source = RequireText(source, nameof(source));
            Selector = selector;
            Variant = variant;
            PhysicalPackage = physicalPackage;
            Models = (models ?? Array.Empty<string>()).ToArray();
            Assets = (assets ?? Array.Empty<string>()).ToArray();
            Detail = detail ?? string.Empty;
        }

        public string Key { get; }
        public string Role { get; }
        public string Source { get; }
        public short? Selector { get; }
        public byte Variant { get; }
        public int? PhysicalPackage { get; }
        public IReadOnlyList<string> Models { get; }
        public IReadOnlyList<string> Assets { get; }
        public string Detail { get; }

        public string Identity => string.Join(
            "|",
            new[]
            {
                Role,
                Source,
                Selector?.ToString() ?? "-",
                Variant.ToString(),
                PhysicalPackage?.ToString() ?? "-",
                string.Join(",", Models),
                string.Join(",", Assets),
                Detail
            });

        public string FormatCompact()
        {
            var resource = Models.Count != 0
                ? string.Join("+", Models)
                : Assets.Count != 0
                    ? string.Join("+", Assets.Select(AssetName))
                    : Selector.HasValue
                        ? $"#{Selector.Value}" +
                          (string.IsNullOrWhiteSpace(Detail)
                              ? string.Empty
                              : $"({Detail})")
                        : Detail;
            var package = PhysicalPackage.HasValue
                ? $"@P{PhysicalPackage.Value:D5}"
                : string.Empty;
            return $"{Key}={resource}{package}";
        }

        private static string AssetName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "<missing>";
            }
            var separator = value.LastIndexOf('/');
            return separator < 0 ? value : value.Substring(separator + 1);
        }

        private static string RequireText(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Fashion component text is empty.", name);
            }
            return value;
        }
    }

    public sealed class LovePlusOriginalCharacterDescriptor
    {
        internal LovePlusOriginalCharacterDescriptor(
            uint storyGirlAxis,
            IEnumerable<LovePlusOriginalFashionComponent> components)
        {
            StoryGirlAxis = storyGirlAxis;
            Components = (components ??
                    throw new ArgumentNullException(nameof(components)))
                .OrderBy(value => value.Key, StringComparer.Ordinal)
                .ToArray();
            if (Components.Select(value => value.Key)
                .Distinct(StringComparer.Ordinal).Count() != Components.Count)
            {
                throw new ArgumentException(
                    "Fashion descriptor component keys must be unique.",
                    nameof(components));
            }
        }

        public uint StoryGirlAxis { get; }
        public IReadOnlyList<LovePlusOriginalFashionComponent> Components { get; }

        public LovePlusOriginalFashionComponent Find(string key) =>
            Components.FirstOrDefault(value =>
                string.Equals(value.Key, key, StringComparison.Ordinal));

        public string FormatCompact()
        {
            var name = StoryGirlAxis == 0 ? "爱花" :
                StoryGirlAxis == 1 ? "凛子" : "宁宁";
            var visible = Components.Where(value =>
                    value.Key == "body" ||
                    value.Key.StartsWith("lower_", StringComparison.Ordinal) ||
                    value.Key.StartsWith("hair.", StringComparison.Ordinal) ||
                    value.Key.StartsWith("accessory", StringComparison.Ordinal))
                .Select(value => value.FormatCompact());
            var state = Components.Where(value =>
                    value.Key.StartsWith("item.", StringComparison.Ordinal) ||
                    value.Key.StartsWith("material.", StringComparison.Ordinal) ||
                    value.Key.StartsWith("equipment.", StringComparison.Ordinal))
                .Select(value => value.FormatCompact());
            return
                $"G{StoryGirlAxis}{name} 原版组件 descriptor\n" +
                string.Join(" · ", visible) + "\n" +
                string.Join(" · ", state);
        }
    }

    public sealed class LovePlusOriginalFashionDescriptorDiff
    {
        internal LovePlusOriginalFashionDescriptorDiff(
            uint storyGirlAxis,
            IEnumerable<string> changes)
        {
            StoryGirlAxis = storyGirlAxis;
            Changes = (changes ?? Array.Empty<string>()).ToArray();
        }

        public uint StoryGirlAxis { get; }
        public IReadOnlyList<string> Changes { get; }
        public bool Changed => Changes.Count != 0;

        public string FormatCompact() => Changed
            ? $"组件 Δ G{StoryGirlAxis}: {string.Join("；", Changes)}"
            : $"组件 G{StoryGirlAxis}: 无变化";
    }

    /// <summary>
    /// Composes inspectable component identities from the recovered owner state.
    /// Unknown item-to-model links remain FSP records instead of being guessed from
    /// the unrelated dense resource selector table.
    /// </summary>
    public sealed class LovePlusOriginalFashionDescriptorComposer
    {
        private readonly LovePlusFashionDocument database;

        public LovePlusOriginalFashionDescriptorComposer(
            LovePlusFashionDocument fashionDatabase)
        {
            database = fashionDatabase ??
                throw new ArgumentNullException(nameof(fashionDatabase));
        }

        public LovePlusOriginalCharacterDescriptor Compose(
            LovePlusOriginalFashionSnapshot state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }
            if (!database.TryGetInitialAppearance(
                    state.StoryGirlAxis,
                    out var appearance))
            {
                throw new InvalidOperationException(
                    $"Initial appearance is missing for G{state.StoryGirlAxis}.");
            }

            var components = new Dictionary<string, LovePlusOriginalFashionComponent>(
                StringComparer.Ordinal);
            foreach (var component in appearance.base_components)
            {
                var key = component.role == "hair" ? "hair.primary" : component.role;
                components[key] = new LovePlusOriginalFashionComponent(
                    key,
                    component.role,
                    "startup-direct-base",
                    null,
                    0,
                    component.physical_package,
                    new[] { component.model_base },
                    new[] { component.model_component },
                    string.Empty);
            }

            var presentationAxis =
                LovePlusCharacterAxes.PresentationAxisFromStoryGirl(
                    state.StoryGirlAxis);
            var visibleCloth = new LovePlusFashionResolution[4];
            for (var slot = 0; slot < state.ClothSelectors.Count; slot++)
            {
                var selector = state.ClothSelectors[slot];
                if (!selector.HasValue || selector.Value < 0 ||
                    !database.TryResolveCloth(
                        presentationAxis,
                        checked((uint)selector.Value),
                        state.ClothVariants[slot],
                        out var resolution))
                {
                    continue;
                }
                visibleCloth[slot] = resolution;
            }
            var rawBodySelector = visibleCloth[0]?.Selector;
            LovePlusFashionMp3EquipmentRuleData mp3Rule = null;
            if (rawBodySelector.HasValue &&
                database.TryGetMp3EquipmentRule(
                    state.StoryGirlAxis, state.Mp3Equip, out mp3Rule) &&
                mp3Rule.TryMapBody(rawBodySelector.Value, out var mappedBody) &&
                database.TryResolveCloth(
                    presentationAxis,
                    mappedBody,
                    visibleCloth[0].Variant,
                    out var mappedResolution))
            {
                visibleCloth[0] = mappedResolution;
                visibleCloth[2] = mappedResolution.Record.linked_leg_selector >= 0 &&
                    database.TryResolveCloth(
                        presentationAxis,
                        checked((uint)mappedResolution.Record.linked_leg_selector),
                        0,
                        out var mappedLeg)
                    ? mappedLeg
                    : null;
            }
            if (state.CoatEquip == 1)
            {
                visibleCloth[3] = null;
            }
            if (state.OuterEquip == 0 && visibleCloth[0] != null)
            {
                database.TryResolveOuterUnequippedCloth(
                    presentationAxis,
                    visibleCloth[0].Selector,
                    visibleCloth[0].Variant,
                    out visibleCloth[0]);
            }
            for (var slot = 0; slot < visibleCloth.Length; slot++)
            {
                if (visibleCloth[slot] != null)
                {
                    ApplyClothResolution(components, slot, visibleCloth[slot]);
                }
            }

            if (state.HairSelector.HasValue && state.HairSelector.Value >= 0 &&
                database.TryGetResource(
                    checked((uint)state.HairSelector.Value),
                    out var hairResource))
            {
                components["hair.primary"] = ResourceComponent(
                    "hair.primary",
                    "hair",
                    "fashion-hair-selector",
                    state.HairSelector.Value,
                    0,
                    hairResource);
                if (database.TryGetVisibleHairAssembly(
                        state.StoryGirlAxis,
                        out var fixedHair))
                {
                    components["hair.fixed"] = new LovePlusOriginalFashionComponent(
                        "hair.fixed",
                        "hair-fixed-role",
                        "verified-visible-hair-fixed-role",
                        null,
                        0,
                        fixedHair.physical_package,
                        fixedHair.model_bases,
                        fixedHair.model_components,
                        "fixed role is merged with the descriptor-selected hair");
                }
            }

            for (var slot = 0; slot < state.ItemSelectors.Count; slot++)
            {
                var selector = state.ItemSelectors[slot];
                if (!selector.HasValue || selector.Value < 0)
                {
                    continue;
                }
                components[$"item.slot{slot}"] = ItemComponent(
                    state.StoryGirlAxis,
                    slot,
                    selector.Value);
            }
            if (mp3Rule != null && rawBodySelector.HasValue &&
                mp3Rule.AddsItemFor(rawBodySelector.Value))
            {
                var selector = checked((short)mp3Rule.item_selector);
                components["equipment.mp3.item"] = ItemComponent(
                    state.StoryGirlAxis,
                    7,
                    selector,
                    "equipment.mp3.item");
            }

            AddMaterialAndEquipmentState(components, state);
            return new LovePlusOriginalCharacterDescriptor(
                state.StoryGirlAxis,
                components.Values);
        }

        public LovePlusOriginalFashionDescriptorDiff Diff(
            LovePlusOriginalCharacterDescriptor before,
            LovePlusOriginalCharacterDescriptor after)
        {
            if (before == null || after == null ||
                before.StoryGirlAxis != after.StoryGirlAxis)
            {
                throw new ArgumentException(
                    "Fashion descriptors must target the same story girl.");
            }
            var oldByKey = before.Components.ToDictionary(
                value => value.Key,
                StringComparer.Ordinal);
            var newByKey = after.Components.ToDictionary(
                value => value.Key,
                StringComparer.Ordinal);
            var changes = new List<string>();
            foreach (var key in oldByKey.Keys.Except(newByKey.Keys).OrderBy(value => value))
            {
                changes.Add($"− {oldByKey[key].FormatCompact()}");
            }
            foreach (var key in newByKey.Keys.Except(oldByKey.Keys).OrderBy(value => value))
            {
                changes.Add($"+ {newByKey[key].FormatCompact()}");
            }
            foreach (var key in oldByKey.Keys.Intersect(newByKey.Keys).OrderBy(value => value))
            {
                if (!string.Equals(
                        oldByKey[key].Identity,
                        newByKey[key].Identity,
                        StringComparison.Ordinal))
                {
                    changes.Add(
                        $"~ {oldByKey[key].FormatCompact()} → " +
                        newByKey[key].FormatCompact());
                }
            }
            return new LovePlusOriginalFashionDescriptorDiff(
                after.StoryGirlAxis,
                changes);
        }

        private static void ApplyClothResolution(
            IDictionary<string, LovePlusOriginalFashionComponent> components,
            int slot,
            LovePlusFashionResolution resolution)
        {
            var role = slot == 0 ? "body" :
                slot == 1 ? "inner" :
                slot == 2 ? "lower_06" : "outer";
            components[role] = ResourceComponent(
                role,
                role,
                $"fashion-cloth-slot-{slot}",
                checked((short)resolution.Selector),
                checked((byte)resolution.Variant),
                resolution.Resource);
        }

        private LovePlusOriginalFashionComponent ItemComponent(
            uint storyGirl,
            int slot,
            short selector,
            string componentKey = null)
        {
            var key = componentKey ?? $"item.slot{slot}";
            if (!database.TryGetItemSelector(
                    checked((uint)selector),
                    out var item))
            {
                return new LovePlusOriginalFashionComponent(
                    key,
                    "item",
                    "unresolved-item-selector",
                    selector,
                    0,
                    null,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    "item selector is outside the recovered table");
            }
            if (database.TryResolveItemVisual(
                    storyGirl,
                    checked((uint)selector),
                    out var visual))
            {
                var resolved = visual.status == "resolved";
                var expectedModel = string.IsNullOrWhiteSpace(visual.model_base)
                    ? "-"
                    : visual.model_base;
                return new LovePlusOriginalFashionComponent(
                    key,
                    string.IsNullOrWhiteSpace(visual.replacement_role)
                        ? "item"
                        : visual.replacement_role,
                    $"item-fsp-{visual.status}",
                    selector,
                    0,
                    resolved ? visual.physical_package : (int?)null,
                    resolved
                        ? new[] { visual.model_base }
                        : Array.Empty<string>(),
                    Array.Empty<string>(),
                    $"family={visual.accessory_family_code}/" +
                    $"{visual.accessory_family}, item={visual.item_index}, " +
                    $"axisHint={visual.record_character_axis_hint}, " +
                    $"axisMatch={visual.record_axis_matches_story_girl}, " +
                    $"expectedModel={expectedModel}, " +
                    $"confidence={visual.resolution_confidence}");
            }
            return new LovePlusOriginalFashionComponent(
                key,
                "item",
                "item-fsp-record",
                selector,
                0,
                null,
                Array.Empty<string>(),
                Array.Empty<string>(),
                $"axis={item.field_06_signed}, fields07..10=" +
                string.Join("/", item.fields_07_to_10));
        }

        private static void AddMaterialAndEquipmentState(
            IDictionary<string, LovePlusOriginalFashionComponent> components,
            LovePlusOriginalFashionSnapshot state)
        {
            components["material.hairColor"] = StateComponent(
                "material.hairColor",
                "hair-material",
                string.Join("/", state.HairColor));
            components["material.suntan"] = StateComponent(
                "material.suntan",
                "skin-material",
                $"{state.SuntanMode}/{state.SuntanLevel}");
            if (state.Mp3Equip != 0)
            {
                components["equipment.mp3"] = StateComponent(
                    "equipment.mp3", "equipment", state.Mp3Equip.ToString());
            }
            if (state.CoatEquip != 0)
            {
                components["equipment.coat"] = StateComponent(
                    "equipment.coat", "equipment", state.CoatEquip.ToString());
            }
            if (state.OuterEquip != 0)
            {
                components["equipment.outer"] = StateComponent(
                    "equipment.outer", "equipment", state.OuterEquip.ToString());
            }
        }

        private static LovePlusOriginalFashionComponent ResourceComponent(
            string key,
            string role,
            string source,
            short selector,
            byte variant,
            LovePlusFashionResourceData resource) =>
            new LovePlusOriginalFashionComponent(
                key,
                role,
                source,
                selector,
                variant,
                resource.physical_package,
                resource.model_bases,
                resource.model_components,
                $"{resource.status}; descriptor=" +
                $"{resource.descriptor_type} {resource.descriptor_name}; " +
                $"geometry={resource.geometry_action}");

        private static LovePlusOriginalFashionComponent StateComponent(
            string key,
            string role,
            string value) =>
            new LovePlusOriginalFashionComponent(
                key,
                role,
                "owner-state",
                null,
                0,
                null,
                Array.Empty<string>(),
                Array.Empty<string>(),
                value);
    }
}
