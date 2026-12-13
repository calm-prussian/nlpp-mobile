using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusLoverFoodPresenter
    {
        private sealed class DishRoot
        {
            public Transform Transform;
            public GameObject Attachment;
            public LovePlusFoodBoneAttachment Follower;
            public int Bone = -1;
        }
        private readonly Dictionary<LovePlusLoverFoodManagerData.Dish, DishRoot> dishRoots =
            new Dictionary<LovePlusLoverFoodManagerData.Dish, DishRoot>();

        private Transform GetDishRoot(LovePlusLoverFoodManagerData.Dish dish)
        {
            if (!dishRoots.TryGetValue(dish, out var root))
            {
                root = new DishRoot { Transform = new GameObject("Original dish TRS").transform };
                root.Transform.SetParent(foodsetRoot, false);
                dishRoots.Add(dish, root);
            }
            return root.Transform;
        }

        private void ApplyDishTransforms()
        {
            foreach (var entry in dishRoots)
            {
                var dish = entry.Key; var root = entry.Value;
                if (dish.ParentBone >= 0)
                {
                    if (foodsetActor == null) throw new InvalidOperationException("Dish attachment requires the current character.");
                    if (root.Follower == null)
                    {
                        root.Attachment = new GameObject("Original dish bone", typeof(LovePlusFoodBoneAttachment));
                        root.Attachment.transform.SetParent(foodsetRoot, false);
                        root.Follower = root.Attachment.GetComponent<LovePlusFoodBoneAttachment>();
                    }
                    if (root.Bone != dish.ParentBone)
                    {
                        root.Follower.Bind(root.Transform, foodsetActor, unchecked((uint)dish.ParentBone));
                        root.Bone = dish.ParentBone;
                    }
                    root.Follower.enabled = true;
                    root.Follower.Sample();
                }
                else if (root.Follower != null)
                {
                    //26593c negative selector restores6ad044(mode1): local TRS
                    //again follows its original foodset parent, not frozen bone world.
                    root.Follower.enabled = false;
                    root.Transform.SetParent(foodsetRoot, false);
                    DestroyFoodObject(root.Attachment);
                    root.Attachment = null; root.Follower = null; root.Bone = -1;
                }
                ApplyTransform(root.Transform, dish.Position, dish.Rotation, dish.Scale);
            }
        }

        private void ClearDishRoots()
        {
            foreach (var root in dishRoots.Values)
            {
                if (root.Follower != null) root.Follower.enabled = false;
                if (root.Transform != null) DestroyFoodObject(root.Transform.gameObject);
                if (root.Attachment != null) DestroyFoodObject(root.Attachment);
            }
            dishRoots.Clear();
        }
    }
}
