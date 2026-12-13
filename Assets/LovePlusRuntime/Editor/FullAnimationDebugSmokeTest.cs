using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.EditorTests
{
    public static class FullAnimationDebugSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunFromCommandLineAsync();
        }

        private static async void RunFromCommandLineAsync()
        {
            try
            {
                await RunAll();
                Debug.Log("LOVEPLUS_FULL_ANIMATION_DEBUGGER_ALL_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(
                repository, "build", "LovePlusContentDebugScriptAll", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, true);
            Require(scan.Status == LovePlusContentScanStatus.Available, "full content scan");
            Require(scan.Files.Count >= 6546, "full content minimum file count");
            Require(LovePlusAnimationPackLibrary.TryCreate(
                    scan, out var animations, out var error),
                "full animation library: " + error);
            Require(LovePlusPerformanceLibrary.TryCreate(
                    scan, out var performance, out error),
                "performance library: " + error);
            Require(LovePlusModelDebugLibrary.TryCreate(
                    scan, out var models, out error),
                "full model library: " + error);
            Require(animations.Entries.Count == 2227, "2,227 catalog entries");
            Require(animations.Entries.Count(value => value.status == "valid") == 2214,
                "2,214 valid entries");
            Require(animations.Entries.Count(value => value.status != "valid") == 13,
                "13 placeholders");
            VerifyCompleteCharacterResourceCoverage(models);

            VerifySelectorPackCoverage(animations, performance);
            VerifyRawCatalogSeparatedFromSelectorPlayback(animations, performance);
            await VerifyCharacterMotion(animations, performance);
            await VerifyFashionComponent(performance, models);
            await VerifyGenericMotion(animations, models);
            VerifyMaterialTimeline(animations);
            VerifyPlaceholder(animations);
        }

        private static void VerifyCompleteCharacterResourceCoverage(
            LovePlusModelDebugLibrary models)
        {
            Require(models.Assets.Count == 2974, "complete model debug catalog entries");
            var characterAssets = models.Assets
                .Where(value =>
                    value.Entry.character == "manaka" ||
                    value.Entry.character == "rinko" ||
                    value.Entry.character == "nene")
                .ToArray();
            Require(characterAssets.Length == 1979, "all heroine-related model resources");
            Require(characterAssets.Count(value => value.Entry.character == "manaka") == 660,
                "all Manaka model resources");
            Require(characterAssets.Count(value => value.Entry.character == "rinko") == 675,
                "all Rinko model resources");
            Require(characterAssets.Count(value => value.Entry.character == "nene") == 644,
                "all Nene model resources");

            var menuRoles = new[]
            {
                "assembled_body",
                "assembled_character",
                "assembled_hair",
                "assembled_head",
                "assembled_lower_body",
                "assembly_reference",
                "base_hands",
                "character_effect",
                "clothing_body",
                "clothing_lower",
                "clothing_upper",
                "clothing_waist",
                "face",
                "full_character",
                "hair",
                "hand_accessory",
                "head_accessory",
                "neck_accessory",
                "other_character_component"
            };
            var unlistedRoles = characterAssets
                .Select(value => value.Entry.component_role)
                .Distinct(StringComparer.Ordinal)
                .Except(menuRoles, StringComparer.Ordinal)
                .ToArray();
            Require(unlistedRoles.Length == 0,
                "ANIM fashion menu covers every heroine model role: " +
                string.Join(",", unlistedRoles));
        }

        private static void VerifySelectorPackCoverage(
            LovePlusAnimationPackLibrary animations,
            LovePlusPerformanceLibrary performance)
        {
            foreach (var character in performance.Characters)
            {
                var playable = 0;
                var special = 0;
                foreach (var selector in performance.Presentation.motion_selectors)
                {
                    Require(
                        performance.Presentation.TryGetMotionTarget(
                            selector.selector,
                            character.character_axis,
                            0,
                            out var target),
                        character.id + " selector target " + selector.selector);
                    if (target.phase_groups.Length == 0 ||
                        target.portable_distinct_phase_sequence.Length == 0)
                    {
                        special++;
                        continue;
                    }
                    foreach (var phaseIndex in target.portable_distinct_phase_sequence)
                    {
                        var phase = target.phase_groups[phaseIndex - 1];
                        Require(
                            animations.FindMotion(target.package_id, phase.primary)?.status == "valid",
                            character.id + " selector " + selector.selector + " primary " + phase.primary);
                        foreach (var auxiliary in phase.auxiliaries)
                        {
                            Require(
                                animations.FindMotion(target.package_id, auxiliary)?.status == "valid",
                                character.id + " selector " + selector.selector + " auxiliary " + auxiliary);
                        }
                    }
                    playable++;
                }
                Require(playable == 1364, character.id + " 1,364 standard selectors");
                Require(special == 6, character.id + " six special auxiliary selectors");
            }
            Require(
                animations.FindMotion(2581, "m_01082_00")?.id ==
                "mot:Package_02581/m_01082_00.mot",
                "selector zero full-pack fallback");
            Require(
                animations.FindMotion(2610, "m_01360_20")?.id ==
                "mot:Package_02610/m_01360_20.mot",
                "selector one phase one full-pack fallback");
            Require(
                animations.FindMotion(2610, "m_01360_21")?.id ==
                "mot:Package_02610/m_01360_21.mot",
                "selector one phase two full-pack fallback");
        }

        private static void VerifyRawCatalogSeparatedFromSelectorPlayback(
            LovePlusAnimationPackLibrary animations,
            LovePlusPerformanceLibrary performance)
        {
            var rawEntry = animations.Find("mot:Package_02517/m_00010_41.mot");
            Require(rawEntry != null && rawEntry.status == "valid", "reported raw action fixture");
            Require(
                animations.PreviewFor(rawEntry.id)?.preview_kind == "character",
                "reported raw action remains a character preview resource");
            var exposedAsSelector = performance.Presentation.motion_selectors
                .SelectMany(value => value.runtime_targets)
                .Where(value => value.package_id == 2517)
                .SelectMany(value => value.phase_groups)
                .Any(value => value.primary == "m_00010_41" ||
                              Array.Exists(value.auxiliaries,
                                  clip => clip == "m_00010_41"));
            Require(!exposedAsSelector,
                "raw catalog fixture is not exposed as a composed motion selector");
        }

        private static async Task VerifyCharacterMotion(
            LovePlusAnimationPackLibrary animations,
            LovePlusPerformanceLibrary performance)
        {
            var parent = new GameObject("Full Animation Character Smoke");
            LovePlusLoadedPerformanceModel model = null;
            try
            {
                var character = performance.FindCharacter("manaka");
                var baseline = performance.VariantsFor("manaka").First(value => value.selector < 0);
                model = await LovePlusLoadedPerformanceModel.LoadAsync(
                    performance.CreateAsset("manaka", baseline.id),
                    performance.Presentation,
                    parent.transform,
                    9,
                    false,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                model.Presentation.enabled = false;
                var animation = model.Container.GetComponentInChildren<Animation>(true);
                animation.Stop();
                var entry = animations.FindMotion(2530, "m_00082_00");
                var skeleton = LovePlusBoneSkeleton.Read(
                    animations.CharacterSkeletonFile("manaka").FullPath);
                var embedded = model.AnimationClips.FirstOrDefault(value =>
                    value != null && value.name == entry.name);
                Require(embedded != null, "packed runtime embedded comparison clip");
                model.RestoreReferencePose();
                var bones = model.Container.GetComponentsInChildren<Transform>(true)
                    .Where(value => value.name.StartsWith("bone_", StringComparison.Ordinal))
                    .OrderBy(value => value.name, StringComparer.Ordinal)
                    .ToArray();
                const float comparisonFrame = 99f;
                embedded.SampleAnimation(
                    animation.gameObject,
                    comparisonFrame / LovePlusAnimationRuntimePlayer.SourceFramesPerSecond);
                var expectedPositions = bones.Select(value => value.localPosition).ToArray();
                var expectedRotations = bones.Select(value => value.localRotation).ToArray();
                var expectedScales = bones.Select(value => value.localScale).ToArray();
                model.RestoreReferencePose();
                using (var player = LovePlusAnimationRuntimePlayer.Create(
                           entry, animations.ReadEntryBytes(entry)))
                {
                    player.Bind(
                        model.Container,
                        skeleton.Bones.Select(value => value.Id).ToArray(),
                        animations.CharacterBundle("manaka").bone_id_aliases,
                        skeleton);
                    Require(player.MappedTrackCount > 20, "character MOT mapped tracks");
                    player.SeekNormalized(comparisonFrame / player.DurationFrames);
                    for (var index = 0; index < bones.Length; index++)
                    {
                        Require(
                            Vector3.Distance(expectedPositions[index], bones[index].localPosition) <
                            0.0001f,
                            "packed runtime position matches embedded clip at " +
                            bones[index].name);
                        var rotationError =
                            Quaternion.Angle(expectedRotations[index], bones[index].localRotation);
                        Require(
                            rotationError < 0.05f,
                            "packed runtime rotation matches embedded clip at " +
                            bones[index].name + " error=" +
                            rotationError.ToString("F4") + " expected=" +
                            expectedRotations[index].ToString("F6") + " actual=" +
                            bones[index].localRotation.ToString("F6"));
                        Require(
                            Vector3.Distance(expectedScales[index], bones[index].localScale) <
                            0.0001f,
                            "packed runtime scale matches embedded clip at " +
                            bones[index].name);
                    }
                }
                model.RestoreReferencePose();
                var untouchedBone = bones.First(value => value.name == "bone_10");
                var untouchedPosition = untouchedBone.localPosition;
                var untouchedRotation = untouchedBone.localRotation;
                var untouchedScale = untouchedBone.localScale;
                var reportedEntry = animations.FindMotion(2581, "m_01082_00");
                using (var player = LovePlusAnimationRuntimePlayer.Create(
                           reportedEntry,
                           animations.ReadEntryBytes(reportedEntry)))
                {
                    player.Bind(
                        model.Container,
                        skeleton.Bones.Select(value => value.Id).ToArray(),
                        animations.CharacterBundle("manaka").bone_id_aliases,
                        skeleton);
                    Require(
                        player.MappedTrackCount == 48 && player.UnmappedTrackCount == 4,
                        "reported selector zero effective track coverage");
                    player.SeekNormalized(0.7f);
                    Require(
                        Vector3.Distance(untouchedPosition, untouchedBone.localPosition) <
                        0.0001f &&
                        Quaternion.Angle(untouchedRotation, untouchedBone.localRotation) <
                        0.05f &&
                        Vector3.Distance(untouchedScale, untouchedBone.localScale) <
                        0.0001f,
                        "reported selector zero preserves untracked assembled bind bones");
                }
                Require(character != null, "character retained");
            }
            finally
            {
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static async Task VerifyGenericMotion(
            LovePlusAnimationPackLibrary animations,
            LovePlusModelDebugLibrary models)
        {
            var entry = animations.Find("mot:Package_00192/marker_kanransya.mot");
            var preview = animations.PreviewFor(entry.id);
            var profile = animations.FindProfile(preview.profile_signature);
            Require(preview.preview_kind == "model", "generic model preview mapping");
            var parent = new GameObject("Full Animation Generic Smoke");
            LovePlusLoadedDebugModel model = null;
            try
            {
                model = await LovePlusLoadedDebugModel.LoadAsync(
                    models.Find(preview.preview_model_id),
                    parent.transform,
                    9,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                model.ApplyReferencePose(false);
                using (var player = LovePlusAnimationRuntimePlayer.Create(
                           entry, animations.ReadEntryBytes(entry)))
                {
                    player.Bind(model.Container, profile.slot_bone_ids);
                    Require(player.MappedTrackCount == 1, "generic MOT mapped track");
                    var before = Snapshot(model.Container);
                    player.SeekNormalized(0.5f);
                    Require(before != Snapshot(model.Container), "generic MOT changes pose");
                }
            }
            finally
            {
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static async Task VerifyFashionComponent(
            LovePlusPerformanceLibrary performance,
            LovePlusModelDebugLibrary models)
        {
            var parent = new GameObject("Full Animation Fashion Component Smoke");
            LovePlusLoadedPerformanceModel character = null;
            LovePlusLoadedDebugModel hair = null;
            try
            {
                var baseline = performance.VariantsFor("manaka")
                    .First(value => value.selector < 0);
                character = await LovePlusLoadedPerformanceModel.LoadAsync(
                    performance.CreateAsset("manaka", baseline.id),
                    performance.Presentation,
                    parent.transform,
                    9,
                    false,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                var asset = models.Find("Package_00239/m_00_000");
                Require(asset != null && asset.Entry.component_role == "hair",
                    "Manaka hair component catalog");
                hair = await LovePlusLoadedDebugModel.LoadAsync(
                    asset,
                    parent.transform,
                    9,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                var mapped = character.BindSkinnedComponent(hair.Container);
                Require(mapped > 0, "hair component skinned renderer mapping");
                var characterBones = character.Container
                    .GetComponentsInChildren<Transform>(true)
                    .ToHashSet();
                Require(
                    hair.Container.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                        .SelectMany(value => value.bones)
                        .Where(value => value != null)
                        .All(characterBones.Contains),
                    "hair component uses active heroine skeleton");
                character.SetRoleVisible("hair", false);
                Require(!character.IsRoleVisible("hair"),
                    "original heroine hair hidden for component swap");
                character.SetRoleVisible("hair", true);
                Require(character.IsRoleVisible("hair"),
                    "original heroine hair restored");
            }
            finally
            {
                hair?.Dispose();
                character?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static void VerifyMaterialTimeline(LovePlusAnimationPackLibrary animations)
        {
            var entry = animations.Find("manm:Package_00216/bg_move04_a.manm");
            using (var player = LovePlusAnimationRuntimePlayer.Create(
                       entry, animations.ReadEntryBytes(entry)))
            {
                Require(player.IsMaterialAnimation, "MANM runtime type");
                var before = player.Diagnostic;
                player.SeekNormalized(0.5f);
                Require(before != player.Diagnostic, "MANM parameter timeline changes");
            }
        }

        private static void VerifyPlaceholder(LovePlusAnimationPackLibrary animations)
        {
            var entry = animations.Find("mot:Package_03631/manaka_00_daiseikou.mot");
            Require(entry.status == "empty_placeholder", "placeholder remains in catalog");
            Require(animations.ReadEntryBytes(entry).Length == 0, "placeholder has zero bytes");
        }

        private static string Snapshot(GameObject root) =>
            string.Join("|", root.GetComponentsInChildren<Transform>(true)
                .Where(value => value.name.StartsWith("bone_", StringComparison.Ordinal))
                .Take(100)
                .Select(value =>
                    value.localPosition.ToString("F4") + value.localRotation.ToString("F4")));

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Full animation debugger smoke failed: " + label);
            }
        }
    }
}
