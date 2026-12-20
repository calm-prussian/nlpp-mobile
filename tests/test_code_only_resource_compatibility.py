"""Code-only builds bind local metadata before version allocation, Unity or device access."""
from argparse import Namespace
import copy
import hashlib
import json
from pathlib import Path
import tempfile
import subprocess
import sys
import unittest
from unittest.mock import patch

from tools import LovePlusDevPipeline as pipeline
from tools.LovePlusCapsuleResourceAudit import ADDRESS, LEGACY_CONSUMER, REQUIREMENTS, RESOURCE
from tools.LovePlusOfflineRelease import build_manifest


def declare(worker):
    path = worker / REQUIREMENTS; path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(dict(schema='loveplus-offline-resource-requirements-v1', unityResources=[RESOURCE])))


class CodeOnlyCompatibilityTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(); self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name); self.worker = self.root / 'worker'; self.worker.mkdir()
        self.state = self.root / 'state'; self.output = self.root / 'artifacts'; self.old = self.root / 'old-code'; self.old.mkdir()
        declare(self.worker)

    def baseline(self, name='baseline', *, capsule=True, target='Android', include_bundle=True, include_index=True):
        folder = self.root / name; (folder / 'unity').mkdir(parents=True)
        payload = folder / 'unity/runtime.bundle'; payload.write_bytes(b'fixture')
        index = dict(schema='loveplus-unity-index-v1', target=target,
            assets=[dict(resource=RESOURCE, address=ADDRESS, bundle='unity/runtime.bundle')] if capsule else [],
            bundles=[dict(path='unity/runtime.bundle', size=7, sha256=pipeline.digest(payload))])
        path = folder / 'unity-index.json'; path.write_text(json.dumps(index))
        files = {}
        if include_index: files['unity-index.json'] = path
        if include_bundle: files['unity/runtime.bundle'] = payload
        manifest = build_manifest(files, 'fixture', 'ios' if target == 'iOS' else 'android', requirements_root=self.old)
        source = folder / 'manifest.json'; source.write_text(json.dumps(manifest))
        return source, manifest

    def inspect(self, source, manifest, **kwargs):
        return pipeline.inspect_code_only_resources(self.worker, manifest['contentId'], source, **kwargs)

    def test_current_consumer_requires_local_manifest_older_worker_remains_compatible(self):
        with self.assertRaisesRegex(ValueError, '--content-manifest'):
            pipeline.inspect_code_only_resources(self.worker, 'a'*64, None)
        contract, files = pipeline.inspect_code_only_resources(self.old, 'a'*64, None)
        self.assertEqual(contract, dict(contentId='a'*64, manifest=None)); self.assertFalse(files)

    def test_read_only_cli_requires_no_pipeline_config_git_state_or_phone(self):
        source, manifest = self.baseline()
        before = {str(p.relative_to(self.root)): p.read_bytes() for p in self.root.rglob('*') if p.is_file()}
        result = subprocess.run([sys.executable, '-m', 'tools.LovePlusDevPipeline', '--repo', str(self.worker),
                                 'check-content', '--content-id', manifest['contentId'], '--content-manifest', str(source)],
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(json.loads(result.stdout)['status'], 'compatible')
        self.assertEqual(before, {str(p.relative_to(self.root)): p.read_bytes() for p in self.root.rglob('*') if p.is_file()})
        self.assertFalse((self.worker / '.git').exists())

    def test_matching_proof_freezes_only_metadata_never_enables_resource_sync(self):
        source, manifest = self.baseline(); before = source.read_bytes()
        #The actual payload need not be present locally for a code-only build.
        (source.parent / 'unity/runtime.bundle').unlink()
        contract, files = self.inspect(source, manifest)
        self.assertIsNone(contract['manifest']); self.assertEqual(set(files), {'manifest.json', 'unity-index.json'})
        artifact = self.root / 'artifact'; artifact.mkdir(); pipeline.freeze_code_only_proof(artifact, files)
        pipeline.verify_code_only_proof(artifact, contract)
        self.assertFalse((artifact / 'resources').exists()); self.assertEqual(source.read_bytes(), before)
        source.write_text('{}'); (source.parent / 'unity-index.json').write_text('{}')
        pipeline.verify_code_only_proof(artifact, contract)  #Frozen original, not a later source read.

    def split_baseline(self, *, corrupt_bundle=False, duplicate_index=False):
        source, _ = self.baseline()
        extra = source.parent / 'extra'; extra.mkdir()
        (source.parent / 'unity').rename(extra / 'unity')
        index = source.parent / 'unity-index.json'
        (extra / 'unity-index.json').write_bytes(index.read_bytes())
        files = {'extra/unity-index.json': extra / 'unity-index.json',
                 'extra/unity/runtime.bundle': extra / 'unity/runtime.bundle'}
        if duplicate_index: files['unity-index.json'] = index
        if corrupt_bundle: (extra / 'unity/runtime.bundle').write_bytes(b'changed')
        manifest = build_manifest(files, 'split-fixture', requirements_root=self.old)
        source.write_text(json.dumps(manifest))
        return source, manifest

    def test_split_extra_index_and_bundles_freeze_and_reverify(self):
        source, manifest = self.split_baseline()
        contract, files = self.inspect(source, manifest)
        self.assertIsNone(contract['manifest'])
        artifact = self.root / 'split-artifact'; artifact.mkdir()
        pipeline.freeze_code_only_proof(artifact, files)
        pipeline.verify_code_only_proof(artifact, contract)

    def test_split_bundle_hash_still_must_match_index(self):
        source, manifest = self.split_baseline(corrupt_bundle=True)
        with self.assertRaisesRegex(ValueError, 'bundle differs'): self.inspect(source, manifest)

    def test_ambiguous_legacy_and_split_indexes_are_rejected(self):
        source, manifest = self.split_baseline(duplicate_index=True)
        with self.assertRaisesRegex(ValueError, 'ambiguous'): self.inspect(source, manifest)

    def rom_baseline(self, name='rom-baseline', defect=None):
        folder = self.root / name; (folder / 'rom/packs').mkdir(parents=True)
        reader = self.worker / 'Assets/LovePlusRuntime/Runtime/LovePlusRomDirectStore.cs'
        reader.parent.mkdir(parents=True, exist_ok=True); reader.touch()
        payload = folder / 'rom/packs/runtime.lpar'; payload.write_bytes(b'LPAR0000{}')
        asset = dict(resource=RESOURCE, pack='rom/packs/runtime.lpar', offset=8, length=2, kind='text', format='json')
        pack = dict(path='rom/packs/runtime.lpar', size=10, sha256=pipeline.digest(payload))
        if defect == 'bounds': asset['length'] = 3
        if defect == 'kind': asset['kind'] = 'texture'
        if defect == 'hash': pack['sha256'] = 'a'*64
        index = dict(schema='loveplus-rom-index-v1', packs=[pack], entries=[] if defect == 'missing' else [asset])
        path = folder / 'rom/rom-index.json'; path.write_text(json.dumps(index))
        files = {'rom/rom-index.json': path, 'rom/packs/runtime.lpar': payload}
        manifest = build_manifest(files, 'rom-fixture', requirements_root=self.old)
        source = folder / 'manifest.json'; source.write_text(json.dumps(manifest))
        return source, manifest

    def test_rom_metadata_proof_freezes_and_reverifies_without_payload(self):
        source, manifest = self.rom_baseline()
        (source.parent / 'rom/packs/runtime.lpar').unlink()
        contract, files = self.inspect(source, manifest)
        proof = contract['compatibility']
        self.assertEqual(proof['schema'], 'loveplus-code-only-compatibility-v3')
        self.assertFalse(proof['payloadVerified']); self.assertIsNone(contract['manifest'])
        self.assertEqual(len(proof['requiredAssets']), 1)
        artifact = self.root / 'rom-artifact'; artifact.mkdir()
        pipeline.freeze_code_only_proof(artifact, files)
        pipeline.verify_code_only_proof(artifact, contract)
        (artifact / 'content-compatibility/rom-index.json').write_text('{}')
        with self.assertRaisesRegex(ValueError, 'index differs'):
            pipeline.verify_code_only_proof(artifact, contract)

    def test_rom_required_assets_and_pack_contracts_are_checked(self):
        for defect in ('bounds', 'kind', 'hash', 'missing'):
            with self.subTest(defect=defect):
                source, manifest = self.rom_baseline(name=defect, defect=defect)
                with self.assertRaises(ValueError): self.inspect(source, manifest)

    def test_rom_contract_requires_runtime_reader(self):
        source, manifest = self.rom_baseline()
        (self.worker / 'Assets/LovePlusRuntime/Runtime/LovePlusRomDirectStore.cs').unlink()
        with self.assertRaisesRegex(ValueError, 'ROM-direct'):
            self.inspect(source, manifest)

    def test_old_index_cannot_be_proved_compatible_with_new_consumer(self):
        source, manifest = self.baseline(capsule=False)
        with self.assertRaisesRegex(ValueError, 'required resource'): self.inspect(source, manifest)

    def test_content_id_and_canonical_manifest_identity_both_must_match(self):
        source, manifest = self.baseline()
        with self.assertRaisesRegex(ValueError, 'requested content ID'):
            pipeline.inspect_code_only_resources(self.worker, 'a'*64, source)
        for defect in ['version', 'record', 'total', 'id']:
            with self.subTest(defect=defect):
                changed = copy.deepcopy(manifest)
                if defect == 'version': changed['contentVersion'] += 'edited'
                if defect == 'record': changed['files'][0]['sha256'] = 'b'*64
                if defect == 'total': changed['totalBytes'] += 1
                if defect == 'id': changed['contentId'] = 'c'*64
                source.write_text(json.dumps(changed))
                with self.assertRaises(ValueError): self.inspect(source, manifest)

    def test_index_bytes_not_just_its_claimed_metadata_are_bound(self):
        source, manifest = self.baseline(); index = source.parent / 'unity-index.json'
        index.write_bytes(index.read_bytes().replace(b'Android', b'AndroiX'))
        with self.assertRaisesRegex(ValueError, 'index differs'): self.inspect(source, manifest)

    def test_wrong_platform_missing_index_and_missing_required_bundle_fail(self):
        for kind, kwargs in [('ios', dict(target='iOS')), ('no-index', dict(include_index=False)),
                             ('no-bundle', dict(include_bundle=False))]:
            with self.subTest(kind=kind):
                source, manifest = self.baseline(name=kind, **kwargs)
                with self.assertRaises(ValueError): self.inspect(source, manifest)

    def test_required_bundle_record_must_match_the_index(self):
        source, manifest = self.baseline()
        payload = source.parent / 'unity/runtime.bundle'; payload.write_bytes(b'changed')
        #Recompute a valid overall ID, retaining the now-stale index bundle hash.
        manifest = build_manifest({'unity-index.json': source.parent / 'unity-index.json', 'unity/runtime.bundle': payload},
                                  'changed', requirements_root=self.old)
        source.write_text(json.dumps(manifest))
        with self.assertRaisesRegex(ValueError, 'bundle differs'): self.inspect(source, manifest)

    def test_separate_index_file_is_allowed_but_frozen_in_same_proof_folder(self):
        source, manifest = self.baseline(); moved = self.root / 'index elsewhere.json'
        (source.parent / 'unity-index.json').rename(moved)
        contract, files = self.inspect(source, manifest, index_path=moved)
        artifact = self.root / 'artifact'; artifact.mkdir(); pipeline.freeze_code_only_proof(artifact, files)
        pipeline.verify_code_only_proof(artifact, contract)

    def test_malformed_manifest_is_a_preflight_error(self):
        source, manifest = self.baseline()
        for value in [[], None, {'schema': 'wrong'}, dict(manifest, files=[None])]:
            with self.subTest(value=value):
                source.write_text(json.dumps(value))
                with self.assertRaises(ValueError): self.inspect(source, manifest)

    def test_corrupt_frozen_metadata_is_rejected_before_any_device_operation(self):
        source, manifest = self.baseline(); contract, files = self.inspect(source, manifest)
        artifact = self.root / 'artifact'; artifact.mkdir(); pipeline.freeze_code_only_proof(artifact, files)
        apk = artifact / 'LovePlus.apk'; apk.write_bytes(b'fixture APK')
        pipeline.write_json(artifact / 'job.json', dict(status='ready', apk=dict(sha256=pipeline.digest(apk)), resources=contract))
        (artifact / 'content-compatibility/unity-index.json').write_text('{}')
        with patch.object(pipeline, 'device_shell') as phone, patch.object(pipeline.subprocess, 'run') as run:
            with self.assertRaises(ValueError): pipeline.deploy(self.state, {}, artifact, 'unused', 'unused')
            phone.assert_not_called(); run.assert_not_called()
        self.assertFalse((self.state / 'phone-lease.json').exists())

    def test_missing_or_incompatible_proof_never_allocates_builds_or_signs(self):
        source, manifest = self.baseline(capsule=False)
        for proof in [None, source]:
            with self.subTest(proof=proof):
                args = Namespace(owner='test', version='1.2.3', profile='release', content_id=manifest['contentId'],
                    content_manifest=proof, content_index=None, content=None, bundles=False)
                config = dict(worker=str(self.worker), output=str(self.output))
                with patch.object(pipeline, 'clean_worker'), patch.object(pipeline, 'preflight', return_value=[]), \
                     patch.object(pipeline, 'allocate_version') as allocate, patch.object(pipeline, 'unity_build') as unity, \
                     patch.object(pipeline, 'sign_apk') as signing:
                    with self.assertRaises(ValueError): pipeline.build(self.state, config, args)
                    allocate.assert_not_called(); unity.assert_not_called(); signing.assert_not_called()
                self.assertFalse(self.output.exists()); self.assertFalse((self.state / 'versions.json').exists())

    def test_successful_stub_build_keeps_code_only_contract_and_frozen_proof(self):
        source, manifest = self.baseline()
        settings = self.worker / 'ProjectSettings/ProjectSettings.asset'; settings.parent.mkdir(); settings.write_text('fixture')
        args = Namespace(owner='test', version='1.2.3', profile='release', content_id=manifest['contentId'],
                         content_manifest=source, content_index=None, content=None, bundles=False)
        config = dict(worker=str(self.worker), output=str(self.output), versionFloor=43, versionRoots=[])
        def fake_build(config, output, *args): (output / 'LovePlus.apk').write_bytes(b'fixture APK')
        def fake_sign(config, output): return dict(sha256=pipeline.digest(output / 'LovePlus.apk'))
        with patch.object(pipeline, 'clean_worker'), patch.object(pipeline, 'preflight', return_value=[]), \
             patch.object(pipeline, 'git', return_value='f'*40), patch.object(pipeline, 'unity_build', side_effect=fake_build), \
             patch.object(pipeline, 'sign_apk', side_effect=fake_sign):
            result = pipeline.build(self.state, config, args)
        artifact = Path(result['artifact']); job = pipeline.read_json(artifact / 'job.json')
        self.assertEqual(job['status'], 'ready'); self.assertIsNone(job['resources']['manifest'])
        pipeline.verify_code_only_proof(artifact, job['resources'])
        self.assertFalse((artifact / 'resources').exists())

    def test_adoption_uses_original_commit_requirements_and_stops_before_sdk(self):
        args = Namespace(owner='test', commit='new', content_id='a'*64, content_manifest=None,
                         content_index=None, content=None, apk_dir=self.root / 'absent APK')
        with patch.object(pipeline, 'git', return_value='f'*40), \
             patch.object(pipeline, 'requirements_at_commit', return_value=(RESOURCE,)) as selected, \
             patch.object(pipeline, 'run') as sdk:
            with self.assertRaisesRegex(ValueError, '--content-manifest'):
                pipeline.adopt_artifact(self.state, dict(worker=str(self.worker)), args)
            selected.assert_called_once_with(self.worker, 'f'*40); sdk.assert_not_called()
        self.assertFalse(self.output.exists()); self.assertFalse((self.state / 'versions.json').exists())

    def test_valid_stub_adoption_preserves_proof_and_code_only_semantics(self):
        source, manifest = self.baseline()
        pipeline.git(self.worker, 'init', '-q'); pipeline.git(self.worker, 'config', 'user.name', 'Fixture')
        pipeline.git(self.worker, 'config', 'user.email', 'fixture@example.test')
        pipeline.git(self.worker, 'add', '.'); pipeline.git(self.worker, 'commit', '-qm', 'declared requirements')
        commit = pipeline.git(self.worker, 'rev-parse', 'HEAD')
        apk_source = self.root / 'signed fixture'; apk_source.mkdir()
        apk = apk_source / 'LovePlus.apk'; apk.write_bytes(b'fixture APK')
        pipeline.write_json(apk_source / 'apk-build.json', dict(development=False, sha256=pipeline.digest(apk),
                            version='1.2.3', versionCode=44))
        args = Namespace(owner='test', commit=commit, content_id=manifest['contentId'], content_manifest=source,
                         content_index=None, content=None, apk_dir=apk_source)
        config = dict(worker=str(self.worker), output=str(self.output), unity='/fixture/Unity.app/Contents/MacOS/Unity',
                      signing=dict(certificateSha256='fixture-certificate'))
        original = pipeline.run
        def fake_sdk(argv, **kwargs):
            if str(argv[0]) == 'git': return original(argv, **kwargs)
            if Path(argv[0]).name == 'apksigner': return 'fixture-certificate'
            if Path(argv[0]).name == 'aapt': return "versionCode='44' versionName='1.2.3'"
            raise AssertionError(argv)
        with patch.object(pipeline, 'run', side_effect=fake_sdk):
            result = pipeline.adopt_artifact(self.state, config, args)
        artifact = Path(result['artifact']); job = pipeline.read_json(artifact / 'job.json')
        self.assertEqual(job['status'], 'ready'); self.assertEqual(job['commit'], commit)
        self.assertIsNone(job['resources']['manifest']); pipeline.verify_code_only_proof(artifact, job['resources'])
        self.assertEqual(pipeline.digest(artifact / 'LovePlus.apk'), pipeline.digest(apk))

    def test_null_tracked_declaration_is_not_treated_as_a_missing_old_file(self):
        from tools.LovePlusCapsuleResourceAudit import required_resources
        (self.worker / REQUIREMENTS).write_text('null')
        with self.assertRaises(ValueError): required_resources(self.worker)
        pipeline.git(self.worker, 'init', '-q'); pipeline.git(self.worker, 'config', 'user.name', 'Fixture')
        pipeline.git(self.worker, 'config', 'user.email', 'fixture@example.test')
        pipeline.git(self.worker, 'add', '.'); pipeline.git(self.worker, 'commit', '-qm', 'bad declaration')
        with self.assertRaises(ValueError):
            pipeline.requirements_at_commit(self.worker, pipeline.git(self.worker, 'rev-parse', 'HEAD'))

    def test_original_adoption_commit_can_differ_from_current_worker_head(self):
        worker = self.root / 'git worker'; worker.mkdir(); pipeline.git(worker, 'init', '-q')
        pipeline.git(worker, 'config', 'user.name', 'Fixture'); pipeline.git(worker, 'config', 'user.email', 'fixture@example.test')
        (worker / 'base').write_text('old'); pipeline.git(worker, 'add', 'base'); pipeline.git(worker, 'commit', '-qm', 'old')
        old = pipeline.git(worker, 'rev-parse', 'HEAD')
        consumer = worker / LEGACY_CONSUMER; consumer.parent.mkdir(parents=True); consumer.write_text('//consumer')
        pipeline.git(worker, 'add', '.'); pipeline.git(worker, 'commit', '-qm', 'consumer')
        consumer_commit = pipeline.git(worker, 'rev-parse', 'HEAD')
        declare(worker); pipeline.git(worker, 'add', '.'); pipeline.git(worker, 'commit', '-qm', 'declaration')
        new = pipeline.git(worker, 'rev-parse', 'HEAD')
        self.assertEqual(pipeline.requirements_at_commit(worker, old), ())
        self.assertEqual(pipeline.requirements_at_commit(worker, consumer_commit), (RESOURCE,))
        self.assertEqual(pipeline.requirements_at_commit(worker, new), (RESOURCE,))

    def test_proof_paths_or_required_resource_declarations_cannot_be_retargeted(self):
        source, manifest = self.baseline(); contract, files = self.inspect(source, manifest)
        artifact = self.root / 'artifact'; artifact.mkdir(); pipeline.freeze_code_only_proof(artifact, files)
        for field, value in [('manifest', '../manifest.json'), ('index', '/index.json'), ('requiredResources', ['unknown'])]:
            with self.subTest(field=field):
                corrupt = copy.deepcopy(contract); corrupt['compatibility'][field] = value
                with self.assertRaises(ValueError): pipeline.verify_code_only_proof(artifact, corrupt)


if __name__ == '__main__':
    unittest.main()
