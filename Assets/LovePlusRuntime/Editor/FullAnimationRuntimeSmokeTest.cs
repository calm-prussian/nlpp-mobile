using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.EditorTests
{
    public static class FullAnimationRuntimeSmokeTest
    {
        [MenuItem("LovePlus/Tests/Run Full Animation Runtime Smoke Test")]
        public static void Run()
        {
            var root = Directory.GetParent(Application.dataPath).FullName;
            var packPath = Path.Combine(
                root, "resource/animations/runtime/loveplus_animations.lpap");
            var index = LovePlusAnimationPackLibrary.ReadIndex(packPath, out var count);
            Require(count == 2227 && index.entries.Length == 2227, "full pack inventory");
            Require(index.entries.Count(value => value.status == "valid") == 2214, "valid inventory");
            Require(index.entries.Count(value => value.status == "empty_placeholder") == 13, "placeholder inventory");

            var motEntry = index.entries.First(value =>
                value.format == "MOT" && value.character == "shared" &&
                value.layer == "body" && value.status == "valid" && value.track_count > 20);
            var motBytes = Read(packPath, motEntry.offset, motEntry.size);
            var mot = LovePlusMotClip.Parse(motBytes);
            Require(mot.TrackCount == motEntry.track_count, "MOT track count");
            Require(mot.DurationFrames == motEntry.duration_frames, "MOT duration");

            var manmEntry = index.entries.First(value => value.format == "MANM");
            var manm = LovePlusManmClip.Parse(Read(packPath, manmEntry.offset, manmEntry.size));
            Require(manm.TrackCount == manmEntry.track_count, "MANM track count");
            Require(manm.DurationFrames == manmEntry.duration_frames, "MANM duration");

            var skeletonPath = Path.Combine(
                root, "resource/models/source_packages/Package_00236/m_face.bone");
            var skeleton = LovePlusBoneSkeleton.Read(skeletonPath);
            var bundle = index.character_bundles["manaka"];
            Require(skeleton.Bones.Length == 254, "character BONE count");
            Require(bundle.reference_bone_ids.SequenceEqual(
                skeleton.Bones.Select(value => value.Id)), "pack BONE slot map");

            var target = new GameObject("Full Animation Runtime Smoke Target");
            try
            {
                foreach (var bone in skeleton.Bones)
                {
                    var transform = new GameObject("bone_" + bone.Slot).transform;
                    transform.SetParent(target.transform, false);
                    transform.localPosition = bone.Translation * 0.01f;
                    transform.localScale = bone.Scale;
                }
                using (var player = LovePlusAnimationRuntimePlayer.Create(motEntry, motBytes))
                {
                    player.Bind(target, bundle.reference_bone_ids, bundle.bone_id_aliases, skeleton);
                    Require(player.MappedTrackCount > 20, "mapped character tracks");
                    var first = Snapshot(target);
                    player.SeekNormalized(0.5f);
                    var second = Snapshot(target);
                    Require(first != second, "sampled pose changes across the timeline");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }

            Debug.Log(
                $"LOVEPLUS_FULL_ANIMATION_RUNTIME_ALL_OK: entries={count}, " +
                $"valid=2214, placeholders=13, mot={motEntry.id}, manm={manmEntry.id}");
        }

        private static byte[] Read(string path, long offset, int size)
        {
            var bytes = new byte[size];
            using (var stream = File.OpenRead(path))
            {
                stream.Seek(offset, SeekOrigin.Begin);
                var cursor = 0;
                while (cursor < bytes.Length)
                {
                    var read = stream.Read(bytes, cursor, bytes.Length - cursor);
                    if (read <= 0) throw new EndOfStreamException();
                    cursor += read;
                }
            }
            return bytes;
        }

        private static string Snapshot(GameObject target) =>
            string.Join("|", target.GetComponentsInChildren<Transform>()
                .Take(80)
                .Select(value =>
                    value.localPosition.ToString("F4") +
                    value.localRotation.ToString("F4") +
                    value.localScale.ToString("F4")));

        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("Failed: " + label);
        }
    }
}
