"""Exercise cross-worktree coordination and deployment failures without a phone."""
import hashlib
import json
import multiprocessing
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from tools import LovePlusDevPipeline as pipeline
from tools.LovePlusOfflineRelease import build_manifest
from tools.LovePlusResourceSync import CONTENT, PERSISTENT, SELECTION


def hold_build_lock(state, ready, finish):
    with pipeline.exclusive(Path(state), "build", "other-chat"):
        ready.set()
        finish.wait(10)


class FakePhone:
    def __init__(self, root, artifact):
        self.root = root
        self.artifact = artifact
        self.current_code = 43
        self.version = "1.0.31"
        self.operations = []
        self.fail_install = False
        self.path(PERSISTENT + "/LovePlusSaves").mkdir(parents=True)
        self.path(PERSISTENT + "/LovePlusSaves/save02.json").write_text('{"latest": true}')
        self.old_root = CONTENT + "/versions/" + "a" * 64
        self.path(SELECTION).write_text(self.old_root)
        receipt = self.path(self.old_root + "/receipt-all.json")
        receipt.parent.mkdir(parents=True)
        pipeline.write_json(receipt, {"contentId": "a" * 64})

    def path(self, remote):
        return self.root / remote.lstrip("/")

    def shell(self, adb, command):
        self.operations.append(command)
        if command.startswith("dumpsys package"):
            return f"versionCode={self.current_code} minSdk=26\nversionName={self.version}"
        if command.startswith("cat "):
            return self.path(command[4:].strip("'")).read_text()
        if command.startswith("am force-stop"):
            return ""
        if command.startswith("if test -d"):
            directory = self.path(PERSISTENT + "/LovePlusSaves")
            return "\n".join(pipeline.digest(p) + "  ./" + str(p.relative_to(directory))
                             for p in directory.rglob("*") if p.is_file())
        if command.startswith("pm path"):
            return "package:/data/app/base.apk"
        if command.startswith("sha256sum "):
            return pipeline.digest(self.path(command.split()[1])) + "  base.apk"
        if command.startswith("mv "):
            _, source, target = command.split()
            self.path(source).replace(self.path(target))
            return ""
        raise AssertionError(command)

    def run(self, argv, **kwargs):
        # argv = [adb, -s, serial, action, ...]
        action = argv[3]
        self.operations.append(action)
        if action == "wait-for-device":
            return subprocess.CompletedProcess(argv, 0)
        if action == "pull":
            shutil.copytree(self.path(argv[4]), Path(argv[5]))
        elif action == "push":
            target = self.path(argv[5]); target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(argv[4], target)
        elif action == "install":
            if self.fail_install:
                raise subprocess.CalledProcessError(1, argv)
            metadata = pipeline.read_json(self.artifact / "job.json")
            self.current_code = metadata["versionCode"]
            self.version = metadata["version"]
            target = self.path("/data/app/base.apk"); target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(argv[-1], target)
        else:
            raise AssertionError(argv)
        return subprocess.CompletedProcess(argv, 0)

    def activate(self, files, manifest, adb, history, notes):
        root = CONTENT + "/versions/" + manifest["contentId"]
        pipeline.write_json(self.path(root + "/receipt-all.json"), manifest)
        self.path(SELECTION).write_text(root)
        return {"root": root}


class PipelineTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.state = self.root / "state"

    def test_build_cli_defaults_to_release_and_fast_requires_an_explicit_choice(self):
        pipeline.write_json(self.state / "config.json", {"worker": "unused"})
        command = ["build", "--owner", "performance", "--version", "1.0.72",
                   "--content-id", "a" * 64]
        with patch.object(pipeline, "common_state", return_value=self.state), \
                patch.object(pipeline, "build", return_value={}) as build, \
                patch("builtins.print"):
            pipeline.main(command)
            self.assertEqual(build.call_args.args[2].profile, "release")
            pipeline.main(command + ["--profile", "fast"])
            self.assertEqual(build.call_args.args[2].profile, "fast")

    def test_kernel_lock_blocks_other_process_and_releases(self):
        context = multiprocessing.get_context("fork")
        ready, finish = context.Event(), context.Event()
        process = context.Process(target=hold_build_lock, args=(str(self.state), ready, finish))
        process.start()
        self.addCleanup(lambda: process.is_alive() and process.terminate())
        self.assertTrue(ready.wait(5))
        with self.assertRaisesRegex(RuntimeError, "other-chat"):
            with pipeline.exclusive(self.state, "build", "this-chat"):
                self.fail("Lock admitted two builders")
        finish.set(); process.join(5)
        with pipeline.exclusive(self.state, "build", "this-chat"):
            pass

    def test_phone_lease_survives_process_end_and_has_explicit_handoff(self):
        lease = pipeline.claim_phone(self.state, "UI chat", "user is checking")
        with self.assertRaisesRegex(RuntimeError, "reserved"):
            pipeline.claim_phone(self.state, "Web chat", "finished")
        with self.assertRaises(ValueError):
            pipeline.release_phone(self.state, "wrong-token")
        pipeline.release_phone(self.state, lease["token"])
        self.assertEqual(pipeline.claim_phone(self.state, "Web chat", "next")["owner"], "Web chat")

    def test_releasing_phone_during_install_is_blocked(self):
        lease = pipeline.claim_phone(self.state, "UI", "check")
        with pipeline.exclusive(self.state, "device-operation", "install"):
            with self.assertRaises(RuntimeError):
                pipeline.release_phone(self.state, lease["token"])

    def test_version_floor_scans_legacy_artifacts_and_never_reuses_failed_code(self):
        legacy = self.root / "legacy/v43"
        pipeline.write_json(legacy / "apk-build.json", {"versionCode": 43, "version": "1.0.31"})
        config = {"versionFloor": 42, "versionRoots": [str(legacy.parent)]}
        with pipeline.exclusive(self.state, "build", "UI"):
            self.assertEqual(pipeline.allocate_version(self.state, config, "1.0.32"), 44)
            self.assertEqual(pipeline.allocate_version(self.state, config, "1.0.33"), 45)
            with self.assertRaises(ValueError):
                pipeline.allocate_version(self.state, config, "1.0.32")

    def test_shared_state_is_identical_from_two_worktrees(self):
        source = self.root / "source"; source.mkdir()
        pipeline.git(source, "init", "-q")
        pipeline.git(source, "-c", "user.name=Test", "-c", "user.email=test@example.test",
                     "commit", "--allow-empty", "-m", "base")
        worker = self.root / "worker"
        pipeline.git(source, "worktree", "add", "--detach", str(worker), "HEAD")
        self.assertEqual(pipeline.common_state(source), pipeline.common_state(worker))

    def test_clone_resource_writes_cannot_mutate_source(self):
        source = self.root / "source-resource"; source.mkdir()
        (source / "image").write_bytes(b"baseline")
        destination = self.root / "resource-snapshot"
        pipeline.clone_path(source, destination)
        (destination / "image").write_bytes(b"converted")
        self.assertEqual((source / "image").read_bytes(), b"baseline")
        with self.assertRaises(ValueError):
            pipeline.clone_path(source, destination)

    def test_scoped_resource_stage_uses_shared_lock_and_reports_reused_hashes(self):
        source = self.root / 'producer'
        worker = self.root / 'worker'
        for root in (source, worker): (root / 'resource/ui').mkdir(parents=True)
        (source / 'resource/ui/icon.png').write_bytes(b'icon')
        with patch.object(pipeline, 'preflight', return_value=[]):
            first = pipeline.stage_resources(self.state, {'worker': str(worker)}, source, 'UI', paths=['ui'])
            second = pipeline.stage_resources(self.state, {'worker': str(worker)}, source, 'UI', paths=['ui'])
            with pipeline.exclusive(self.state, 'build', 'another builder'):
                with self.assertRaises(RuntimeError):
                    pipeline.stage_resources(self.state, {'worker': str(worker)}, source, 'UI', paths=['ui'])
        self.assertEqual(first['copied'], ['ui/icon.png'])
        self.assertEqual(second['hashedBytes'], 0)
        self.assertEqual(pipeline.read_json(self.state / 'last-resource-stage.json'), second)

    def setup_deploy(self, identity="a" * 64):
        artifact = self.root / "artifact"; artifact.mkdir()
        apk = artifact / "LovePlus.apk"; apk.write_bytes(b"signed-test-apk")
        pipeline.write_json(artifact / "job.json", {
            "status": "ready", "version": "1.0.32", "versionCode": 44,
            "apk": {"sha256": pipeline.digest(apk)},
            "resources": {"contentId": identity, "manifest": None},
        })
        phone = FakePhone(self.root / "phone", artifact)
        lease = pipeline.claim_phone(self.state, "UI", "install for user")
        return artifact, phone, lease

    def invoke_deploy(self, artifact, phone, lease):
        with patch.object(pipeline, "device_shell", side_effect=phone.shell), \
                patch.object(pipeline.subprocess, "run", side_effect=phone.run):
            return pipeline.deploy(self.state, {"adb": "fake-adb"}, artifact, lease["token"], "serial")

    def test_install_preserves_latest_saves_and_holds_phone_for_user(self):
        artifact, phone, lease = self.setup_deploy()
        before = phone.path(PERSISTENT + "/LovePlusSaves/save02.json").read_bytes()
        result = self.invoke_deploy(artifact, phone, lease)
        self.assertEqual(result["status"], "installed")
        self.assertEqual(result["savesPreserved"], 1)
        self.assertFalse(result["gameStarted"])
        self.assertEqual(phone.path(PERSISTENT + "/LovePlusSaves/save02.json").read_bytes(), before)
        self.assertTrue(any(p.name == "save02.json" for p in (self.state / "deployments").rglob("*")))
        self.assertEqual(pipeline.require_lease(self.state, lease["token"])["phase"], "user-testing")
        with self.assertRaises(RuntimeError):
            pipeline.claim_phone(self.state, "Other", "install next")

    def test_new_install_cannot_reuse_user_testing_lease(self):
        artifact, phone, lease = self.setup_deploy()
        saved = pipeline.require_lease(self.state, lease["token"])
        saved["phase"] = "user-testing"
        pipeline.write_json(self.state / "phone-lease.json", saved)
        with self.assertRaisesRegex(ValueError, "user testing"):
            self.invoke_deploy(artifact, phone, lease)
        self.assertEqual(phone.operations, [])

    def test_content_mismatch_rejects_before_install_or_resource_switch(self):
        artifact, phone, lease = self.setup_deploy("b" * 64)
        with self.assertRaisesRegex(ValueError, "different content ID"):
            self.invoke_deploy(artifact, phone, lease)
        self.assertNotIn("install", phone.operations)
        self.assertFalse(any(x.startswith("am force-stop") for x in phone.operations))
        self.assertEqual(phone.path(SELECTION).read_text(), phone.old_root)

    def test_downgrade_rejected_before_touching_game(self):
        artifact, phone, lease = self.setup_deploy()
        phone.current_code = 45
        with self.assertRaisesRegex(ValueError, "older APK"):
            self.invoke_deploy(artifact, phone, lease)
        self.assertNotIn("install", phone.operations)

    def test_tampered_apk_rejected_without_adb(self):
        artifact, phone, lease = self.setup_deploy()
        (artifact / "LovePlus.apk").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "APK hash"):
            self.invoke_deploy(artifact, phone, lease)
        self.assertEqual(phone.operations, [])

    def test_failed_install_retains_backup_and_restores_only_resource_selection(self):
        artifact, phone, lease = self.setup_deploy()
        payload = artifact / "resources/payload"; payload.parent.mkdir()
        payload.write_bytes(b"resource-v2")
        manifest = build_manifest({"payload": payload}, "1.0.32", "android")
        pipeline.write_json(payload.parent / "manifest.json", manifest)
        job = pipeline.read_json(artifact / "job.json")
        job["resources"] = {"contentId": manifest["contentId"], "manifest": str(payload.parent / "manifest.json")}
        pipeline.write_json(artifact / "job.json", job)
        phone.fail_install = True
        with patch("tools.LovePlusResourceSync.sync_resources", side_effect=phone.activate):
            with self.assertRaises(subprocess.CalledProcessError):
                self.invoke_deploy(artifact, phone, lease)
        self.assertEqual(phone.current_code, 43)
        self.assertEqual(phone.path(SELECTION).read_text(), phone.old_root)
        self.assertEqual(pipeline.require_lease(self.state, lease["token"])["phase"], "needs-attention")
        self.assertEqual(phone.path(PERSISTENT + "/LovePlusSaves/save02.json").read_text(), '{"latest": true}')
        reports = list((self.state / "deployments").glob("*/report.json"))
        self.assertEqual(pipeline.read_json(reports[0])["status"], "failed")

    def test_acceptance_records_only_explicit_user_result(self):
        artifact, phone, lease = self.setup_deploy()
        job = pipeline.read_json(artifact / "job.json")
        job["commit"] = "f" * 40
        pipeline.write_json(artifact / "job.json", job)
        self.invoke_deploy(artifact, phone, lease)
        self.assertFalse((self.state / "accepted.json").exists())
        pipeline.release_phone(self.state, lease["token"], "accepted")
        self.assertEqual(pipeline.read_json(self.state / "accepted.json")["commit"], "f" * 40)

    def test_interrupted_build_keeps_failure_record_and_consumes_version(self):
        worker = self.root / "worker"
        (worker / "Assets").mkdir(parents=True)
        (worker / "Assets/file.cs").write_text("before")
        settings = worker / "ProjectSettings/ProjectSettings.asset"
        settings.parent.mkdir(); settings.write_text("settings")
        config = {"worker": str(worker), "output": str(self.root / "artifacts"),
                  "versionFloor": 43, "versionRoots": []}
        from argparse import Namespace
        args = Namespace(owner="UI", version="1.0.32", profile="fast", content_id="a" * 64,
                         bundles=False, content=None)
        with patch.object(pipeline, "clean_worker"), patch.object(pipeline, "preflight", return_value=[]), \
                patch.object(pipeline, "git", return_value="f" * 40), \
                patch.object(pipeline, "unity_build", side_effect=KeyboardInterrupt):
            with self.assertRaises(KeyboardInterrupt):
                pipeline.build(self.state, config, args)
        failed = pipeline.read_json(self.root / "artifacts/1.0.32-code44/job.json")
        self.assertEqual(failed["status"], "failed")
        self.assertEqual(pipeline.read_json(self.state / "versions.json")["lastCode"], 44)
        with pipeline.exclusive(self.state, "build", "next-chat"):
            pass

    def test_android_build_does_not_start_while_resource_install_holds_device_lock(self):
        from argparse import Namespace
        with pipeline.exclusive(self.state, "device-operation", "resource sync"):
            with patch.object(pipeline, "unity_build") as unity:
                with self.assertRaisesRegex(RuntimeError, "resource sync"):
                    pipeline.build(self.state, {}, Namespace(owner="UI"))
                unity.assert_not_called()
        self.assertFalse((self.state / "versions.json").exists())

    def test_save_hash_command_runs_in_a_real_shell_with_spaced_names(self):
        directory = self.root / "files/LovePlusSaves"
        directory.mkdir(parents=True)
        (directory / "save 02.json").write_bytes(b"latest player data")
        binary = self.root / "bin"; binary.mkdir()
        # A tiny hash executable avoids depending on GNU sha256sum on macOS.
        import os, sys
        executable = binary / "sha256sum"
        executable.write_text("#!" + sys.executable + "\nimport hashlib,sys\nfrom pathlib import Path\n"
                              "for p in sys.argv[1:]: print(hashlib.sha256(Path(p).read_bytes()).hexdigest()+'  '+p)\n")
        executable.chmod(0o755)
        def local_shell(adb, command):
            return subprocess.check_output(["sh", "-c", command], text=True,
                env=dict(os.environ, PATH=str(binary) + os.pathsep + os.environ["PATH"]))
        with patch.object(pipeline, "PERSISTENT", str(directory.parent)), \
                patch.object(pipeline, "device_shell", side_effect=local_shell):
            self.assertEqual(pipeline.save_hashes([]), {"save 02.json": pipeline.digest(directory / "save 02.json")})

    def test_failed_backup_never_installs_and_keeps_attention_lease(self):
        artifact, phone, lease = self.setup_deploy()
        def fail_pull(argv, **kwargs):
            if argv[3] == "pull":
                raise subprocess.CalledProcessError(1, argv)
            return phone.run(argv, **kwargs)
        with patch.object(pipeline, "device_shell", side_effect=phone.shell), \
                patch.object(pipeline.subprocess, "run", side_effect=fail_pull):
            with self.assertRaises(subprocess.CalledProcessError):
                pipeline.deploy(self.state, {"adb": "fake"}, artifact, lease["token"], "serial")
        self.assertNotIn("install", phone.operations)
        self.assertEqual(pipeline.require_lease(self.state, lease["token"])["phase"], "needs-attention")
        self.assertEqual(pipeline.read_json(next((self.state / "deployments").glob("*/report.json")))["status"], "failed")

    def test_reserved_phone_cannot_be_marked_accepted(self):
        lease = pipeline.claim_phone(self.state, "UI", "not installed yet")
        with self.assertRaisesRegex(ValueError, "installed version"):
            pipeline.release_phone(self.state, lease["token"], "accepted")
        self.assertFalse((self.state / "accepted.json").exists())
        self.assertTrue((self.state / "phone-lease.json").exists())

    def test_dead_builder_does_not_leave_a_false_active_kernel_lock(self):
        context = multiprocessing.get_context("fork")
        ready, finish = context.Event(), context.Event()
        process = context.Process(target=hold_build_lock, args=(str(self.state), ready, finish))
        process.start()
        self.addCleanup(lambda: process.is_alive() and process.terminate())
        self.assertTrue(ready.wait(5))
        self.assertTrue(pipeline.lock_status(self.state, "build")["active"])
        process.terminate(); process.join(5)
        self.assertFalse(pipeline.lock_status(self.state, "build")["active"])

    def test_worker_readonly_input_alias_does_not_dirty_git(self):
        worker = self.root / "worker"; worker.mkdir()
        pipeline.git(worker, "init", "-q")
        (worker / ".gitignore").write_text((pipeline.ROOT / ".gitignore").read_text())
        settings = worker / "ProjectSettings/ProjectSettings.asset"
        settings.parent.mkdir(); settings.write_text("settings")
        pipeline.git(worker, "add", ".gitignore", "ProjectSettings/ProjectSettings.asset")
        pipeline.git(worker, "-c", "user.name=Test", "-c", "user.email=test@example.test", "commit", "-qm", "base")
        raw = self.root / "raw-game-data"; raw.mkdir()
        (raw / "code.bin").write_bytes(b"private input")
        (worker / "extracted").symlink_to(raw, target_is_directory=True)
        pipeline.clean_worker(self.state, worker)
        self.assertEqual(pipeline.git(worker, "status", "--porcelain"), "")

    def test_missing_preflight_does_not_start_unity_or_allocate_version(self):
        worker = self.root / "worker"; worker.mkdir()
        config = {"worker": str(worker), "unity": "/missing/unity", "assetPython": "/missing/python"}
        issues = pipeline.preflight(config)
        self.assertTrue(any("native-bindings" in item for item in issues))
        self.assertTrue(any("import link" in item for item in issues))
        self.assertFalse((self.state / "versions.json").exists())


if __name__ == "__main__":
    unittest.main()
