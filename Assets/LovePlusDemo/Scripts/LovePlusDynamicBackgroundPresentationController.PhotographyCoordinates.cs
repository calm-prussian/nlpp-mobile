using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDynamicBackgroundPresentationController
    {
        private bool nativePhotographyCoordinates;
        public bool UsesNativePhotographyCoordinates => nativePhotographyCoordinates;

        public void BeginNativePhotographyCoordinates()
        {
            if (nativePhotographyCoordinates || CurrentScene == null || !IsReady) return;
            SetNativePhotographyCoordinates(true);
        }

        public void EndNativePhotographyCoordinates()
        {
            if (!nativePhotographyCoordinates) return;
            SetNativePhotographyCoordinates(false);
        }

        private void SetNativePhotographyCoordinates(bool enabled)
        {
            var before = presentationRoot.localToWorldMatrix;
            nativePhotographyCoordinates = enabled;
            // Both room and actor GLBs preserve native xyz before glTFast's X
            // reflection. The ordinary walking-background half turn is a host
            // adaptation; Task88 uses the same native basis for all three owners.
            AlignWithOriginalCoordinateSpace();
            roomAuxiliary?.RebaseCoordinateSpace(presentationRoot.localToWorldMatrix * before.inverse);
        }
    }
}
