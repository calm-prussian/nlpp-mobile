from pathlib import Path
import unittest


REPO_ROOT = Path(__file__).resolve().parents[1]


class Stage5DokodemoMeishiPerfTests(unittest.TestCase):
    def test_known_issues_documents_remain_byte_identical(self) -> None:
        docs_copy = (REPO_ROOT / "docs" / "known-issues.txt").read_text(encoding="utf-8")
        res_copy = (
            REPO_ROOT / "Assets" / "LovePlusDemo" / "Resources" / "LovePlusKnownIssues.txt"
        ).read_text(encoding="utf-8")
        self.assertEqual(
            docs_copy,
            res_copy,
            "docs/known-issues.txt and Assets/LovePlusDemo/Resources/LovePlusKnownIssues.txt must stay identical.",
        )
        self.assertIn("どこでもデート", docs_copy)
        self.assertIn("名片制作", docs_copy)

    def test_overview_doc_reflects_builtin_pipeline_and_all_three_native_plugins(self) -> None:
        overview = (REPO_ROOT / "docs" / "architecture" / "overview.md").read_text(encoding="utf-8")
        self.assertIn("Built-in Render Pipeline", overview)
        self.assertNotIn("Universal Render Pipeline (URP", overview)
        self.assertIn("libloveplus_vorbis", overview)
        self.assertIn("libloveplus_asr", overview)
        self.assertIn("libloveplus_anim", overview)
        self.assertIn("LovePlusDokodemoDateUi.cs", overview)
        self.assertIn("LovePlusMeishiUi.cs", overview)

    def test_stage5_shader_and_scripts_have_paired_meta_files(self) -> None:
        expected = [
            "Assets/LovePlusDemo/Resources/DokodemoForegroundMask.shader",
            "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusDokodemoDateStore.cs",
            "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusDokodemoDatePlaySession.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusBackgroundPresentationController.DokodemoMask.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusDokodemoDateUi.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.DokodemoDate.cs",
            "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusMeishiCatalog.cs",
            "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusMeishiStore.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusMeishiUi.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.Meishi.cs",
            "Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLplusHomeSession.LidWake.cs",
            "Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LidSleepWake.cs",
            "Assets/LovePlusDemo/Editor/LovePlusStage5ParitySmokeTest.cs",
        ]
        for rel in expected:
            path = REPO_ROOT / rel
            meta = REPO_ROOT / (rel + ".meta")
            self.assertTrue(path.is_file(), f"Missing Stage 5 file: {rel}")
            self.assertTrue(meta.is_file(), f"Missing Stage 5 .meta file: {rel}.meta")

    def test_asr_native_source_uses_single_encode_short_command_ctx(self) -> None:
        asr_cpp = (REPO_ROOT / "runtime" / "asr" / "loveplus_asr.cpp").read_text(encoding="utf-8")
        self.assertIn("kMinShortCommandAudioCtx = 384", asr_cpp)
        self.assertIn("lp_asr_transcribe_bilingual(", asr_cpp)
        self.assertIn("compute_short_audio_ctx(", asr_cpp)


if __name__ == "__main__":
    unittest.main()
