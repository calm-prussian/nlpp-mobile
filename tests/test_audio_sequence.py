import unittest
from pathlib import Path

from tools.LovePlusAudioSelectorContract import ARCHIVES, read_csid
from tools.LovePlusAudioSequence import (
    NaturalNoteWaitResolution,
    execute_bcseq,
    read_bcsar_sound_bindings,
    read_bcseq,
)


ROOT = Path(__file__).resolve().parents[1]
SOUND = ROOT / "extracted/partition0/romfs/Plus/Sound"
SEQUENCES = ROOT / "resource/audio/sequences"


class AudioSequenceTests(unittest.TestCase):
    def test_shared_mg3_sequence_uses_each_bcsar_entry_offset(self):
        archive = "LP2_CTR_MG3_YieAr"
        expected = ARCHIVES[archive]
        names = read_csid(
            SOUND / f"{archive}.csidbin",
            expected["entry_count"],
            expected["csid_sha256"],
        )
        bindings = read_bcsar_sound_bindings(SOUND / f"{archive}.bcsar")
        self.assertEqual(names[0], "SAR_SE_MG3_001")
        self.assertEqual(names[-1], "SAR_VX_MG3_014")
        self.assertEqual([row.sequence_entry_offset for row in bindings], list(range(0, 216, 9)))
        self.assertEqual({row.file_id for row in bindings}, {0})

        parsed = read_bcseq(
            SEQUENCES
            / archive
            / "BANK_SE_MG3_YIEAR"
            / "SAR_SE_MG3_001.bcseq"
        )
        programs = []
        for binding in bindings:
            execution = execute_bcseq(parsed, binding.sequence_entry_offset)
            programs.append(next(event.values[0] for event in execution.events if event.kind == "program"))
        self.assertEqual(programs, list(range(24)))

    def test_bgm_050_execution_recovers_four_tracks_and_loop_extent(self):
        parsed = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_BGM_LP2_050/BGM_LP2_050.bcseq"
        )
        execution = execute_bcseq(parsed, 3)
        self.assertEqual(execution.ticks_per_quarter_note, 48)
        self.assertEqual(len(execution.tracks), 4)
        self.assertEqual(sum(event.kind == "note" for event in execution.events), 1070)
        loop_extents = {
            (track.loop_start_tick, track.loop_end_tick)
            for track in execution.tracks
            if track.loop_start_tick is not None
        }
        self.assertEqual(loop_extents, {(384, 4032)})
        self.assertEqual(execution.duration_ticks, 4032)

    def test_ctr_tracks_start_with_note_wait_enabled(self):
        parsed = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_SE_SYS_FOOT/SAR_SE_D_FOOT.bcseq"
        )
        execution = execute_bcseq(parsed, 120)
        self.assertEqual(execution.tracks[0].loop_start_tick, 0)
        self.assertEqual(execution.tracks[0].loop_end_tick, 65)
        self.assertEqual(execution.duration_ticks, 65)
        self.assertEqual(
            next(event.values[0] for event in execution.events if event.kind == "program"),
            1,
        )

    def test_control_loop_iterations_preserve_machine_and_resample(self):
        parsed = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_SE_SYS_FOOT/SAR_SE_D_FOOT.bcseq"
        )
        random_values = iter((100, 0, 49, 110, 0, 50))
        execution = execute_bcseq(
            parsed,
            120,
            random_inclusive=lambda _first, _second: next(random_values),
            control_loop_iterations=2,
        )
        notes = [event for event in execution.events if event.kind == "note"]
        self.assertEqual(len(notes), 2)
        self.assertEqual(execution.random_value_count, 6)
        self.assertEqual(execution.tracks[0].loop_start_tick, 0)
        self.assertEqual(execution.tracks[0].loop_end_tick, 131)

    def test_control_loop_continuation_resumes_without_entry_replay(self):
        parsed = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_SE_SYS_FOOT/SAR_SE_D_FOOT.bcseq"
        )
        random_values = iter((100, 0, 49, 110, 0, 50))
        random_inclusive = lambda _first, _second: next(random_values)
        first = execute_bcseq(
            parsed,
            120,
            random_inclusive=random_inclusive,
        )
        resumed = execute_bcseq(
            parsed,
            120,
            random_inclusive=random_inclusive,
            continuation=first.continuation,
        )
        self.assertIsNotNone(first.continuation)
        self.assertEqual(resumed.random_value_count, 3)
        self.assertEqual(
            [(event.tick, event.kind) for event in resumed.events],
            [(65, "volume"), (65, "pitch_bend"), (65, "note")],
        )
        self.assertEqual(resumed.tracks[0].loop_start_tick, 65)
        self.assertEqual(resumed.tracks[0].loop_end_tick, 131)

    def test_ctr_global_variables_persist_between_sequence_players(self):
        parsed = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_SE_SYS_FOOT/SAR_SE_D_FOOT.bcseq"
        )
        global_variables = [-1] * 16
        execute_bcseq(parsed, 20, global_variables=global_variables)
        self.assertEqual(global_variables[0], 0)
        execution = execute_bcseq(
            parsed, 120, global_variables=global_variables
        )
        self.assertEqual(
            next(event.values[0] for event in execution.events if event.kind == "program"),
            0,
        )

    def test_zero_duration_note_wait_uses_natural_sampler_lifetime(self):
        one_shot = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_BG_UMI_00/SAR_BG_UMI_00.bcseq"
        )
        waited = execute_bcseq(
            one_shot,
            1217,
            natural_note_wait=lambda *_: NaturalNoteWaitResolution(
                duration_seconds=1.0,
                loops=False,
            ),
        )
        self.assertGreater(waited.tracks[0].loop_end_tick, 49)

        looping = read_bcseq(
            SEQUENCES / "LP2_CTR/BANK_BG_GIM/SAR_BG_GIM_01.bcseq"
        )
        blocked = execute_bcseq(
            looping,
            556,
            natural_note_wait=lambda *_: NaturalNoteWaitResolution(
                duration_seconds=2.0,
                loops=True,
            ),
        )
        self.assertEqual(
            blocked.tracks[0].terminated_by,
            "looping_note_finish_wait",
        )
        self.assertIsNone(blocked.tracks[0].loop_start_tick)
        self.assertIsNone(blocked.tracks[0].loop_end_tick)


if __name__ == "__main__":
    unittest.main()
