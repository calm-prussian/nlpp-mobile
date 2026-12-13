using UnityEngine;

namespace LovePlus.Models
{
    /// <summary>
    /// Marks a display adapter, not an original model or animated bone.
    /// Its layout scale sizes the rendered character but is not SHBIN input.
    /// Original bone/model scales below this boundary remain untouched.
    /// </summary>
    public sealed class LovePlusNativePresentationSpace : MonoBehaviour
    {
        public Matrix4x4 LightingWorld(Transform target)
        {
            if (target != transform && !target.IsChildOf(transform)) return target.localToWorldMatrix;
            return Compose(target);
        }

        private Matrix4x4 Compose(Transform node)
        {
            // Compose without the adapter scale in the first place. Multiplying
            // its inverse after skinning loses exact +/-1 normals: SHBIN has an
            // exact negative-pole branch, so even rounding here changes output.
            var local = Matrix4x4.TRS(node.localPosition, node.localRotation,
                node == transform ? Vector3.one : node.localScale);
            if (node == transform)
                return node.parent == null ? local : node.parent.localToWorldMatrix * local;
            return Compose(node.parent) * local;
        }
    }
}
