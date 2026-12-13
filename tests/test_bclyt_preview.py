"""Viewer contract tests: binary offsets, real bindings and read-only HTTP assets."""
import base64
import http.client
import json
import struct
import tempfile
import threading
import unittest
from pathlib import Path
from unittest.mock import patch

from tools import LovePlusBclytPreview as viewer


def fixture(endian='<'):
    def block(tag, body):
        return tag.encode() + struct.pack(endian + 'I', len(body) + 8) + body

    def pane(tag, name, x=0, y=0, extra=b''):
        body = bytes([3, 4, 255, 0]) + name.encode().ljust(24, b'\0')
        body += struct.pack(endian + '10f', x, y, 0, 0, 0, 0, 1, 1, 48, 24)
        return block(tag, body + extra)

    texture = 'actual_image.bclim'
    material = b'not_the_image'.ljust(20, b'\0') + bytes(4) + bytes([255] * 24)
    material += struct.pack(endian + 'IHBB', 1, 0, 0, 0)
    uv = [(0.25, 0), (0.75, 0), (0.25, 1), (0.75, 1)]
    extra = bytes([128, 255, 64, 255]) * 4 + struct.pack(endian + 'HBB', 0, 1, 0)
    extra += b''.join(struct.pack(endian + '2f', *p) for p in uv)
    blocks = [block('lyt1', struct.pack(endian + 'I2f', 1, 320, 240)),
              block('txl1', struct.pack(endian + 'HHI', 1, 0, 4) + texture.encode() + b'\0'),
              block('mat1', struct.pack(endian + 'HHI', 1, 0, 16) + material),
              pane('pan1', 'Root'), block('pas1', b''),
              pane('pic1', 'Picture', 12.5, -7.25, extra), block('pae1', b'')]
    size = 20 + sum(map(len, blocks))
    bom = b'\xff\xfe' if endian == '<' else b'\xfe\xff'
    return b'CLYT' + bom + struct.pack(endian + 'HIIHH', 20, 0x02020000, size, len(blocks), 0) + b''.join(blocks)


def animation_fixture():
    # Synthetic CLAN with a valid 39-frame looping, empty track table.
    body = struct.pack('<HBBHHI', 39, 1, 0, 0, 0, 20)
    block = b'pai1' + struct.pack('<I', 8 + len(body)) + body
    return b'CLAN\xff\xfe' + struct.pack('<HIIHH', 20, 0x02020000, 20 + len(block), 1, 0) + block


class BinaryTests(unittest.TestCase):
    def test_geometry_hierarchy_and_actual_material_binding(self):
        doc = viewer.parse_bclyt(fixture())
        pane = doc['panes'][1]
        self.assertEqual(doc['canvas'], dict(width=320, height=240))
        self.assertEqual((pane['parent'], pane['x'], pane['y']), (0, 12.5, -7.25))
        self.assertEqual((pane['origin_x'], pane['origin_y']), (1, 1))
        self.assertEqual(pane['uvs'], [[.25, 0], [.75, 0], [.25, 1], [.75, 1]])
        self.assertEqual(pane['colors'][0], [128, 255, 64, 255])
        mat = doc['materials'][pane['material']]
        self.assertEqual(mat['name'], 'not_the_image')
        self.assertEqual(mat['maps'][0]['texture'], 'actual_image.bclim')

    def test_big_endian_has_same_geometry(self):
        little = viewer.parse_bclyt(fixture())
        big = viewer.parse_bclyt(fixture('>'))
        for field in ('canvas', 'panes', 'materials', 'textures'):
            self.assertEqual(little[field], big[field])

    def test_inaccurate_section_count_is_visible_but_does_not_hide_complete_data(self):
        data = bytearray(fixture())
        struct.pack_into('<H', data, 16, 99)
        doc = viewer.parse_bclyt(bytes(data))
        self.assertEqual(len(doc['panes']), 2)
        self.assertIn('文件头声明99个区块', doc['warnings'][0])

    def test_rejects_corruption_instead_of_partial_or_infinite_parse(self):
        original = fixture()
        variants = [b'', b'not a layout', original[:-1]]
        bad = bytearray(original)
        struct.pack_into('<I', bad, 24, 0)
        variants.append(bytes(bad))
        bad = bytearray(original)
        struct.pack_into('<f', bad, 32, float('nan'))
        variants.append(bytes(bad))
        for data in variants:
            with self.subTest(length=len(data)), self.assertRaises(ValueError):
                viewer.parse_bclyt(data)

    def test_telephone_original_offsets_not_legacy_origin_enum(self):
        path = viewer.DEFAULT / 'blyt/Pts_Tel_Win01.bclyt'
        if not path.is_file():
            self.skipTest('External original resources unavailable')
        doc = viewer.parse_bclyt(path.read_bytes())
        title = next(p for p in doc['panes'] if p['name'] == 'Pic_Title')
        self.assertEqual((title['x'], title['y'], title['width'], title['height']), (0, 50, 128, 16))
        self.assertEqual((title['origin_x'], title['origin_y']), (1, 1))
        self.assertEqual(doc['materials'][title['material']]['maps'][0]['texture'], 'Sel_Tex_te08.bclim')

    def test_animation_reuses_bounded_parser_and_rejects_truncation(self):
        document = viewer.parse_animation(animation_fixture())
        self.assertEqual(document['sections']['pai1']['frame_size'], 39)
        self.assertTrue(document['sections']['pai1']['loop'])
        for bad in (b'', animation_fixture()[:-1], fixture()):
            with self.subTest(length=len(bad)), self.assertRaises(ValueError):
                viewer.parse_animation(bad)

    def test_title_background_anchor_layouts_are_distinct_from_picture_part(self):
        folder = viewer.ROOT / 'extracted/partition0/romfs/Image/Package_05523/Title_BG05/blyt'
        if not all((folder / name).is_file() for name in (
                'Lyt_Title_bg01.bclyt', 'Lyt_Title_bg02.bclyt', 'Pts_C_Title_Bg05.bclyt')):
            self.skipTest('External original Title_BG05 resources unavailable')
        for name, count in [('Lyt_Title_bg01', 12), ('Lyt_Title_bg02', 9)]:
            with self.subTest(layout=name):
                doc = viewer.parse_bclyt((folder / (name + '.bclyt')).read_bytes())
                self.assertEqual(len(doc['panes']), count)
                self.assertTrue(all(pane['type'] == 'pan1' for pane in doc['panes']))
                self.assertEqual(doc['textures'], [])
                self.assertEqual(doc['materials'], [])
        part = viewer.parse_bclyt((folder / 'Pts_C_Title_Bg05.bclyt').read_bytes())
        self.assertEqual(sum(pane['type'] == 'pic1' for pane in part['panes']), 39)
        self.assertEqual(len(part['textures']), 10)


class StoreTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name).resolve()
        self.package = self.root / 'extracted/partition0/romfs/Image/Package_00001/Test'
        (self.package / 'blyt').mkdir(parents=True)
        (self.package / 'timg').mkdir()
        (self.package / 'blyt/Test.bclyt').write_bytes(fixture())
        self.png = base64.b64decode('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aZ1sAAAAASUVORK5CYII=')
        (self.package / 'timg/actual_image.png').write_bytes(self.png)
        self.root_patch = patch.object(viewer, 'ROOT', self.root)
        self.root_patch.start()

    def tearDown(self):
        self.root_patch.stop()
        self.temp.cleanup()

    def test_existing_png_priority_is_selectable_without_conversion(self):
        converted = self.root / 'resource/textures/converted/partition0/romfs/Image/Package_00001/Test/timg'
        converted.mkdir(parents=True)
        (converted / 'actual_image.png').write_bytes(self.png)
        store = viewer.PreviewStore(self.package / 'blyt/Test.bclyt')
        data = store.package()
        self.assertEqual(data['selected'], 'Test')
        self.assertEqual(data['textures'][0]['path'], str(converted / 'actual_image.png'))
        local = store.package(prefer_local=True)
        self.assertEqual(local['textures'][0]['path'], str(self.package / 'timg/actual_image.png'))
        self.assertEqual(list((self.package / 'timg').iterdir()), [self.package / 'timg/actual_image.png'])

    def test_package_includes_raw_bclan_without_generated_animation_files(self):
        (self.package / 'anim').mkdir()
        path = self.package / 'anim/Test_Tag_Act00.bclan'
        path.write_bytes(animation_fixture())
        data = viewer.PreviewStore(self.package).package()
        self.assertEqual(data['animations'][0]['name'], 'Test_Tag_Act00')
        self.assertEqual(data['animations'][0]['document']['sections']['pai1']['frame_size'], 39)
        self.assertEqual(list((self.package / 'anim').iterdir()), [path])

    def test_paths_and_symlinks_cannot_escape_allowed_roots(self):
        store = viewer.PreviewStore(self.package)
        with self.assertRaises(ValueError):
            store.resolve('/etc/passwd')
        (self.package / 'timg/outside.png').symlink_to('/etc/passwd')
        with self.assertRaises(ValueError):
            store.resolve(self.package / 'timg/outside.png')

    def test_external_blyt_or_file_argument_allows_its_sibling_timg(self):
        with patch.object(viewer, 'ROOT', self.root / 'different-project'):
            for initial in (self.package / 'blyt', self.package / 'blyt/Test.bclyt'):
                with self.subTest(initial=initial):
                    store = viewer.PreviewStore(initial)
                    data = store.package()
                    self.assertEqual(data['textures'][0]['path'], str(self.package / 'timg/actual_image.png'))
                    with self.assertRaises(ValueError):
                        store.resolve(self.root / 'unrelated.png')

    def test_catalog_recurses_and_keeps_multiple_groups_and_direct_layouts_separate(self):
        image = self.root / 'extracted/partition0/romfs/Image'
        nested = image / 'Package_00001/Other/Inner/blyt'
        nested.mkdir(parents=True)
        (nested / 'Nested.bclyt').write_bytes(fixture())
        direct = image / 'Package_00002'
        (direct / 'blyt').mkdir(parents=True)
        (direct / 'RootFile.bclyt').write_bytes(fixture())
        (direct / 'blyt/ChildFile.bclyt').write_bytes(fixture())
        png_only = image / 'Package_00003/ImagesOnly/timg'
        png_only.mkdir(parents=True)
        (png_only / 'image.png').write_bytes(self.png)
        store = viewer.PreviewStore(self.package)
        catalog = store.catalog()
        self.assertEqual((catalog['package_count'], catalog['group_count'], catalog['layout_count']), (2, 4, 4))
        self.assertEqual(catalog['multi_group_packages'], 2)
        by_id = {g['id']: g for g in catalog['groups']}
        self.assertIn('Package_00001/Other/Inner/blyt', by_id)
        self.assertEqual(by_id['Package_00001/Test/blyt']['png_count'], 1)
        self.assertEqual(by_id['Package_00002']['layout_names'], ['RootFile.bclyt'])
        self.assertEqual(by_id['Package_00002/blyt']['layout_names'], ['ChildFile.bclyt'])
        # A selected direct file must not silently open the sibling blyt group.
        for identity in ('Package_00002', 'Package_00002/blyt'):
            group = by_id[identity]
            loaded = store.package(group['load_path'])
            self.assertEqual(loaded['layout_dir'], group['path'])
            self.assertEqual([item['name']+'.bclyt' for item in loaded['layouts']], group['layout_names'])

    def test_catalog_cache_can_be_explicitly_rescanned(self):
        store = viewer.PreviewStore(self.package)
        first = store.catalog()
        another = self.package.parent / 'NewGroup/blyt'
        another.mkdir(parents=True)
        (another / 'New.bclyt').write_bytes(fixture())
        self.assertEqual(store.catalog()['group_count'], first['group_count'])
        self.assertEqual(store.catalog(refresh=True)['group_count'], first['group_count'] + 1)

    def test_catalog_missing_image_root_is_a_valid_empty_result(self):
        with patch.object(viewer, 'ROOT', self.root / 'missing-project'):
            store = viewer.PreviewStore(self.package)
            catalog = store.catalog()
            self.assertEqual(catalog['groups'], [])
            self.assertEqual(catalog['layout_count'], 0)

    def test_http_returns_original_png_and_structured_errors(self):
        server = viewer.make_server(self.package, port=0)
        thread = threading.Thread(target=server.serve_forever, daemon=True)
        thread.start()
        client = http.client.HTTPConnection('127.0.0.1', server.server_port)
        try:
            client.request('GET', '/api/package')
            response = client.getresponse()
            self.assertEqual(response.status, 200)
            data = json.loads(response.read())
            client.request('GET', '/api/catalog?refresh=1')
            response = client.getresponse()
            self.assertEqual(response.status, 200)
            catalog = json.loads(response.read())
            self.assertEqual(catalog['groups'][0]['layout_names'], ['Test.bclyt'])
            self.assertEqual(catalog['groups'][0]['png_count'], 1)
            client.request('GET', '/visibility.mjs')
            response = client.getresponse()
            self.assertEqual(response.status, 200)
            self.assertEqual(response.getheader('Content-Type'), 'text/javascript; charset=utf-8')
            self.assertIn(b'export function paneDisplay', response.read())
            client.request('GET', data['textures'][0]['url'])
            response = client.getresponse()
            self.assertEqual(response.getheader('Content-Type'), 'image/png')
            self.assertEqual(response.read(), self.png)
            client.request('GET', '/asset?path=/etc/passwd')
            response = client.getresponse()
            self.assertEqual(response.status, 400)
            self.assertIn('error', json.loads(response.read()))
            client.request('GET', '/api/package', headers={'Host': 'foreign.example'})
            response = client.getresponse()
            self.assertEqual(response.status, 403)
            response.read()
            origin = f'http://127.0.0.1:{server.server_port}'
            headers = {'Content-Type': 'application/octet-stream', 'Origin': origin}
            before = sorted(str(p) for p in self.root.rglob('*'))
            for kind, payload in [('bclyt', fixture()), ('bclan', animation_fixture())]:
                client.request('POST', '/api/parse?kind=' + kind, body=payload, headers=headers)
                response = client.getresponse()
                self.assertEqual(response.status, 200)
                parsed = json.loads(response.read())
                self.assertIn('panes' if kind == 'bclyt' else 'sections', parsed)
            self.assertEqual(before, sorted(str(p) for p in self.root.rglob('*')))
            client.request('POST', '/api/parse?kind=bclyt', body=fixture(),
                           headers={'Content-Type': 'application/octet-stream', 'Origin': 'http://foreign.example'})
            response = client.getresponse()
            self.assertEqual(response.status, 403)
            response.read()
            client.request('POST', '/api/parse?kind=bclan', body=b'broken', headers=headers)
            response = client.getresponse()
            self.assertEqual(response.status, 400)
            self.assertIn('error', json.loads(response.read()))
        finally:
            client.close()
            server.shutdown()
            server.server_close()
            thread.join()


if __name__ == '__main__':
    unittest.main()
