using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDataManagementIconSmokeTest
    {
        public static void RunFromCommandLine()
        {
            GameObject root = null;
            var exit = 0;
            try
            {
                LovePlusDataManagementArtPreprocessor.Check();
                root = new GameObject("DataDelete Icon Test", typeof(RectTransform));
                root.SetActive(false);
                var icon = root.AddComponent<LovePlusDataManagementIcon>();
                void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
                foreach (var kind in new[] { LovePlusDataManagementIcon.Kind.GameDelete, LovePlusDataManagementIcon.Kind.GalleryDelete })
                {
                    icon.Configure(kind, false);
                    Need(icon.NativeAnimationReady && icon.NativeAct == "01" && icon.NativeTextureIndex == 0,
                        "Enabled DataDelete icon did not bind original looping act: " + kind);
                    Need(icon.mainTexture.width == 512 && icon.mainTexture.height == 384,
                        "DataDelete artwork lost original64x48 aspect or8x import resolution.");
                    icon.AdvanceAnimation(24f / 60);
                    Need(icon.NativeTextureIndex == 0, "DataDelete pose switched before original frame25.");
                    icon.AdvanceAnimation(1.01f / 60);
                    Need(icon.NativeTextureIndex == 1, "DataDelete pose did not switch at original frame25.");
                    icon.AdvanceAnimation(25f / 60);
                    Need(icon.NativeTextureIndex == 0 && icon.NativeFrame < .1f, "DataDelete original50-frame clock did not loop.");
                    icon.Configure(kind, true);
                    Need(icon.NativeAnimationReady && icon.NativeAct == "02", "Disabled DataDelete act missing.");
                    if (kind == LovePlusDataManagementIcon.Kind.GameDelete)
                        Need(Mathf.Abs(icon.NativeOpacity - 130f / 255) < .001f, "Game-delete disabled alpha differs from original130.");
                    else
                    {
                        icon.AdvanceAnimation(11f / 60);
                        Need(icon.NativeTextureIndex == 1 && icon.NativeOpacity == 1, "Gallery disabled act lost its authored second pose.");
                        icon.AdvanceAnimation(29f / 60);
                        Need(icon.NativeTextureIndex == 0 && Mathf.Abs(icon.NativeOpacity - 130f / 255) < .001f,
                            "Gallery disabled act lost the frame35 texture / frame39 opacity step.");
                    }
                }
                icon.Configure(LovePlusDataManagementIcon.Kind.Saved, false);
                Need(!icon.NativeAnimationReady, "Slot status symbol inherited the delete animation.");
                Debug.Log("LOVEPLUS_DATA_DELETE_ICON_SMOKE_PASS: exact two-pose clocks, native disabled variants, original canvas and imported artwork");
            }
            catch (Exception error) { exit = 1; Debug.LogException(error); }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                EditorApplication.Exit(exit);
            }
        }
    }
}
