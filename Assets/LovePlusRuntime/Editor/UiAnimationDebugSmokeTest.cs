using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class UiAnimationDebugSmokeTest
    {
        [MenuItem("LovePlus/Verify Complete UI Animation Debugger")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Complete UI Animation Debugger passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_UI_ANIMATION_DEBUGGER_ALL_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(
                repository, "build", "LovePlusContentDebugScriptAll", "v1");
            var scan = LovePlusExternalContentScanner.ScanFast(contentRoot);
            Require(scan.Status == LovePlusContentScanStatus.Available, "complete content scan");
            var package = scan.FindPackage(LovePlusUiAnimationLibrary.PackageId);
            Require(package != null && package.Files.Count == 2, "packed UI package files");
            Require(LovePlusUiAnimationLibrary.TryCreate(scan, out var library, out var error),
                "complete UI library: " + error);
            Require(library.Samples.Count == 7914, "all 7,914 animations");
            Require(library.Catalog.layout_count == 2858 &&
                    library.Catalog.texture_count == 31336,
                "all layout and texture counts");
            Require(new HashSet<string>(library.Samples.SelectMany(value => value.tags))
                    .SetEquals(new[] { "CLPA", "CLVC", "CLVI", "CLTP", "CLTS", "CLMC" }),
                "all discovered tags");
            Require(library.Samples.Count(value => value.unsupported_tags.Length > 0) == 359,
                "unsupported animations remain catalogued");

            VerifyAsset(library, "Pts_C_Title_Bg05_Tag_Act00", "C_com_bg_00_02.png");
            VerifyAsset(library, "Pts_Opt_Gyr_Btn_ON_Tag_02", "Opt_Gyro_Btn_A_A.png");
            VerifyAsset(library, "Pts_Txt_Box08", "De_TextBox_c.png");

            var hermite = new LovePlusBclanChannel
            {
                curve_name = "Hermite",
                keyframes = new[]
                {
                    new LovePlusBclanKeyframe { frame = 0f, value = 0f, slope = 0f },
                    new LovePlusBclanKeyframe { frame = 10f, value = 10f, slope = 0f }
                }
            };
            Require(Near(LovePlusUiAnimationEvaluator.Evaluate(hermite, 5f), 5f),
                "Hermite interpolation");
            var step = new LovePlusBclanChannel
            {
                curve_name = "Step",
                keyframes = new[]
                {
                    new LovePlusBclanKeyframe { frame = 0f, value = 3f },
                    new LovePlusBclanKeyframe { frame = 4f, value = 8f }
                }
            };
            Require(Near(LovePlusUiAnimationEvaluator.Evaluate(step, 3.9f), 3f) &&
                    Near(LovePlusUiAnimationEvaluator.Evaluate(step, 4f), 8f),
                "Step interpolation");

            var clock = new LovePlusUiAnimationClock(16, false);
            clock.Play();
            clock.Advance(1f);
            Require(!clock.Playing && Near(clock.Frame, 15f), "one-shot clock boundary");
            clock.Loop = true;
            clock.Restart();
            clock.Advance(0.5f);
            Require(clock.Playing && Near(clock.Frame, 14f), "loop clock boundary");
            clock.Step(-100);
            Require(!clock.Playing && Near(clock.Frame, 0f), "frame step clamp");
        }

        private static void VerifyAsset(
            LovePlusUiAnimationLibrary library,
            string animationName,
            string textureName)
        {
            var sample = library.Samples.Single(value => value.display_name == animationName);
            Require(library.TryLoad(sample.id, out var asset, out var error),
                animationName + " load: " + error);
            Require(asset.Layout.panes.Length == sample.pane_count &&
                    asset.Animation.sections.pai1.entries.Length == sample.entry_count,
                animationName + " layout/animation counts");
            Require(asset.TryReadTexture(textureName, out var png) && png.Length >= 8,
                animationName + " texture bytes");
            Require(png.Take(8).SequenceEqual(
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
                animationName + " PNG header");
        }

        private static bool Near(float left, float right) => Math.Abs(left - right) < 0.001f;

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Complete UI Animation Debugger smoke failed: " + label);
            }
        }
    }
}
