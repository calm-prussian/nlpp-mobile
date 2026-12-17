"""Exercise real files through the sync transaction, with a local phone stand-in."""
import hashlib
import json
from pathlib import Path
import shlex
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch

from tools.LovePlusOfflineRelease import build_manifest, main, write_archives
from tools.LovePlusResourceSync import (APP, CONTENT, PERSISTENT, SELECTION, difference,
                                        record_version, resource_root, sync_resources)


class LocalDevice:
    def __init__(self, root):
        self.root = root
        self.pushes = []
        self.fail_verify = False
        self.app_uid = '10751'
        self.app_owned_directories = {PERSISTENT}

    def path(self, remote):
        return self.root / remote.removeprefix(PERSISTENT).lstrip('/')

    def exists(self, remote):
        return self.path(remote).exists()

    def shell(self, command):
        if command.startswith('am force-stop'):
            return ''
        if command.startswith('df -Pk'):
            return 'Filesystem 1024-blocks Used Available Capacity Mounted\nfake 999999999 0 999999999 0% /\n'
        args = shlex.split(command)
        if args == ['cmd', 'package', 'list', 'packages', '-U', APP]:
            return f'package:{APP} uid:{self.app_uid}\n'
        if args[:2] == ['stat', '-c']:
            remote = args[-1]
            owner = self.app_uid if remote in self.app_owned_directories else '2000'
            return owner + ('\n' if args[2] == '%u' else f' {self.path(remote).stat().st_mode & 0o7777:o}\n')
        if args[:2] == ['chmod', 'a+rx'] and self.app_owned_directories.intersection(args[2:]):
            raise subprocess.CalledProcessError(1, command)
        return subprocess.check_output(command.replace(PERSISTENT, str(self.root)), shell=True, text=True)

    def push(self, source, destination):
        self.pushes.append((str(source), destination))
        target = self.path(destination)
        if str(source).endswith('/.'):
            shutil.copytree(source, target, dirs_exist_ok=True)
        elif Path(source).is_dir():
            shutil.copytree(source, target / Path(source).name, dirs_exist_ok=True)
        else:
            shutil.copyfile(source, target)

    def verify(self, root, manifest, work):
        if self.fail_verify:
            raise ValueError('simulated verification failure')
        for record in manifest['files']:
            payload = (self.path(root) / record['path']).read_bytes()
            if hashlib.sha256(payload).hexdigest() != record['sha256']:
                raise ValueError('device checksum mismatch')


class ResourceSyncTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.device = LocalDevice(self.root / 'phone')
        self.device.root.mkdir()
        self.files = {}
        for name, payload in {'catalog.json': b'old catalog', 'unity/a.bundle': b'old bundle',
                              'audio/voice.lpar': b'unchanged voice', 'obsolete.json': b'remove'}.items():
            path = self.root / 'source' / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(payload)
            self.files[name] = path
        self.before = build_manifest(self.files, '1.0.2')
        self.old = CONTENT + '/versions/' + self.before['contentId']
        self.old_path = self.device.path(self.old)
        self.old_path.mkdir(parents=True)
        for name, source in self.files.items():
            target = self.old_path / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)
        (self.old_path / 'receipt-all.json').write_text(json.dumps(self.before))
        self.device.path(SELECTION).write_text(self.old)
        self.device.path(PERSISTENT + '/LovePlusSaves').mkdir()
        self.save = self.device.path(PERSISTENT + '/LovePlusSaves/slot2.json')
        self.save.write_bytes(b'precious save')
        self.files.pop('obsolete.json')
        self.files['catalog.json'].write_bytes(b'new catalog')
        self.files['unity/a.bundle'].write_bytes(b'new bundle')
        new = self.root / 'source/new.glb'
        new.write_bytes(b'new model')
        self.files['new.glb'] = new
        self.after = build_manifest(self.files, '1.0.7')
        self.history = self.root / 'history'

    def sync(self, **kwargs):
        return sync_resources(self.files, self.after, [], self.history, ['New models'], device=self.device, **kwargs)

    def test_transfer_only_delta_retain_baseline_and_saves_then_idempotent_retry(self):
        self.assertEqual(resource_root('LovePlusContent/versions/' + self.before['contentId']), self.old)
        report = self.sync()
        delta = difference(self.before, self.after)
        self.assertEqual(report['payloadBytesTransferred'], delta['transferBytes'])
        self.assertEqual(delta['added'], ['new.glb'])
        self.assertEqual(delta['removed'], ['obsolete.json'])
        self.assertEqual(delta['changed'], ['catalog.json', 'unity/a.bundle'])
        current = self.device.path(self.device.path(SELECTION).read_text())
        self.assertFalse((current / 'obsolete.json').exists())
        self.assertEqual((current / 'audio/voice.lpar').read_bytes(), b'unchanged voice')
        self.assertEqual((self.old_path / 'catalog.json').read_bytes(), b'old catalog')
        self.assertTrue((self.old_path / 'obsolete.json').exists())
        self.assertEqual(self.save.read_bytes(), b'precious save')
        self.assertEqual(json.loads((current / 'receipt-all.json').read_text()), self.after)
        self.assertTrue((current / 'CHANGELOG.md').exists())
        second = self.sync()
        self.assertEqual(second['payloadBytesTransferred'], 0)
        self.assertEqual(second['verifiedFiles'], len(self.files))
        self.assertEqual(len(list((self.history / 'sync-history').glob('*.json'))), 2)

    def test_corrupt_unchanged_file_cannot_activate_new_receipt(self):
        (self.old_path / 'audio/voice.lpar').write_bytes(b'corruption')
        with self.assertRaisesRegex(ValueError, 'checksum'):
            self.sync()
        self.assertEqual(self.device.path(SELECTION).read_text(), self.old)
        self.assertFalse(self.device.path(CONTENT + '/versions/' + self.after['contentId']).exists())
        reports = list((self.history / 'sync-runs').glob('*/report.json'))
        self.assertEqual(json.loads(reports[0].read_text())['status'], 'failed')
        self.assertEqual(self.save.read_bytes(), b'precious save')

    def test_verified_resources_are_readable_by_another_uid(self):
        (self.old_path / 'audio').chmod(0o770)
        (self.old_path / 'audio/voice.lpar').chmod(0o660)
        self.save.chmod(0o600)
        self.device.path(CONTENT).chmod(0o770)
        self.old_path.parent.chmod(0o770)

        report = self.sync()
        target = self.device.path(report['root'])

        def check_permissions():
            for directory in (self.device.path(CONTENT), target.parent, target, target / 'audio'):
                self.assertEqual(directory.stat().st_mode & 0o005, 0o005, directory)
            for path in (target / 'audio/voice.lpar', target / 'receipt-all.json', self.device.path(SELECTION)):
                self.assertEqual(path.stat().st_mode & 0o004, 0o004, path)
            self.assertEqual(self.save.stat().st_mode & 0o777, 0o600)
            self.assertEqual((self.old_path / 'audio').stat().st_mode & 0o777, 0o770)

        check_permissions()
        (target / 'audio').chmod(0o770)
        (target / 'receipt-all.json').chmod(0o660)
        self.assertEqual(self.sync()['payloadBytesTransferred'], 0)
        check_permissions()

    def test_sync_keeps_app_owned_parents_accessible_without_chmod(self):
        app_owned = (CONTENT, CONTENT + '/versions')
        self.device.app_owned_directories.update(app_owned)
        for path in app_owned:
            self.device.path(path).chmod(0o770)

        result = self.sync()

        self.assertEqual(self.device.path(SELECTION).read_text(), result['root'])
        for path in app_owned:
            self.assertEqual(self.device.path(path).stat().st_mode & 0o777, 0o770)
        self.assertEqual(self.device.path(result['root']).stat().st_mode & 0o005, 0o005)

    def test_package_uid_distinguishes_app_owned_and_shell_owned_parents(self):
        version_parent = CONTENT + '/versions'
        self.device.app_owned_directories = {CONTENT}
        for path in (CONTENT, version_parent):
            self.device.path(path).chmod(0o770)

        result = self.sync()

        self.assertEqual(self.device.path(SELECTION).read_text(), result['root'])
        self.assertEqual(self.device.path(CONTENT).stat().st_mode & 0o777, 0o770)
        self.assertEqual(self.device.path(version_parent).stat().st_mode & 0o005, 0o005)

    def test_refuse_existing_incompatible_destination(self):
        with self.assertRaisesRegex(ValueError, 'different receipt'):
            self.sync(remote=self.old)
        self.assertEqual((self.old_path / 'catalog.json').read_bytes(), b'old catalog')
        self.assertEqual(self.device.path(SELECTION).read_text(), self.old)

    def test_folder_identity_matches_archive_and_log_has_exact_delta(self):
        result = write_archives(self.files, self.root / 'pack', '1.0.7')
        self.assertEqual(result['contentId'], self.after['contentId'])
        path = record_version(self.history, self.after, ['Models updated'], self.before)
        entry = json.loads(path.read_text())
        self.assertEqual(entry['delta'], difference(self.before, self.after))
        first = path.read_bytes()
        record_version(self.history, self.after, ['Do not rewrite audit'])
        self.assertEqual(path.read_bytes(), first)
        self.assertIn('Models updated', (self.history / 'CHANGELOG.md').read_text())

    def test_paths_outside_resources_and_control_characters_rejected(self):
        for name in (PERSISTENT + '/LovePlusSaves', CONTENT, CONTENT + '/../LovePlusSaves',
                     CONTENT + '//versions', CONTENT + '/bad\nfile'):
            with self.subTest(name=name), self.assertRaises(ValueError):
                resource_root(name)
        bad = dict(self.after, files=[dict(self.after['files'][0], path='bad\nname')])
        with self.assertRaises(ValueError):
            difference(None, bad)

    def test_sync_requires_explicit_source_and_version_before_mutations(self):
        with patch('sys.argv', ['release', 'sync']), \
                patch('tools.LovePlusOfflineRelease.organize') as organize:
            with self.assertRaises(SystemExit) as raised:
                main()
            self.assertEqual(raised.exception.code, 2)
            organize.assert_not_called()

    def test_build_skips_transport_unless_explicitly_requested(self):
        for extra, expected in (([], 0), (['--pack-resources'], 1)):
            with self.subTest(extra=extra), patch('sys.argv', ['release', 'build', '--root', str(self.root), *extra]), \
                    patch('tools.LovePlusOfflineRelease.organize'), \
                    patch('tools.LovePlusOfflineRelease.subprocess.run'), \
                    patch('tools.LovePlusOfflineRelease.collect', return_value=self.files), \
                    patch('tools.LovePlusOfflineRelease.write_archives') as archive:
                main()
                self.assertEqual(archive.call_count, expected)


if __name__ == '__main__':
    unittest.main()
