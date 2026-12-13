using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Owns one persistent character skeleton. Fashion visuals are imported as
    /// complete GLBs for validation, then only the requested renderer slots are
    /// rebound to this skeleton at runtime.
    /// </summary>
    public sealed class LovePlusCharacterAvatarController : MonoBehaviour
    {
        private sealed class BaseBindposeReference
        {
            public Matrix4x4 Bindpose;
            public Transform RendererTransform;
        }

        private sealed class ItemAccessoryInstance
        {
            public uint Selector;
            public string ResourcePath;
            public GameObject Root;
        }

        private const string RebasedMeshPrefix = "LovePlus rebased mesh ";
        private readonly Dictionary<string, Renderer[]> baseRenderersByRole =
            new Dictionary<string, Renderer[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, GameObject> overridesByRole =
            new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private readonly Dictionary<string, ItemAccessoryInstance>
            itemAccessoriesByRole =
                new Dictionary<string, ItemAccessoryInstance>(
                    StringComparer.Ordinal);
        private Dictionary<string, Transform> baseBones =
            new Dictionary<string, Transform>(StringComparer.Ordinal);
        private readonly Dictionary<string, BaseBindposeReference>
            baseBindposesByBone =
                new Dictionary<string, BaseBindposeReference>(StringComparer.Ordinal);
        private LovePlusCharacterPresentationController presentation;
        private Action<GameObject> configureVisual;
        private GameObject activeVisual;
        private GameObject activeAccessory;
        private string activeResourcePath;
        private string activeFashionResourcePath;
        private string activeAccessoryPath;
        private bool visualVisible = true;

        public void SetVisualVisible(bool visible)
        {
            visualVisible = visible;
            if (activeVisual != null) activeVisual.SetActive(visible);
        }

        public GameObject ActiveVisual => activeVisual;
        public string ActiveResourcePath => activeResourcePath;
        public string ActiveFashionResourcePath => activeFashionResourcePath;
        public int OverrideRoleCount => overridesByRole.Count;
        public IReadOnlyCollection<string> ActiveFashionRoles =>
            overridesByRole.Keys.ToArray();
        public string ActiveAccessoryPath => activeAccessoryPath;
        public IReadOnlyCollection<string> ActiveItemAccessoryRoles =>
            itemAccessoriesByRole.Keys.ToArray();
        public int ActiveItemAccessoryCount => itemAccessoriesByRole.Count;

        public bool TryGetItemAccessory(
            string role,
            out uint selector,
            out string resourcePath)
        {
            if (itemAccessoriesByRole.TryGetValue(role, out var item))
            {
                selector = item.Selector;
                resourcePath = item.ResourcePath;
                return true;
            }
            selector = 0;
            resourcePath = null;
            return false;
        }

        public void Initialize(
            LovePlusCharacterPresentationController presentationController,
            Action<GameObject> visualConfigurator)
        {
            presentation = presentationController ??
                throw new ArgumentNullException(nameof(presentationController));
            configureVisual = visualConfigurator;
        }

        public bool LoadBaseVisual(
            GameObject prefab,
            string resourcePath,
            IEnumerable<AnimationClip> clips)
        {
            if (prefab == null)
            {
                throw new ArgumentNullException(nameof(prefab));
            }
            if (string.IsNullOrWhiteSpace(resourcePath))
            {
                throw new ArgumentException("Character resource path is empty.", nameof(resourcePath));
            }

            GameObject candidate;
            using (new Unity.Profiling.ProfilerMarker("LovePlus.Loading.EmbeddedInstantiate").Auto())
                candidate = Instantiate(prefab, transform);
            candidate.SetActive(false);
            LovePlusModelSkinning.Configure(candidate);
            candidate.name = $"LovePlus original character ({resourcePath})";
            candidate.transform.localPosition = Vector3.zero;
            candidate.transform.localRotation = Quaternion.identity;
            candidate.transform.localScale = Vector3.one;
            try
            {
                using (new Unity.Profiling.ProfilerMarker("LovePlus.Loading.EmbeddedMaterials").Auto())
                    if (!LovePlusEmbeddedNativeMaterials.TryBind(candidate, resourcePath)) configureVisual?.Invoke(candidate);
            }
            catch
            {
                DestroyObject(candidate);
                throw;
            }

            var animator = candidate.GetComponentInChildren<Animator>(true);
            if (animator == null)
            {
                DestroyObject(candidate);
                Debug.LogError(
                    $"LOVEPLUS_AVATAR_BASE_REJECTED: resource={resourcePath}, reason=no Animator",
                    this);
                return false;
            }

            ClearAccessory();
            ClearItemAccessories();
            ClearOverrides();
            if (activeVisual != null)
            {
                DestroyObject(activeVisual);
            }
            activeVisual = candidate;
            activeResourcePath = resourcePath;
            using (new Unity.Profiling.ProfilerMarker("LovePlus.Loading.EmbeddedIndexBones").Auto())
            {
                baseBones = BuildBoneMap(candidate);
                IndexBaseRenderers();
                IndexBaseBindposes();
            }
            LovePlusNativeGazeController gaze;
            using (new Unity.Profiling.ProfilerMarker("LovePlus.Loading.EmbeddedGaze").Auto())
                gaze = LovePlusNativeGazeController.Bind(candidate, null,
                    LovePlusNativeGazeSolver.EmbeddedBones(resourcePath));
            using (new Unity.Profiling.ProfilerMarker("LovePlus.Loading.EmbeddedAnimation").Auto())
                presentation.InitializeEmbedded(candidate, animator, clips ?? Array.Empty<AnimationClip>(),
                    LovePlusNativeGazeSolver.EmbeddedBones(resourcePath));
            gaze.UseState(presentation.GazeState);
            candidate.SetActive(visualVisible);
            Debug.Log(
                $"LOVEPLUS_AVATAR_BASE_READY: resource={resourcePath}, " +
                $"roles=[{string.Join(",", baseRenderersByRole.Keys.OrderBy(value => value))}], " +
                $"bones={baseBones.Count}",
                this);
            return true;
        }

        public bool ApplyFashionSlots(
            GameObject donorPrefab,
            string resourcePath,
            IEnumerable<AnimationClip> clips,
            params string[] roles)
        {
            if (activeVisual == null || donorPrefab == null)
            {
                return false;
            }
            var requestedRoles = new HashSet<string>(
                roles?.Where(value => !string.IsNullOrWhiteSpace(value)) ??
                Array.Empty<string>(),
                StringComparer.Ordinal);
            if (requestedRoles.Count == 0)
            {
                throw new ArgumentException("At least one fashion role is required.", nameof(roles));
            }

            var candidate = Instantiate(donorPrefab, transform);
            candidate.name = $"LovePlus fashion donor ({resourcePath})";
            candidate.transform.localPosition = Vector3.zero;
            candidate.transform.localRotation = Quaternion.identity;
            candidate.transform.localScale = Vector3.one;
            candidate.SetActive(false);

            var activeBones = baseBones;
            var donorRenderers = candidate.GetComponentsInChildren<Renderer>(true)
                .Where(value => requestedRoles.Contains(RendererRole(value)))
                .ToArray();
            var foundRoles = donorRenderers
                .Select(RendererRole)
                .ToHashSet(StringComparer.Ordinal);
            var missingRoles = requestedRoles.Except(foundRoles).ToArray();
            if (missingRoles.Length != 0)
            {
                DestroyObject(candidate);
                Debug.LogError(
                    $"LOVEPLUS_FASHION_SLOT_REJECTED: resource={resourcePath}, " +
                    $"missingRoles=[{string.Join(",", missingRoles)}]",
                    this);
                return false;
            }

            foreach (var skinned in donorRenderers.OfType<SkinnedMeshRenderer>())
            {
                var sourceBones = skinned.bones;
                var sourceMesh = skinned.sharedMesh;
                var remappedBones = new Transform[sourceBones.Length];
                var remappedBindposes = new Matrix4x4[sourceBones.Length];
                if (sourceMesh == null ||
                    sourceMesh.bindposes.Length != sourceBones.Length)
                {
                    DestroyObject(candidate);
                    Debug.LogError(
                        $"LOVEPLUS_FASHION_SLOT_REJECTED: resource={resourcePath}, " +
                        $"renderer={skinned.name}, reason=invalid bindpose count",
                        this);
                    return false;
                }
                for (var index = 0; index < sourceBones.Length; index++)
                {
                    var source = sourceBones[index];
                    if (source == null || !activeBones.TryGetValue(source.name, out var target))
                    {
                        DestroyObject(candidate);
                        Debug.LogError(
                            $"LOVEPLUS_FASHION_SLOT_REJECTED: resource={resourcePath}, " +
                            $"renderer={skinned.name}, missingBone={source?.name ?? "<null>"}",
                            this);
                        return false;
                    }
                    if (!baseBindposesByBone.TryGetValue(
                            source.name,
                            out var baseBindpose))
                    {
                        DestroyObject(candidate);
                        Debug.LogError(
                            $"LOVEPLUS_FASHION_SLOT_REJECTED: resource={resourcePath}, " +
                            $"renderer={skinned.name}, missingBindpose={source.name}",
                            this);
                        return false;
                    }
                    remappedBones[index] = target;
                    remappedBindposes[index] =
                        baseBindpose.Bindpose *
                        baseBindpose.RendererTransform.worldToLocalMatrix *
                        skinned.transform.localToWorldMatrix;
                }
                var rebasedMesh = Instantiate(skinned.sharedMesh);
                rebasedMesh.name = RebasedMeshPrefix + skinned.sharedMesh.name;
                rebasedMesh.bindposes = remappedBindposes;
                skinned.sharedMesh = rebasedMesh;
                skinned.bones = remappedBones;
                if (skinned.rootBone != null &&
                    activeBones.TryGetValue(skinned.rootBone.name, out var rootBone))
                {
                    skinned.rootBone = rootBone;
                }
            }

            var pendingByRole = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            foreach (var role in requestedRoles)
            {
                var slotRoot = new GameObject($"Fashion slot {role} ({resourcePath})");
                slotRoot.transform.SetParent(activeVisual.transform, false);
                pendingByRole.Add(role, slotRoot);
            }
            foreach (var renderer in donorRenderers)
            {
                renderer.enabled = false;
                renderer.transform.SetParent(
                    pendingByRole[RendererRole(renderer)].transform,
                    true);
            }

            // Bind after transfer: each independently replaceable slot owns its
            // material/texture instances. Destroying the temporary donor must
            // neither release a live slot nor retain unselected donor textures.
            try
            {
                foreach (var slotRoot in pendingByRole.Values) ConfigureOwnedVisual(slotRoot, resourcePath);
            }
            catch
            {
                foreach (var slotRoot in pendingByRole.Values) DestroyObject(slotRoot);
                DestroyObject(candidate);
                throw;
            }

            foreach (var role in requestedRoles)
            {
                if (overridesByRole.TryGetValue(role, out var previous))
                {
                    DestroyObject(previous);
                    overridesByRole.Remove(role);
                }
                baseRenderersByRole.TryGetValue(role, out var baseRenderers);
                SetRenderersEnabled(baseRenderers, false);
                var replacement = pendingByRole[role];
                overridesByRole[role] = replacement;
                SetRenderersEnabled(
                    replacement.GetComponentsInChildren<Renderer>(true),
                    true);
            }
            DestroyObject(candidate);
            activeFashionResourcePath = resourcePath;
            presentation.AddAnimationClips(clips ?? Array.Empty<AnimationClip>());
            Debug.Log(
                $"LOVEPLUS_FASHION_SLOTS_APPLIED: resource={resourcePath}, " +
                $"roles=[{string.Join(",", requestedRoles.OrderBy(value => value))}], " +
                $"renderers={donorRenderers.Length}",
                this);
            return true;
        }

        public void RetainFashionRoles(IEnumerable<string> roles)
        {
            var retained = new HashSet<string>(
                roles ?? Array.Empty<string>(),
                StringComparer.Ordinal);
            foreach (var role in overridesByRole.Keys
                         .Where(value => !retained.Contains(value))
                         .ToArray())
            {
                DestroyObject(overridesByRole[role]);
                overridesByRole.Remove(role);
            }
            foreach (var pair in baseRenderersByRole)
            {
                SetRenderersEnabled(
                    pair.Value,
                    !overridesByRole.ContainsKey(pair.Key));
            }
            if (overridesByRole.Count == 0)
            {
                activeFashionResourcePath = null;
            }
        }

        public bool SetAccessory(
            GameObject prefab,
            string resourcePath,
            int hostBoneSlot,
            bool visible)
        {
            ClearAccessory();
            if (!visible)
            {
                return true;
            }
            if (activeVisual == null || prefab == null || hostBoneSlot < 0)
            {
                return false;
            }
            var hostName = $"bone_{hostBoneSlot}";
            var host = activeVisual.GetComponentsInChildren<Transform>(true)
                .SingleOrDefault(value => value.name == hostName);
            if (host == null)
            {
                Debug.LogError(
                    $"LOVEPLUS_FASHION_ACCESSORY_REJECTED: resource={resourcePath}, " +
                    $"missingHost={hostName}",
                    this);
                return false;
            }

            activeAccessory = Instantiate(prefab, host);
            activeAccessory.name = $"LovePlus fashion accessory ({resourcePath})";
            activeAccessory.transform.localPosition = Vector3.zero;
            activeAccessory.transform.localRotation = Quaternion.identity;
            activeAccessory.transform.localScale = Vector3.one;
            var accessoryAnimator = activeAccessory.GetComponentInChildren<Animator>(true);
            if (accessoryAnimator != null)
            {
                accessoryAnimator.enabled = false;
            }
            ConfigureOwnedVisual(activeAccessory, resourcePath);
            activeAccessoryPath = resourcePath;
            Debug.Log(
                $"LOVEPLUS_FASHION_ACCESSORY_APPLIED: resource={resourcePath}, host={hostName}",
                this);
            return true;
        }

        public void SetBaseRolesVisible(
            bool visible,
            params string[] roles)
        {
            foreach (var role in roles ??
                     Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(role))
                {
                    continue;
                }
                baseRenderersByRole.TryGetValue(
                    role,
                    out var renderers);
                SetRenderersEnabled(renderers, visible);
            }
        }

        public bool SetItemAccessory(
            string role,
            uint selector,
            GameObject prefab,
            string resourcePath,
            int hostBoneSlot,
            TextAsset poseAsset = null,
            Vector3? localPosition = null)
        {
            if (string.IsNullOrWhiteSpace(role) ||
                string.IsNullOrWhiteSpace(resourcePath))
            {
                throw new ArgumentException(
                    "Item accessory role and resource path are required.");
            }
            if (itemAccessoriesByRole.TryGetValue(role, out var current) &&
                current.Selector == selector &&
                current.ResourcePath == resourcePath &&
                current.Root != null)
            {
                return true;
            }
            if (activeVisual == null || prefab == null || hostBoneSlot < 0)
            {
                return false;
            }
            var hostName = $"bone_{hostBoneSlot}";
            if (!baseBones.TryGetValue(hostName, out var host))
            {
                Debug.LogError(
                    $"LOVEPLUS_FASHION_ITEM_REJECTED: role={role}, " +
                    $"selector={selector}, resource={resourcePath}, " +
                    $"missingHost={hostName}",
                    this);
                return false;
            }

            var candidate = Instantiate(prefab, host);
            candidate.name =
                $"LovePlus item {role} #{selector} ({resourcePath})";
            candidate.transform.localPosition = localPosition ?? Vector3.zero;
            candidate.transform.localRotation = Quaternion.identity;
            candidate.transform.localScale = Vector3.one;
            var accessoryAnimator = candidate.GetComponentInChildren<Animator>(true);
            if (accessoryAnimator != null)
            {
                accessoryAnimator.enabled = false;
            }
            ConfigureOwnedVisual(candidate, resourcePath);

            // Hand pose is submitted by the shared native motion owner after
            // regional/automatic upper layers, not by an item-local player.

            if (current?.Root != null)
            {
                DestroyObject(current.Root);
            }
            itemAccessoriesByRole[role] = new ItemAccessoryInstance
            {
                Selector = selector,
                ResourcePath = resourcePath,
                Root = candidate,
            };
            Debug.Log(
                $"LOVEPLUS_FASHION_ITEM_APPLIED: role={role}, " +
                $"selector={selector}, resource={resourcePath}, " +
                $"host={hostName}",
                this);
            return true;
        }

        public bool SetSkinnedItemAccessory(
            string role,
            uint selector,
            GameObject donorPrefab,
            string resourcePath,
            string sourceRole)
        {
            if (string.IsNullOrWhiteSpace(role) ||
                string.IsNullOrWhiteSpace(resourcePath) ||
                string.IsNullOrWhiteSpace(sourceRole))
            {
                throw new ArgumentException(
                    "Skinned item role, resource path, and source role are required.");
            }
            if (itemAccessoriesByRole.TryGetValue(role, out var current) &&
                current.Selector == selector &&
                current.ResourcePath == resourcePath &&
                current.Root != null)
            {
                return true;
            }
            if (activeVisual == null || donorPrefab == null)
            {
                return false;
            }

            var candidate = Instantiate(donorPrefab, transform);
            candidate.name = $"LovePlus item donor ({resourcePath})";
            candidate.transform.localPosition = Vector3.zero;
            candidate.transform.localRotation = Quaternion.identity;
            candidate.transform.localScale = Vector3.one;
            candidate.SetActive(false);

            var donorRenderers = candidate.GetComponentsInChildren<Renderer>(true)
                .Where(value => RendererRole(value) == sourceRole)
                .ToArray();
            if (donorRenderers.Length == 0)
            {
                DestroyObject(candidate);
                Debug.LogError(
                    $"LOVEPLUS_FASHION_ITEM_REJECTED: role={role}, " +
                    $"selector={selector}, resource={resourcePath}, " +
                    $"missingSourceRole={sourceRole}",
                    this);
                return false;
            }

            foreach (var skinned in donorRenderers.OfType<SkinnedMeshRenderer>())
            {
                var sourceBones = skinned.bones;
                var sourceMesh = skinned.sharedMesh;
                if (sourceMesh == null ||
                    sourceMesh.bindposes.Length != sourceBones.Length)
                {
                    DestroyObject(candidate);
                    return false;
                }
                var remappedBones = new Transform[sourceBones.Length];
                var remappedBindposes = new Matrix4x4[sourceBones.Length];
                for (var index = 0; index < sourceBones.Length; index++)
                {
                    var source = sourceBones[index];
                    if (source == null ||
                        !baseBones.TryGetValue(source.name, out var target) ||
                        !baseBindposesByBone.TryGetValue(
                            source.name,
                            out var baseBindpose))
                    {
                        DestroyObject(candidate);
                        Debug.LogError(
                            $"LOVEPLUS_FASHION_ITEM_REJECTED: role={role}, " +
                            $"selector={selector}, resource={resourcePath}, " +
                            $"missingBone={source?.name ?? "<null>"}",
                            this);
                        return false;
                    }
                    remappedBones[index] = target;
                    remappedBindposes[index] =
                        baseBindpose.Bindpose *
                        baseBindpose.RendererTransform.worldToLocalMatrix *
                        skinned.transform.localToWorldMatrix;
                }
                var rebasedMesh = Instantiate(skinned.sharedMesh);
                rebasedMesh.name = RebasedMeshPrefix + skinned.sharedMesh.name;
                rebasedMesh.bindposes = remappedBindposes;
                skinned.sharedMesh = rebasedMesh;
                skinned.bones = remappedBones;
                if (skinned.rootBone != null &&
                    baseBones.TryGetValue(skinned.rootBone.name, out var rootBone))
                {
                    skinned.rootBone = rootBone;
                }
            }

            var root = new GameObject(
                $"LovePlus item {role} #{selector} ({resourcePath})");
            root.transform.SetParent(activeVisual.transform, false);
            foreach (var renderer in donorRenderers)
            {
                renderer.enabled = false;
                renderer.transform.SetParent(root.transform, true);
            }
            try { ConfigureOwnedVisual(root, resourcePath); }
            catch
            {
                DestroyObject(root);
                DestroyObject(candidate);
                throw;
            }
            DestroyObject(candidate);

            if (current?.Root != null)
            {
                DestroyObject(current.Root);
            }
            itemAccessoriesByRole[role] = new ItemAccessoryInstance
            {
                Selector = selector,
                ResourcePath = resourcePath,
                Root = root,
            };
            SetRenderersEnabled(
                root.GetComponentsInChildren<Renderer>(true),
                true);
            Debug.Log(
                $"LOVEPLUS_FASHION_SKINNED_ITEM_APPLIED: role={role}, " +
                $"selector={selector}, resource={resourcePath}, " +
                $"sourceRole={sourceRole}, renderers={donorRenderers.Length}",
                this);
            return true;
        }

        private void ConfigureOwnedVisual(GameObject root, string resourcePath)
        {
            try
            {
                if (!LovePlusEmbeddedNativeMaterials.TryBind(root, resourcePath)) configureVisual?.Invoke(root);
            }
            catch
            {
                DestroyObject(root);
                throw;
            }
        }

        public void RetainItemAccessoryRoles(IEnumerable<string> roles)
        {
            var retained = new HashSet<string>(
                roles ?? Array.Empty<string>(),
                StringComparer.Ordinal);
            foreach (var role in itemAccessoriesByRole.Keys
                         .Where(value => !retained.Contains(value))
                         .ToArray())
            {
                DestroyObject(itemAccessoriesByRole[role].Root);
                itemAccessoriesByRole.Remove(role);
                Debug.Log(
                    $"LOVEPLUS_FASHION_ITEM_REMOVED: role={role}",
                    this);
            }
        }

        public void ClearAccessory()
        {
            if (activeAccessory != null)
            {
                DestroyObject(activeAccessory);
            }
            activeAccessory = null;
            activeAccessoryPath = null;
        }

        public void ClearItemAccessories()
        {
            foreach (var item in itemAccessoriesByRole.Values)
            {
                DestroyObject(item.Root);
            }
            itemAccessoriesByRole.Clear();
        }

        private void ResetFashionSlots()
        {
            foreach (var replacement in overridesByRole.Values)
            {
                DestroyObject(replacement);
            }
            overridesByRole.Clear();
            activeFashionResourcePath = null;
            foreach (var renderers in baseRenderersByRole.Values)
            {
                SetRenderersEnabled(renderers, true);
            }
        }

        private void IndexBaseRenderers()
        {
            baseRenderersByRole.Clear();
            foreach (var group in activeVisual.GetComponentsInChildren<Renderer>(true)
                         .GroupBy(RendererRole, StringComparer.Ordinal))
            {
                baseRenderersByRole.Add(group.Key, group.ToArray());
            }
        }

        private void IndexBaseBindposes()
        {
            baseBindposesByBone.Clear();
            foreach (var renderer in activeVisual
                         .GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                // Unity returns a copy from each array getter. Capture once;
                // fetching these inside the bone loop made indexing quadratic.
                var bones = renderer.bones;
                var bindposes = mesh.bindposes;
                if (bindposes.Length != bones.Length)
                {
                    continue;
                }
                for (var index = 0; index < bones.Length; index++)
                {
                    var bone = bones[index];
                    if (bone == null || baseBindposesByBone.ContainsKey(bone.name))
                    {
                        continue;
                    }
                    baseBindposesByBone.Add(
                        bone.name,
                        new BaseBindposeReference
                        {
                            Bindpose = bindposes[index],
                            RendererTransform = renderer.transform,
                        });
                }
            }
            if (baseBindposesByBone.Count != baseBones.Count)
            {
                throw new InvalidOperationException(
                    "Persistent character skeleton bindpose coverage is incomplete: " +
                    $"bones={baseBones.Count}, bindposes={baseBindposesByBone.Count}.");
            }
        }

        private void ClearOverrides()
        {
            ResetFashionSlots();
            baseRenderersByRole.Clear();
            baseBindposesByBone.Clear();
        }

        private static Dictionary<string, Transform> BuildBoneMap(GameObject root)
        {
            var result = new Dictionary<string, Transform>(StringComparer.Ordinal);
            foreach (var transformValue in root.GetComponentsInChildren<Transform>(true))
            {
                if (!transformValue.name.StartsWith("bone_", StringComparison.Ordinal))
                {
                    continue;
                }
                if (!result.TryAdd(transformValue.name, transformValue))
                {
                    throw new InvalidOperationException(
                        $"Character skeleton contains duplicate bone {transformValue.name}.");
                }
            }
            return result;
        }

        private static string RendererRole(Renderer renderer)
        {
            var name = renderer.name;
            var separator = name.IndexOf("::", StringComparison.Ordinal);
            return separator <= 0 ? name : name.Substring(0, separator);
        }

        private static void SetRenderersEnabled(IEnumerable<Renderer> renderers, bool enabled)
        {
            if (renderers == null)
            {
                return;
            }
            foreach (var renderer in renderers)
            {
                if (renderer != null)
                {
                    renderer.enabled = enabled;
                }
            }
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value == null)
            {
                return;
            }
            // Unity does not invoke OnDestroy for a never-activated preview.
            // Explicit ownership release is also required for rejected loads.
            if (value is GameObject root)
                foreach (var owner in root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true)) owner.Release();
            if (Application.isPlaying)
            {
                if (value is GameObject gameObject)
                {
                    gameObject.SetActive(false);
                    foreach (var skinned in
                             gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (skinned.sharedMesh != null &&
                            skinned.sharedMesh.name.StartsWith(
                                RebasedMeshPrefix,
                                StringComparison.Ordinal))
                        {
                            Destroy(skinned.sharedMesh);
                        }
                    }
                }
                Destroy(value);
            }
            else
            {
                if (value is GameObject gameObject)
                {
                    foreach (var skinned in
                             gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (skinned.sharedMesh != null &&
                            skinned.sharedMesh.name.StartsWith(
                                RebasedMeshPrefix,
                                StringComparison.Ordinal))
                        {
                            DestroyImmediate(skinned.sharedMesh);
                        }
                    }
                }
                DestroyImmediate(value);
            }
        }
    }
}
