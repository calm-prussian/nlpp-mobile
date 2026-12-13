import unittest
from pathlib import Path

from tools.LovePlusPackageGroupContract import build_document


ROOT = Path(__file__).resolve().parents[1]


class PackageGroupContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.document = build_document(
            ROOT / "resource/scripts/native_commands/presentation_selector_table_v3.json",
            ROOT / "extracted/partition0/romfs/img.bin",
            ROOT / "resource/metadata/extraction/nlpunpacker.log",
        )

    def test_all_phase_groups_match_original_pack_descriptor_order(self):
        self.assertEqual(self.document["motion_package_count"], 1041)
        self.assertEqual(self.document["packages_with_phase_groups"], 1033)
        self.assertEqual(self.document["raw_group_mapping_count"], 1626)
        self.assertTrue(self.document["all_raw_groups_match_primary_descriptor_order"])

    def test_four_phase_body_and_parallel_skirt_indices_are_exact(self):
        package = next(
            row for row in self.document["packages"] if row["package_id"] == 3427
        )
        self.assertEqual(
            [row["primary_asset"] for row in package["raw_group_mappings"]],
            [
                "m_31663_40.mot",
                "m_31663_41.mot",
                "m_31663_42.mot",
                "m_31663_43.mot",
            ],
        )
        self.assertEqual(
            [row["pack_descriptor_index_one_based"] for row in package["raw_group_mappings"]],
            [1, 2, 3, 4],
        )
        self.assertEqual(
            [row["parallel_auxiliary_descriptor_indices_one_based"] for row in package["raw_group_mappings"]],
            [[5], [6], [7], [8]],
        )


if __name__ == "__main__":
    unittest.main()
