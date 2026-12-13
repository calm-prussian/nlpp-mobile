"""Read-only BCLYT browser. Uses existing PNGs; never decodes or writes assets.

Run: python3 -m tools.LovePlusBclytPreview [package-folder-or-bclyt] --open
Python standard library only. The browser UI lives in tools/bclyt-preview/.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import webbrowser
from collections import defaultdict
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from threading import Lock
from urllib.parse import parse_qs, quote, urlsplit

try:
    from tools.BclanBatchExtractor import parse_bclan
except ModuleNotFoundError:  # Direct script invocation from outside the repository.
    from BclanBatchExtractor import parse_bclan

ROOT = Path(__file__).resolve().parents[1]
UI = Path(__file__).resolve().parent / 'bclyt-preview'
DEFAULT = ROOT / 'extracted/partition0/romfs/Image/Package_05250/Telephone'


def parse_animation(data: bytes) -> dict:
    """Reuse the existing CLAN reader; JSON must not contain nonfinite values."""
    document = parse_bclan(data)
    if document['declared_file_size'] != len(data):
        raise ValueError('BCLAN 文件长度与文件头不符')
    json.dumps(document, allow_nan=False)
    pai = document['sections'].get('pai1')
    if not pai or not 0 <= pai['frame_size'] <= 1000000:
        raise ValueError('BCLAN 缺少有效的动画轨道')
    return document


def parse_bclyt(data: bytes) -> dict:
    """Parse CTR layout geometry and primary texture bindings, with bounded reads.

    This is a viewer contract, not a replacement for Nintendo's material engine.
    Native base-position uses a 3x3 index (the legacy TCLYT enum differs).
    """
    if len(data) < 20 or data[:4] != b'CLYT':
        raise ValueError('不是有效的 BCLYT（需要 CLYT 文件头）')
    if data[4:6] not in (b'\xff\xfe', b'\xfe\xff'):
        raise ValueError('不支持的字节序')
    endian = '<' if data[4:6] == b'\xff\xfe' else '>'

    def read(fmt, offset, end=None):
        size = struct.calcsize(endian + fmt)
        if offset < 0 or offset + size > (len(data) if end is None else end):
            raise ValueError('BCLYT 数据截断或偏移越界')
        values = struct.unpack_from(endian + fmt, data, offset)
        if any(isinstance(x, float) and not math.isfinite(x) for x in values):
            raise ValueError('布局含非有限数值')
        return values

    def string(offset, end):
        if not 0 <= offset < end <= len(data):
            raise ValueError('字符串偏移越界')
        stop = data.find(b'\0', offset, end)
        if stop < 0:
            raise ValueError('字符串未终止')
        return data[offset:stop].decode('utf-8', errors='replace')

    header, version, declared, count = read('HIIH', 6)
    if header < 20 or declared != len(data):
        raise ValueError('BCLYT 文件长度与文件头不符')
    blocks, cursor = [], header
    while cursor < len(data):
        tag, size = read('4sI', cursor)
        if size < 8 or cursor + size > len(data):
            raise ValueError('BCLYT 节点长度越界')
        blocks.append((tag.decode('ascii', errors='replace'), cursor, cursor + size))
        cursor += size
    if cursor != len(data):
        raise ValueError('BCLYT 节点数量与文件长度不符')
    textures, fonts, materials, panes, warnings = [], [], [], [], []
    if len(blocks) != count:
        warnings.append(f'文件头声明{count}个区块，实际{len(blocks)}个；按完整区块边界读取')
    canvas = dict(width=320, height=240)
    for tag, base, end in blocks:
        if tag == 'lyt1':
            width, height = read('2f', base + 12, end)
            if not 0 < width <= 16384 or not 0 < height <= 16384:
                raise ValueError('布局画布尺寸无效')
            canvas = dict(width=width, height=height)
        elif tag in ('txl1', 'fnl1'):
            n, = read('H', base + 8, end)
            result = []
            for i in range(n):
                relative, = read('I', base + 12 + i * 4, end)
                result.append(string(base + 12 + relative, end))
            if tag == 'txl1':
                textures = result
            else:
                fonts = result
    for tag, base, end in blocks:
        if tag != 'mat1':
            continue
        n, = read('H', base + 8, end)
        for i in range(n):
            relative, = read('I', base + 12 + i * 4, end)
            offset = base + relative
            if offset < base + 12 + n * 4:
                raise ValueError('材质偏移指向目录')
            read('52s', offset, end)
            flags, = read('I', offset + 48, end)
            maps = []
            for j in range(flags & 3):
                index, s, t = read('HBB', offset + 52 + 4 * j, end)
                if index >= len(textures):
                    raise ValueError('材质贴图索引越界')
                maps.append(dict(texture=textures[index], wrap_s=s & 3, wrap_t=t & 3))
            mat = dict(name=string(offset, offset + 20), maps=maps,
                       black=list(data[offset + 20:offset + 24]),
                       white=list(data[offset + 24:offset + 28]), flags=flags)
            materials.append(mat)
            if len(maps) > 1:
                warnings.append(mat['name'] + '：多贴图材质只预览第一层')
            if flags & (1 << 12):
                warnings.append(mat['name'] + '：独立 Alpha 混合未模拟')
    stack, last = [], None
    for tag, base, end in blocks:
        if tag == 'pas1':
            if last is None:
                raise ValueError('子层级缺少父元素')
            stack.append(last)
        elif tag == 'pae1':
            if not stack:
                raise ValueError('父子层级不匹配')
            stack.pop()
        elif tag in ('pan1', 'pic1', 'bnd1', 'txt1', 'wnd1', 'prt1'):
            flags, origin, alpha, magnify = read('4B', base + 8, end)
            if origin > 8:
                raise ValueError('未知的原生元素原点')
            values = read('10f', base + 36, end)
            pane = dict(id=len(panes), name=string(base + 12, base + 36), type=tag,
                        parent=stack[-1] if stack else None, visible=bool(flags & 1),
                        inherit_alpha=bool(flags & 2), alpha=alpha,
                        origin_x=origin % 3, origin_y=origin // 3,
                        x=values[0], y=values[1], z=values[2],
                        rotation_x=values[3], rotation_y=values[4], rotation_z=values[5],
                        scale_x=values[6], scale_y=values[7], width=values[8], height=values[9],
                        material=None, colors=[[255]*4 for _ in range(4)],
                        uvs=[[0, 0], [1, 0], [0, 1], [1, 1]])
            if tag == 'pic1':
                pane['colors'] = [list(read('4B', base + 76 + j * 4, end)) for j in range(4)]
                material, uv_count, _ = read('HBB', base + 92, end)
                if material >= len(materials):
                    raise ValueError('元素材质索引越界')
                pane['material'] = material
                if uv_count:
                    read(str(uv_count * 32) + 's', base + 96, end)
                    pane['uvs'] = [list(read('2f', base + 96 + j * 8, end)) for j in range(4)]
                if uv_count > 1:
                    warnings.append(pane['name'] + '：仅预览第一组 UV')
            elif tag in ('txt1', 'wnd1', 'prt1'):
                warnings.append(pane['name'] + '：' + tag + ' 仅显示范围；字体、窗格或原生部件引用尚未模拟')
            if values[3] or values[4] or values[2]:
                warnings.append(pane['name'] + '：使用二维投影，未模拟三维相机')
            panes.append(pane)
            last = pane['id']
    if stack:
        raise ValueError('布局层级未闭合')
    return dict(canvas=canvas, version=f'{version:08x}', textures=textures, fonts=fonts,
                materials=materials, panes=panes, warnings=warnings,
                sha256=hashlib.sha256(data).hexdigest())


class PreviewStore:
    def __init__(self, initial=DEFAULT, texture_dirs=()):
        self.initial = Path(initial).expanduser().resolve()
        extra = self.initial.parent if self.initial.is_file() else self.initial
        if extra.name == 'blyt':
            extra = extra.parent
        self.roots = (ROOT.resolve(), extra)
        self.texture_dirs = tuple(Path(p).expanduser().resolve() for p in texture_dirs)
        self.roots += self.texture_dirs
        self._catalog = None
        self._catalog_lock = Lock()

    def resolve(self, path):
        p = Path(path).expanduser()
        p = (p if p.is_absolute() else ROOT / p).resolve()
        if not any(p == root or root in p.parents for root in self.roots):
            raise ValueError('目录必须位于项目或启动时指定的资源目录内')
        return p

    def texture_directories(self, folder, prefer_local=False):
        local_dirs = [folder / 'timg', folder]
        converted_dirs = []
        try:
            relative = folder.relative_to((ROOT / 'extracted').resolve())
        except ValueError:
            pass
        else:
            converted_dirs.append(ROOT / 'resource/textures/converted' / relative / 'timg')
        return [*self.texture_dirs, *(local_dirs + converted_dirs if prefer_local else converted_dirs + local_dirs)]

    def catalog(self, refresh=False):
        """Index actual layout parent directories, not just one folder per package.

        This only lists files. BCLYT parsing and PNG loading happen after the
        user selects a group, so scanning does not decode or stage resources.
        """
        with self._catalog_lock:
            if self._catalog is not None and not refresh:
                return self._catalog
            image_root = self.resolve(ROOT / 'extracted/partition0/romfs/Image')
            parents = defaultdict(list)
            warnings = []
            for package in sorted(image_root.glob('Package_*')):
                if not package.is_dir() or package.is_symlink():
                    continue
                for path in package.rglob('*.bclyt'):
                    try:
                        resolved = self.resolve(path)
                        resolved.relative_to(image_root)
                        if not resolved.is_file():
                            continue
                    except (ValueError, OSError):
                        warnings.append('跳过不可读取或越界的布局：' + str(path.relative_to(image_root)))
                        continue
                    parents[path.parent].append(path)
            groups = []
            for directory, paths in sorted(parents.items()):
                relative = directory.relative_to(image_root)
                folder = directory.parent if directory.name == 'blyt' else directory
                names = sorted(p.name for p in paths)
                pngs = set()
                for source in self.texture_directories(folder):
                    pngs.update(p.name for p in source.glob('*.png') if p.is_file())
                animations = list((folder / 'anim').glob('*.bclan'))
                groups.append(dict(id=relative.as_posix(), package=relative.parts[0],
                                   label=' / '.join(relative.parts), path=str(directory.resolve()),
                                   folder=str(folder.resolve()), load_path=str(sorted(paths)[0].resolve()),
                                   layout_count=len(paths), png_count=len(pngs), animation_count=len(animations),
                                   layout_names=names))
            counts = defaultdict(int)
            for group in groups:
                counts[group['package']] += 1
            self._catalog = dict(root=str(image_root), groups=groups, package_count=len(counts),
                                 group_count=len(groups), layout_count=sum(g['layout_count'] for g in groups),
                                 multi_group_packages=sum(n > 1 for n in counts.values()),
                                 initial_path=str(self.initial), initial_exists=self.initial.exists(),
                                 warnings=warnings)
            return self._catalog

    def package(self, path=None, prefer_local=False):
        target = self.resolve(path or self.initial)
        selected = target.stem if target.is_file() else None
        if target.is_file():
            layouts_dir = target.parent
        elif target.name == 'blyt':
            layouts_dir = target
        else:
            layouts_dir = target / 'blyt' if (target / 'blyt').is_dir() else target
        folder = layouts_dir.parent if layouts_dir.name == 'blyt' else layouts_dir
        if not layouts_dir.is_dir():
            raise ValueError('资源目录不存在')
        paths = sorted(layouts_dir.glob('*.bclyt'))
        if not paths:
            raise ValueError('目录内没有 .bclyt（可选择资源目录或 blyt 目录）')
        layouts = []
        for p in paths:
            self.resolve(p)
            try:
                if p.stat().st_size > 16 * 1024 * 1024:
                    raise ValueError('布局文件超过16MB')
                layouts.append(dict(name=p.stem, path=str(p), document=parse_bclyt(p.read_bytes())))
            except (ValueError, OSError, struct.error) as error:
                layouts.append(dict(name=p.stem, path=str(p), error=str(error)))
        dirs = self.texture_directories(folder, prefer_local)
        textures = {}
        for directory in dirs:
            for p in sorted(directory.glob('*.png')):
                self.resolve(p)
                textures.setdefault(p.name, dict(name=p.name, path=str(p),
                                                 url='/asset?path=' + quote(str(p), safe='')))
        animations = []
        for p in sorted((folder / 'anim').glob('*.bclan')):
            self.resolve(p)
            try:
                if p.stat().st_size > 16 * 1024 * 1024:
                    raise ValueError('动画文件超过16MB')
                animations.append(dict(name=p.stem, path=str(p), document=parse_animation(p.read_bytes())))
            except (ValueError, OSError, struct.error, IndexError) as error:
                animations.append(dict(name=p.stem, path=str(p), error=str(error)))
        return dict(folder=str(folder), layout_dir=str(layouts_dir.resolve()), selected=selected, layouts=layouts, animations=animations,
                    textures=list(textures.values()), texture_dirs=[str(d) for d in dirs if d.is_dir()])


class PreviewHandler(BaseHTTPRequestHandler):
    def local_request(self):
        expected = ('127.0.0.1:' + str(self.server.server_port), 'localhost:' + str(self.server.server_port))
        return self.headers.get('Host') in expected

    def do_POST(self):
        # Directory picker imports: parse layout/animation bytes in RAM. PNGs
        # remain browser object URLs and no imported files are written to disk.
        if not self.local_request() or self.headers.get('Origin') != 'http://' + self.headers.get('Host', ''):
            self.send_error(403)
            return
        url = urlsplit(self.path)
        if url.path != '/api/parse':
            self.send_error(404)
            return
        try:
            size = int(self.headers.get('Content-Length', '0'))
            if not 0 < size <= 16 * 1024 * 1024:
                raise ValueError('文件大小必须在1字节至16MB之间')
            if self.headers.get_content_type() != 'application/octet-stream':
                raise ValueError('需要二进制布局或动画文件')
            data = self.rfile.read(size)
            kind = parse_qs(url.query).get('kind', [''])[0]
            if kind == 'bclyt':
                document = parse_bclyt(data)
            elif kind == 'bclan':
                document = parse_animation(data)
            else:
                raise ValueError('只解析 .bclyt 和 .bclan')
            self.reply(json.dumps(document, ensure_ascii=False, allow_nan=False).encode(), 'application/json; charset=utf-8')
        except (ValueError, OSError, struct.error, IndexError) as error:
            self.reply(json.dumps(dict(error=str(error)), ensure_ascii=False).encode(), 'application/json; charset=utf-8', 400)

    def do_GET(self):
        # Local only; reject foreign Host headers (including DNS rebinding).
        if not self.local_request():
            self.send_error(403)
            return
        url = urlsplit(self.path)
        query = parse_qs(url.query)
        try:
            if url.path == '/api/catalog':
                self.reply(json.dumps(self.server.store.catalog(query.get('refresh', ['0'])[0] == '1'),
                                      ensure_ascii=False).encode(), 'application/json; charset=utf-8')
            elif url.path == '/api/package':
                payload = self.server.store.package(query.get('path', [None])[0],
                                                   query.get('source', ['converted'])[0] == 'local')
                self.reply(json.dumps(payload, ensure_ascii=False, allow_nan=False).encode(), 'application/json; charset=utf-8')
            elif url.path == '/asset':
                path = self.server.store.resolve(query.get('path', [''])[0])
                if path.suffix.lower() != '.png' or not path.is_file():
                    raise ValueError('只提供已解码的 PNG 素材')
                self.reply(path.read_bytes(), 'image/png')
            elif url.path in ('/', '/index.html', '/app.js', '/animation.mjs', '/visibility.mjs', '/style.css'):
                name = 'index.html' if url.path == '/' else url.path[1:]
                mime = {'index.html': 'text/html; charset=utf-8', 'app.js': 'text/javascript; charset=utf-8',
                        'animation.mjs': 'text/javascript; charset=utf-8', 'visibility.mjs': 'text/javascript; charset=utf-8',
                        'style.css': 'text/css; charset=utf-8'}[name]
                self.reply((UI / name).read_bytes(), mime)
            elif url.path == '/favicon.ico':
                self.send_response(204)
                self.end_headers()
            else:
                self.send_error(404)
        except (ValueError, OSError, struct.error) as error:
            self.reply(json.dumps(dict(error=str(error)), ensure_ascii=False).encode(), 'application/json; charset=utf-8', 400)

    def reply(self, data, mime, status=200):
        self.send_response(status)
        self.send_header('Content-Type', mime)
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.end_headers()
        self.wfile.write(data)


def make_server(initial=DEFAULT, port=8766, texture_dirs=()):
    server = ThreadingHTTPServer(('127.0.0.1', port), PreviewHandler)
    server.store = PreviewStore(initial, texture_dirs)
    return server


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('path', nargs='?', type=Path, default=DEFAULT)
    parser.add_argument('--port', type=int, default=8766)
    parser.add_argument('--texture-dir', action='append', default=[], type=Path,
                        help='额外的已解码 PNG 目录，可重复指定')
    parser.add_argument('--open', action='store_true', help='打开默认浏览器')
    args = parser.parse_args()
    server = make_server(args.path, args.port, args.texture_dir)
    url = f'http://127.0.0.1:{server.server_port}/'
    print('BCLYT 只读预览：' + url, flush=True)
    print('资源目录：' + str(server.store.initial), flush=True)
    if args.open:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()


if __name__ == '__main__':
    main()
