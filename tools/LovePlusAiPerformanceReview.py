"""Local review workbench for original facial presets and motion selectors.

Reads development resources; generated media, initial labels and human decisions
live under Builds/tmp/. Never changes runtime capabilities or player saves.
"""
from __future__ import annotations
import argparse
import copy
import hashlib
import json
import mimetypes
import os
import re
import tempfile
import threading
import time
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlsplit, unquote

ROOT = Path(__file__).resolve().parents[1]
UI = Path(__file__).with_name('ai-performance-review')
GIRLS = ('爱花', '凛子', '宁宁')
AXES = (0, 2, 1)
MIN_CAPTURE_VERSION = 12


def read(path, default=None):
    return json.loads(path.read_text(encoding='utf-8')) if path.is_file() else default


def atomic_json(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    fd, temporary = tempfile.mkstemp(prefix=path.name + '.', dir=path.parent)
    try:
        with os.fdopen(fd, 'w', encoding='utf-8') as out:
            json.dump(value, out, ensure_ascii=False, separators=(',', ':'), allow_nan=False)
            out.write('\n')
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary): os.unlink(temporary)


def catalogue(root=ROOT):
    bootstrap = root / 'unity-assets/bootstrap/LovePlusDemo'
    paths = [bootstrap / 'NativeMotions.json',
             bootstrap / 'Runtime/unity_presentation_v3.json',
             bootstrap / 'NativeFaceColor.json']
    raw = [path.read_bytes() for path in paths]
    motions, presentation, color = map(json.loads, raw)
    if motions['schema'] != 'loveplus-native-motions-v1' or len(presentation['face_presets']) != 64 or motions['selector_count'] != 1370:
        raise ValueError('Unexpected original performance catalogue')
    rows = []
    for face in presentation['face_presets']:
        number = face['selector']
        rows.append(dict(id=f'face:{number}', kind='face', selector=number,
                         original=dict(brow=face['brow_index'], mouth=face['mouth_group'], eye=face['eye_pose_pair_index'],
                                       blink=face['blink_profile_raw'], cheek=color['face_modes'][number]),
                         bindings=[dict(girl=girl, variant=0, media=f'face/{girl}/{number}') for girl in range(3)]))
    for selector in range(1370):
        bindings = []
        for variant in range(3):
            for girl in range(3):
                binding = motions['selectors'][(variant * 3 + girl) * 1370 + selector]
                option = binding['option']; option = option - 65536 if option >= 32768 else option
                bindings.append(dict(girl=girl, variant=variant, motion=binding['index'], face=option,
                                     media=f'motion/{girl}/{binding["index"]}'))
        rows.append(dict(id=f'motion:{selector}', kind='motion', selector=selector, bindings=bindings))
    return dict(schema='loveplus-ai-performance-review-v1', sourceId=hashlib.sha256(b''.join(raw)).hexdigest(),
                girls=list(GIRLS), entries=rows, motions=motions['motions'], minimumCaptureVersion=MIN_CAPTURE_VERSION,
                previewScope='三女基准外观，模型变体0；身体预览统一普通表情。其他模型变体保留原绑定信息，不冒充已预览。')


class Workbench:
    def __init__(self, root, output):
        self.root, self.output = root.resolve(), output.resolve()
        self.catalog = catalogue(self.root)
        self.entries = {entry['id']: entry for entry in self.catalog['entries']}
        self.lock = threading.Lock()
        self._metadata = {}
        self.review_path = self.output / 'human-review.json'
        self.decisions = read(self.review_path, dict(schema='loveplus-human-performance-review-v2', sourceId=self.catalog['sourceId'], revision=0, entries={}))
        if self.decisions.get('schema') != 'loveplus-human-performance-review-v2':
            raise ValueError('Review format changed to per-heroine decisions; preserve the old file and use a new output folder')
        if self.decisions.get('sourceId') != self.catalog['sourceId']:
            raise ValueError('Human review belongs to a different resource version; keep it and select another output folder')

    def metadata(self, path):
        try: stamp = path.stat().st_mtime_ns
        except FileNotFoundError: return {}
        cached = self._metadata.get(path)
        if cached is None or cached[0] != stamp:
            cached = (stamp, read(path, {})); self._metadata[path] = cached
        return cached[1]

    def draft(self, entry, girl, annotation_sources=()):
        binding = next(value for value in entry['bindings'] if value['girl'] == girl and value['variant'] == 0)
        preview = self.metadata(self.output / 'media' / (binding['media'] + '.json'))
        if preview.get('captureVersion', 0) < MIN_CAPTURE_VERSION:
            return dict(label=f'{"表情" if entry["kind"] == "face" else "动作"} {entry["selector"]} · 重新采集中', confidence='待采集', tags=[], basis='旧采集没有正确刷新完整蒙皮，已停用，等待逐采样CPU蒙皮的新预览。')
        if preview.get('sourceId') == self.catalog['sourceId'] and preview.get('status') == 'ready':
            for annotations in annotation_sources:
                suggested = (annotations.get('entryDrafts', {}).get(f"{entry['id']}/girl:{girl}")
                             or annotations.get('entries', {}).get(entry['id'])
                             or annotations.get('mediaEntries', {}).get(binding['media']))
                if suggested:
                    return suggested
        if entry['kind'] == 'motion' and preview.get('sourceId') == self.catalog['sourceId'] and preview.get('status') == 'ready' and not preview.get('annotation'):
            from tools.LovePlusAiPerformanceAnnotate import annotate
            # Cache only in memory while capture is running; never race its writes.
            preview['annotation'] = annotate(preview)
        if preview.get('sourceId') == self.catalog['sourceId'] and preview.get('annotation'):
            return preview['annotation']
        if entry['kind'] == 'face':
            known = {0: '普通', 1: '微笑', 10: '害羞'}
            return dict(label=known.get(entry['selector'], f'表情 {entry["selector"]:02d} · 待视觉标注'), confidence='已知映射' if entry['selector'] in known else '待采集', tags=[], basis='现有AI映射' if entry['selector'] in known else '等待面部近景预览，不根据编号猜情绪')
        motion = self.catalog['motions'][binding['motion']]
        return dict(label=f'动作 {entry["selector"]:04d} · 待采集', confidence='待采集',
                    tags=[f'{len(motion["phases"])}段'], basis='等待骨骼运动分析与动态预览；尚未判断动作语义')

    def data(self):
        annotation_sources = []
        for path in (self.output / 'context-annotations.json', self.output / 'agent-annotations.json',
                     UI / 'initial-labels.json'):
            annotations = self.metadata(path)
            if annotations.get('sourceId') == self.catalog['sourceId'] and annotations.get('captureVersion', 0) >= MIN_CAPTURE_VERSION:
                if path.name == 'context-annotations.json':
                    index = self.output / 'script-context.json'
                    if (not index.is_file() or
                            hashlib.sha256(index.read_bytes()).hexdigest() != annotations.get('contextIndexSha256')):
                        continue
                annotation_sources.append(annotations)
        result = dict(self.catalog)
        face_guide = self.metadata(UI / 'face-ai-guidance.json')
        if (face_guide.get('schema') != 'loveplus-face-ai-guidance-v1' or
                face_guide.get('sourceId') != self.catalog['sourceId'] or
                face_guide.get('captureVersion', 0) < MIN_CAPTURE_VERSION):
            face_guide = {}
        if face_guide:
            result['faceSelectionRule'] = face_guide['selectionRule']
        result['entries'] = [
            dict(entry, drafts=[self.review_draft(entry, girl, annotation_sources, face_guide) for girl in range(3)])
            for entry in self.catalog['entries']
        ]
        with self.lock: result['review'] = copy.deepcopy(self.decisions)
        return result

    def review_draft(self, entry, girl, annotation_sources, face_guide):
        draft = self.draft(entry, girl, annotation_sources)
        if entry['kind'] != 'face' or not face_guide:
            return draft
        binding = next(binding for binding in entry['bindings'] if binding['girl'] == girl and binding['variant'] == 0)
        preview = self.metadata(self.output / 'media' / (binding['media'] + '.json'))
        if (preview.get('status') != 'ready' or preview.get('sourceId') != self.catalog['sourceId'] or
                preview.get('captureVersion', 0) != face_guide['captureVersion']):
            return draft
        scene = face_guide['faces'][str(entry['selector'])]
        expression = face_guide['expressions'][str(scene['canonicalSelector'])]
        result = dict(draft, aiExpression=dict(expression, **scene))
        if expression.get('uncertain') and not draft.get('uncertainty'):
            result['uncertainty'] = '对白和画面还不足以确定表情的使用范围。'
        return result

    def status(self):
        counts = {'face': 0, 'motion': 0, 'failed': 0}
        for kind in ('face', 'motion'):
            for path in (self.output / 'media' / kind).glob('*/*.json'):
                value = self.metadata(path)
                if value.get('status') == 'ready' and value.get('sourceId') == self.catalog['sourceId'] and value.get('captureVersion', 0) >= MIN_CAPTURE_VERSION: counts[kind] += 1
                elif value.get('status') == 'failed': counts['failed'] += 1
        counts['expectedFace'] = 192
        counts['expectedMotion'] = sum(len({self.catalog['entries'][64 + selector]['bindings'][girl]['motion'] for selector in range(1370)}) for girl in range(3))
        counts['capture'] = read(self.output / 'capture-progress.json', {})
        return counts

    def script_context(self, entry_id):
        from tools.LovePlusAiPerformanceContext import SCHEMA, ChineseScenes, text_of

        if entry_id not in self.entries:
            raise ValueError('未知条目')
        document = self.metadata(self.output / 'script-context.json')
        if document.get('schema') != SCHEMA or document.get('sourceId') != self.catalog['sourceId']:
            return dict(match='unavailable')
        example = document['entries'].get(entry_id, {'match': 'not_located'})
        if not example.get('lines'):
            return example
        scenes = ChineseScenes(self.root / 'resource/rom')
        if scenes.pack_digest != document['packSha256']:
            return dict(match='unavailable')
        scene = scenes.scene(example['script'])
        obj = scene['objects'][example['object']]
        lines = []
        for line in example['lines']:
            speaker, text = text_of(obj, line['record'])
            lines.append(dict(line, speaker=speaker, text=text))
        return dict(example, lines=lines, dialogueSource=scene['source']['dbin_xml'])

    def audit(self):
        missing, unlabelled = [], []
        data = self.data()
        checked = set()
        for entry in data['entries']:
            for binding in entry['bindings']:
                if binding['variant'] != 0:
                    continue
                media = binding['media']
                if media not in checked:
                    checked.add(media)
                    metadata = self.metadata(self.output / 'media' / (media + '.json'))
                    valid = metadata.get('sourceId') == data['sourceId'] and metadata.get('status') == 'ready' and metadata.get('captureVersion', 0) >= MIN_CAPTURE_VERSION
                    for field in ('video', 'poster'):
                        path = (self.output / 'media' / metadata.get(field, '')).resolve()
                        valid = valid and path.is_relative_to((self.output / 'media').resolve()) and path.is_file()
                    if not valid:
                        missing.append(media)
                if entry['drafts'][binding['girl']]['confidence'] == '待采集':
                    unlabelled.append(f'{entry["id"]}/girl:{binding["girl"]}')
        return dict(sourceId=data['sourceId'], minimumCaptureVersion=MIN_CAPTURE_VERSION, entries=len(data['entries']), expectedPreviews=len(checked),
                    missing=missing, unlabelled=unlabelled, complete=not missing and not unlabelled)

    def save(self, body):
        if not isinstance(body, dict) or body.get('sourceId') != self.catalog['sourceId']: raise ValueError('资源版本不匹配')
        changes = body.get('changes')
        if not isinstance(changes, list) or not 1 <= len(changes) <= 4302: raise ValueError('无效的审核批次')
        checked = []
        for change in changes:
            if not isinstance(change, dict) or change.get('id') not in self.entries: raise ValueError('未知条目')
            girl = change.get('girl')
            if type(girl) is not int or not 0 <= girl < 3:
                raise ValueError('请选择审核女主')
            if change.get('state') not in ('pending', 'approved', 'revise', 'excluded'): raise ValueError('无效审核状态')
            label, note = change.get('label', ''), change.get('note', '')
            if not isinstance(label, str) or not isinstance(note, str) or len(label) > 100 or len(note) > 1500: raise ValueError('名称或备注过长')
            if change['state'] == 'approved':
                if not label.strip(): raise ValueError('通过前请填写名称')
                bindings = self.entries[change['id']]['bindings']
                if not any((media := self.metadata(self.output / 'media' / (binding['media'] + '.json'))).get('status') == 'ready' and
                           media.get('sourceId') == self.catalog['sourceId'] and
                           media.get('captureVersion', 0) >= MIN_CAPTURE_VERSION and
                           (self.output / 'media' / (binding['media'] + '.mp4')).is_file()
                           for binding in bindings if binding['variant'] == 0 and binding['girl'] == girl):
                    raise ValueError('当前条目尚无有效预览，请先等待采集完成')
            checked.append(dict(id=f'{change["id"]}/girl:{girl}', girl=girl, captureVersion=MIN_CAPTURE_VERSION, state=change['state'], label=label.strip(), note=note, reviewedAt=time.strftime('%Y-%m-%dT%H:%M:%S%z')))
        with self.lock:
            if body.get('revision') != self.decisions['revision']: raise ValueError('另一页面已更新审核结果，请刷新后重试')
            for change in checked: self.decisions['entries'][change.pop('id')] = change
            self.decisions['revision'] += 1
            atomic_json(self.review_path, self.decisions)
            return copy.deepcopy(self.decisions)


def handler(workbench):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *_): pass
        def trusted(self):
            return self.headers.get('Host') in (f'127.0.0.1:{self.server.server_port}', f'localhost:{self.server.server_port}')
        def response(self, value, code=200):
            raw = json.dumps(value, ensure_ascii=False, allow_nan=False).encode()
            self.send_response(code); self.send_header('Content-Type', 'application/json; charset=utf-8')
            self.send_header('Content-Length', str(len(raw))); self.send_header('Cache-Control', 'no-store'); self.end_headers(); self.wfile.write(raw)
        def do_GET(self):
            if not self.trusted(): return self.response({'error': 'Invalid host'}, 403)
            target = urlsplit(self.path)
            path = unquote(target.path)
            if path == '/api/catalog': return self.response(workbench.data())
            if path == '/api/status': return self.response(workbench.status())
            if path == '/api/context':
                entry_id = parse_qs(target.query).get('entry', [''])[0]
                try:
                    return self.response(workbench.script_context(entry_id))
                except ValueError as error:
                    return self.response({'error': str(error)}, 400)
                except (OSError, KeyError):
                    return self.response({'error': '本机中文剧情资料不可用'}, 503)
            if path == '/api/review':
                with workbench.lock: return self.response(workbench.decisions)
            if path.startswith('/media/'):
                base = workbench.output / 'media'; source = (base / path[7:]).resolve()
                if not source.is_relative_to(base.resolve()) or source.suffix not in ('.mp4', '.png', '.jpg', '.webp', '.json'): return self.response({'error':'Not found'},404)
            else:
                source = UI / ({'/':'index.html'}.get(path, path.lstrip('/')))
                if source.parent.resolve() != UI.resolve(): return self.response({'error':'Not found'},404)
            if not source.is_file(): return self.response({'error':'预览尚未生成'},404)
            size = source.stat().st_size; start, end = 0, size - 1; status = 200
            request = self.headers.get('Range')
            if request:
                match = re.fullmatch(r'bytes=(\d*)-(\d*)',request)
                if not match or not any(match.groups()): return self.response({'error':'Invalid range'},416)
                first,last = match.groups()
                if first: start=int(first);end=min(int(last),end) if last else end
                else: start=max(0,size-int(last))
                if start>end or start>=size: return self.response({'error':'Invalid range'},416)
                status=206
            self.send_response(status); self.send_header('Content-Type',mimetypes.guess_type(source.name)[0] or 'application/octet-stream')
            self.send_header('Accept-Ranges','bytes'); self.send_header('Content-Length',str(end-start+1))
            self.send_header('Cache-Control','no-cache'); self.send_header('X-Content-Type-Options','nosniff')
            if status==206:self.send_header('Content-Range',f'bytes {start}-{end}/{size}')
            self.end_headers()
            try:
                with source.open('rb') as stream:
                    stream.seek(start);remaining=end-start+1
                    while remaining:
                        raw=stream.read(min(65536,remaining))
                        if not raw:break
                        self.wfile.write(raw);remaining-=len(raw)
            except (BrokenPipeError,ConnectionResetError):pass
        def do_POST(self):
            origin=self.headers.get('Origin')
            if not self.trusted() or self.headers.get('X-LovePlus-Review')!='1' or origin not in (None,'http://'+self.headers.get('Host','')):
                return self.response({'error':'Invalid origin'},403)
            if self.path!='/api/review':return self.response({'error':'Not found'},404)
            try:
                length=int(self.headers.get('Content-Length','0'))
                if not 0<length<=3_000_000:raise ValueError('Request too large')
                return self.response(workbench.save(json.loads(self.rfile.read(length))))
            except (ValueError,TypeError,json.JSONDecodeError) as error:return self.response({'error':str(error)},400)
    return Handler


def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--root',type=Path,default=ROOT)
    parser.add_argument('--output',type=Path,default=ROOT/'Builds/tmp/ai-performance-review');parser.add_argument('--port',type=int,default=8769)
    parser.add_argument('--open',action='store_true');parser.add_argument('--catalog-only',action='store_true')
    parser.add_argument('--check', action='store_true', help='Verify all base-variant previews and initial labels')
    args=parser.parse_args();bench=Workbench(args.root,args.output)
    if args.check:
        result = bench.audit()
        print(json.dumps(result, ensure_ascii=False))
        raise SystemExit(0 if result['complete'] else 1)
    if args.catalog_only:
        atomic_json(args.output/'catalog.json',bench.data());print(json.dumps({'entries':len(bench.entries),'sourceId':bench.catalog['sourceId']}));return
    server=ThreadingHTTPServer(('127.0.0.1',args.port),handler(bench));url=f'http://127.0.0.1:{server.server_port}'
    print(url,flush=True)
    if args.open:webbrowser.open(url)
    server.serve_forever()

if __name__=='__main__':main()
