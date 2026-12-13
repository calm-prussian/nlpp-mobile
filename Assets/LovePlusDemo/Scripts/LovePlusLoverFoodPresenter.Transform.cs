using System;
using System.Collections.Generic;
using UnityEngine;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusLoverFoodPresenter
    {
        private Func<GameObject> foodsetActor;
        private Transform foodsetRoot;
        private GameObject foodsetAttachment;
        private LovePlusFoodBoneAttachment foodsetFollower;
        private uint attachedBone;
        public void BindCharacter(Func<GameObject> actor) { foodsetActor = actor; }

        private void CreateFoodsetRoot()
        {
            foodsetRoot = new GameObject("Original foodset root").transform;
            foodsetRoot.SetParent(parent, false);
        }

        private void ApplyFoodTransforms()
        {
            if (owner == null || foodsetRoot == null) return;
            foodsetRoot.gameObject.SetActive(owner.FoodsetVisible);
            if (owner.FoodsetLinked)
            {
                if (foodsetFollower == null || attachedBone != owner.FoodsetBone)
                {
                    if (foodsetActor == null) throw new InvalidOperationException("Foodset bone attachment requires the current character.");
                    if (foodsetAttachment == null)
                    {
                        foodsetAttachment = new GameObject("Original foodset bone", typeof(LovePlusFoodBoneAttachment));
                        foodsetAttachment.transform.SetParent(parent, false);
                        foodsetFollower = foodsetAttachment.GetComponent<LovePlusFoodBoneAttachment>();
                    }
                    attachedBone = owner.FoodsetBone;
                    foodsetFollower.Bind(foodsetRoot, foodsetActor, attachedBone);
                }
                foodsetFollower.enabled = true;
                foodsetFollower.Sample();
            }
            else if (foodsetFollower != null)
            {
                //698 only clears the link byte: the last copied world matrix
                //remains until another owner updates it. Keep that sampled parent.
                foodsetFollower.enabled = false;
            }
            ApplyTransform(foodsetRoot, owner.FoodsetPosition, owner.FoodsetRotation, new[] { 1f, 1f, 1f });
            ApplyDishTransforms();
            RefreshLunchBoxFraming();
        }

        private static void ApplyTransform(Transform target, IReadOnlyList<float> position,
            IReadOnlyList<float> rotation, IReadOnlyList<float> scale)
        {
            target.localPosition = new Vector3(-position[0], position[1], position[2]) * .01f;
            target.localRotation = Quaternion.AngleAxis(-rotation[2] * Mathf.Rad2Deg, Vector3.forward) *
                Quaternion.AngleAxis(-rotation[1] * Mathf.Rad2Deg, Vector3.up) *
                Quaternion.AngleAxis(rotation[0] * Mathf.Rad2Deg, Vector3.right);
            target.localScale = new Vector3(scale[0], scale[1], scale[2]);
        }

        private void ClearFoodsetRoot()
        {
            if (foodsetFollower != null) foodsetFollower.enabled = false;
            if (foodsetRoot != null) DestroyFoodObject(foodsetRoot.gameObject);
            if (foodsetAttachment != null) DestroyFoodObject(foodsetAttachment);
            foodsetRoot = null; foodsetAttachment = null; foodsetFollower = null;
        }
        private static void DestroyFoodObject(GameObject value)
        {
            value.SetActive(false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
