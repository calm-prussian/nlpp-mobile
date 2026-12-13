using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusEventGalleryReplaySmokeTest
    {
        private static bool capsuleDirectoryMatrix;
        private static int capsuleDirectoryEnd;
        private static List<string> capsuleDirectoryChoices;
        private static List<int> capsuleDirectoryPath;
        private static Queue<int[]> capsuleDirectoryPending;
        private static HashSet<string> capsuleDirectoryEdges;
        private static int[] capsuleDirectoryPlan;
        private static string capsuleDirectoryId;
        private static int capsuleDirectoryBranch, capsuleDirectoryRow, capsuleDirectoryFrame;

        private static void ConfigureCapsuleDirectoryMatrix()
        {
            capsuleDirectoryMatrix = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_DIRECTORY_MATRIX") == "1";
            capsuleDirectoryChoices = null; capsuleDirectoryPath = null; capsuleDirectoryId = null; capsuleDirectoryBranch = 0;
            if (!capsuleDirectoryMatrix) return;
            if (capsulePartialProgress || capsuleUnusedHistory || capsuleOtherProfile)
                throw new ArgumentException("Directory matrix uses its own explicit history fixture, independently of compatibility groups.");
            var start = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_DIRECTORY_START") ?? "0");
            var count = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_DIRECTORY_COUNT") ?? "24");
            if (start < 0 || count < 1 || start + count > 24) throw new ArgumentOutOfRangeException();
            capsuleCase = start; capsuleDirectoryEnd = start + count;
        }

        private static LovePlusCapsuleGalleryCatalog.Entry PrepareCapsuleDirectoryEntry(LovePlusCapsuleGalleryCatalog catalog,
            LovePlusJsonSaveStore store)
        {
            var rows = catalog.VisibleMetadata(capsuleGirl);
            NeedCapsule(rows.Count == 24, "original per-girl visible metadata count");
            var entry = rows[capsuleCase];
            var history = store.LoadCapsuleHistory();
            NeedCapsule(history.TryReadAppearance(capsuleGirl, 0, out var look) &&
                history.TryReadClock(capsuleGirl, 0, out _), "real Home source entry0 is available");
            history.TryReadClock(capsuleGirl, 0, out var clock);
            //Explicit per-entry playback fixture. It copies an actual Home
            //descriptor/clock and grants the selected original history ID;
            //neither this nor an END proves natural acquisition of that entry.
            if (entry.Index != 0)
            {
                NeedCapsule(history.TryWriteAppearance(capsuleGirl, entry.Index, look) &&
                    history.TryWriteClock(capsuleGirl, entry.Index, clock), "per-entry fixture remains a valid original record");
                store.SaveCapsuleHistory(history);
                var progress = store.LoadCapsuleProgress(catalog);
                progress.ObserveHistoryWrite(entry.UnlockHistoryId); store.SaveCapsuleProgress(catalog, progress.Capture());
            }
            if (capsuleDirectoryId != entry.Id)
            {
                capsuleDirectoryId = entry.Id; capsuleDirectoryBranch = 0;
                capsuleDirectoryPending = new Queue<int[]>(); capsuleDirectoryEdges = new HashSet<string>();
                capsuleDirectoryPlan = Array.Empty<int>();
            }
            capsuleDirectoryChoices = new List<string>(); capsuleDirectoryPath = new List<int>();
            if (entry.Girl == 1 && entry.Index == 11)
                store.SaveCapsuleBandSettings(new LovePlusSharedBandSettingsSnapshot { band = 3 });
            Debug.Log("LOVEPLUS_CAPSULE_DIRECTORY_BEGIN: " + entry.Id);
            return entry;
        }

        private static void BeginCapsuleDirectorySelection(LovePlusEventGalleryUi ui, int index)
        {
            capsuleDirectoryRow = index; capsuleDirectoryFrame = Time.frameCount;
            stage = 6;
        }

        private static void ContinueCapsuleDirectorySelection()
        {
            //The real UI/GraphicRaycaster must have received its frame before
            //we assess hit eligibility; do not invoke a newly created row in
            //the same EditorApplication update that opened the page.
            if (Time.frameCount <= capsuleDirectoryFrame) return;
            var ui = Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
            ScrollCapsuleDirectoryRow(ui, capsuleDirectoryRow);
            ConfirmCapsuleCaseSelection(ui, capsuleDirectoryRow);
        }

        private static void ScrollCapsuleDirectoryRow(LovePlusEventGalleryUi ui, int index)
        {
            var scroll = Get<ScrollRect>(ui, "scroll");
            Canvas.ForceUpdateCanvases(); scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1 - (float)index / Math.Max(1, ui.DisplayedCapsuleEntries.Count - 1);
            Canvas.ForceUpdateCanvases();
            var row = ui.GetComponentsInChildren<Transform>().Single(node => node.name == "Gallery Entry " + index)
                .GetComponentInChildren<Button>();
            var rect = (RectTransform)row.transform;
            var center = rect.TransformPoint(rect.rect.center);
            NeedCapsule(scroll.viewport.rect.Contains(scroll.viewport.InverseTransformPoint(center)), "selected original row is physically visible after real ScrollRect movement");
            var canvas = Get<Canvas>(host, "canvas");
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var pointer = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(camera, center) };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != row)
            {
                File.WriteAllText(Path.Combine(output, "directory-pointer-failure.json"), JsonConvert.SerializeObject(new
                { index, pointer.position, frame = Time.frameCount, hits = hits.Select(h => h.gameObject.name).ToArray() }, Formatting.Indented));
                CaptureCapsule("pointer-failure");
            }
            NeedCapsule(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == row,
                "actual original row receives the pointer through the list viewport");
        }

        private static void ChooseCapsuleDirectoryBranch()
        {
            const string prefix = "Scenario Choice ";
            var choices = Get<Canvas>(host, "canvas").GetComponentsInChildren<Button>()
                .Where(b => b.name.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(b.name.Substring(prefix.Length), out _) &&
                    b.IsActive() && b.IsInteractable()).OrderBy(b => int.Parse(b.name.Substring(prefix.Length))).ToArray();
            NeedCapsule(choices.Length > 0, "actual original choice buttons exist");
            var ordinal = capsuleDirectoryPath.Count;
            var selected = ordinal < capsuleDirectoryPlan.Length ? capsuleDirectoryPlan[ordinal] : 0;
            NeedCapsule(selected >= 0 && selected < choices.Length, "queued choice path is valid for this actual VM branch");
            for (var option = 0; option < choices.Length; option++)
            {
                var path = capsuleDirectoryPath.Concat(new[] { option }).ToArray();
                if (capsuleDirectoryEdges.Add(string.Join(",", path)) && option != selected)
                    capsuleDirectoryPending.Enqueue(path);
            }
            capsuleDirectoryChoices.Add($"{ordinal}: {choices.Length} options, chose {selected + 1}");
            capsuleDirectoryPath.Add(selected);
            CaptureCapsule("choice-" + ordinal);
            choices[selected].onClick.Invoke();
        }

        private static bool NextCapsuleDirectoryBranch()
        {
            if (capsuleDirectoryPending.Count == 0) return false;
            capsuleDirectoryPlan = capsuleDirectoryPending.Dequeue(); capsuleDirectoryBranch++;
            return true;
        }

        private static void WriteCapsuleDirectoryProgress()
        {
            File.WriteAllText(Path.Combine(output, "directory-progress.json"), JsonConvert.SerializeObject(Results, Formatting.Indented));
            Debug.Log("LOVEPLUS_CAPSULE_DIRECTORY_END: " + capsuleEntry.Id + ", lines=" + capsuleVisibleLines);
        }
    }
}
