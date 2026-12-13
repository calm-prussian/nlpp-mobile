using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusLoverFoodPresenter
    {
        private sealed class BodyClone
        {
            public GameObject Root;
            public uint MetadataId;
            public int[] LogicalMeshIds;
            public Renderer[] Renderers;
        }
        private readonly Dictionary<LovePlusLoverFoodManagerData.Dish, BodyClone> bodyClones =
            new Dictionary<LovePlusLoverFoodManagerData.Dish, BodyClone>();
        public int BodyCloneCount => bodyClones.Count;

        private void CreateBodyClone(LovePlusLoverFoodManagerData.Dish dish)
        {
            ReleaseBodyClone(dish);
            var snapshot = dish.BodyClone;
            //264d28 returns immediately when dish+2c is absent. Keep the
            //logical clone wrapper without inventing a later render request.
            if (snapshot == null || !snapshot.ParentPresent) return;
            var source = parts.SingleOrDefault(part => ReferenceEquals(part.Dish, dish) && part.Part.IsBody);
            if (source == null) throw new InvalidOperationException("Body clone requires its loaded original body resource.");
            //2655b0 copies immutable model/META/texture resource IDs. The clone's
            //TRS snapshot belongs to the original foodset, outside live dish TRS.
            var root = UnityEngine.Object.Instantiate(source.Model.Container, foodsetRoot, false);
            root.name = "Original dish body clone";
            ApplyTransform(root.transform, snapshot.Position, snapshot.Rotation, snapshot.Scale);
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in renderers) renderer.enabled = true;
            root.SetActive(true);
            bodyClones.Add(dish, new BodyClone { Root = root, MetadataId = source.Part.MetadataId,
                LogicalMeshIds = source.Model.Asset.Entry.logical_mesh_ids ?? Array.Empty<int>(), Renderers = renderers });
        }
        private void ReleaseBodyClone(LovePlusLoverFoodManagerData.Dish dish)
        {
            if (!bodyClones.TryGetValue(dish, out var clone)) return;
            DestroyFoodObject(clone.Root);
            bodyClones.Remove(dish);
        }
        private void ApplyBodyMeshVisibility(LovePlusLoverFoodManagerData.Dish dish, uint token, bool visible)
        {
            var source = parts.SingleOrDefault(part => ReferenceEquals(part.Dish, dish) && part.Part.IsBody);
            bodyClones.TryGetValue(dish, out var clone);
            //265574 tests the original body+c and clone+10 independently.
            //A released source renderer must not suppress an extant clone.
            if (source != null && source.Part.MetadataId != 0)
            {
                var groups = LovePlusFoodPresentationResources.Get(source.Part.MetadataId).MeshGroups;
                if (groups == null) throw new InvalidDataException("Body visibility requires original META groups.");
                if (groups.TryGetValue(token, out var meshes))
                    foreach (var mesh in meshes)
                        if (source.Model.SetLogicalMeshVisible(mesh, visible) == 0)
                            throw new InvalidDataException("Body META mesh is absent: " + mesh);
            }
            if (clone == null || clone.MetadataId == 0) return;
            var cloneGroups = LovePlusFoodPresentationResources.Get(clone.MetadataId).MeshGroups;
            if (cloneGroups == null) throw new InvalidDataException("Cloned body visibility requires original META groups.");
            if (cloneGroups.TryGetValue(token, out var cloneMeshes))
                foreach (var mesh in cloneMeshes)
                    if (SetCloneMeshVisible(clone, mesh, !visible) == 0)
                        throw new InvalidDataException("Cloned body META mesh is absent: " + mesh);
        }
        private static int SetCloneMeshVisible(BodyClone clone, int mesh, bool visible)
        {
            var ids = clone.LogicalMeshIds;
            var changed = 0;
            foreach (var renderer in clone.Renderers)
            {
                for (var current = renderer.transform; current != null && current != clone.Root.transform; current = current.parent)
                {
                    if (!LovePlusLoadedDebugModel.TryParseSourcePrimitiveIndex(current.name, out var primitive)) continue;
                    if (primitive >= 0 && primitive < ids.Length && ids[primitive] == mesh)
                    { renderer.enabled = visible; changed++; }
                    break;
                }
            }
            return changed;
        }
        private void ClearBodyClones()
        {
            foreach (var clone in bodyClones.Values) DestroyFoodObject(clone.Root);
            bodyClones.Clear();
        }
    }
}
