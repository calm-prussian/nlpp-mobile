import hashlib
import json
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from http.server import ThreadingHTTPServer
from pathlib import Path
from tools import LovePlusAiPerformanceReview as review
from tools.LovePlusAiPerformanceAnnotate import annotate

class PerformanceReviewTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);self.root=Path(self.temp.name)
        self.output=self.root/'output'
        native=dict(schema='loveplus-native-motions-v1',selector_count=1370,selectors=[dict(index=i%4,option=0) for i in range(1370*9)],motions=[dict(phases=[dict(name='fixture')]) for _ in range(4)])
        faces=dict(face_presets=[dict(selector=i,brow_index=0,mouth_group=0,eye_pose_pair_index=0,blink_profile_raw=0) for i in range(64)])
        for name,value in [('unity-assets/bootstrap/LovePlusDemo/NativeMotions.json',native),('unity-assets/bootstrap/LovePlusDemo/Runtime/unity_presentation_v3.json',faces),('unity-assets/bootstrap/LovePlusDemo/NativeFaceColor.json',dict(face_modes=[0]*64))]:
            path=self.root/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(value))
        self.bench=review.Workbench(self.root,self.output)
    def change(self,state='approved',revision=0):
        return dict(sourceId=self.bench.catalog['sourceId'],revision=revision,changes=[dict(id='face:0',girl=0,label='普通',state=state,note='fixture')])
    def preview(self):
        review.atomic_json(self.output/'media/face/0/0.json',dict(status='ready',sourceId=self.bench.catalog['sourceId'],captureVersion=review.MIN_CAPTURE_VERSION))
        (self.output/'media/face/0/0.mp4').write_bytes(b'fixture')
    def test_complete_identity_mapping_and_model_variants(self):
        data=self.bench.data();self.assertEqual(len(data['entries']),1434)
        self.assertEqual(len(data['entries'][64]['bindings']),9)
        self.assertEqual([v['girl'] for v in data['entries'][0]['bindings']],[0,1,2])
        self.assertEqual(self.bench.status()['expectedMotion'],12)
    def test_approval_requires_preview_and_explicit_revision(self):
        with self.assertRaisesRegex(ValueError,'预览'):self.bench.save(self.change())
        self.preview();result=self.bench.save(self.change());self.assertEqual(result['entries']['face:0/girl:0']['state'],'approved')
        with self.assertRaisesRegex(ValueError,'另一页面'):self.bench.save(self.change())
        result=self.bench.save(self.change('pending',1));self.assertEqual(result['entries']['face:0/girl:0']['state'],'pending')
        self.assertEqual(review.Workbench(self.root,self.output).decisions,result)
    def test_resource_change_cannot_silently_reuse_human_review(self):
        self.preview();self.bench.save(self.change())
        path=self.root/'unity-assets/bootstrap/LovePlusDemo/NativeMotions.json';path.write_text(path.read_text()+' ')
        with self.assertRaisesRegex(ValueError,'different resource'):review.Workbench(self.root,self.output)

    def test_legacy_cached_skin_previews_are_not_usable(self):
        self.preview()
        path=self.output/'media/face/0/0.json'
        value=review.read(path);value['captureVersion']=7;review.atomic_json(path,value)
        self.assertEqual(self.bench.status()['face'],0)
        self.assertEqual(self.bench.data()['entries'][0]['drafts'][0]['confidence'],'待采集')
        with self.assertRaisesRegex(ValueError,'预览'):self.bench.save(self.change())
        self.assertIn('face/0/0',self.bench.audit()['missing'])

    def test_fresh_motion_gets_draft_without_racing_capture_files(self):
        path=self.output/'media/motion/0/0.json'
        row=dict(head=[0,1.4,0],root=[0,0,0],rotation=[0,0,0],left=[-.5,.8,0],right=[.5,.8,0])
        review.atomic_json(path,dict(status='ready',sourceId=self.bench.catalog['sourceId'],
            captureVersion=review.MIN_CAPTURE_VERSION,stature=1.5,phases=1,measurements=[row]))
        original=path.read_bytes()
        draft=self.bench.data()['entries'][64]['drafts'][0]
        self.assertEqual(draft['confidence'],'骨骼分析初标')
        self.assertEqual(path.read_bytes(),original)
        self.assertFalse(self.bench.review_path.exists())

    def test_review_is_separate_for_each_heroine(self):
        self.preview();self.bench.save(self.change())
        change=self.change('pending',1);change['changes'][0]['girl']=1
        result=self.bench.save(change)
        self.assertEqual(result['entries']['face:0/girl:0']['state'],'approved')
        self.assertEqual(result['entries']['face:0/girl:1']['state'],'pending')
        change=self.change('approved',2);change['changes'][0]['girl']=1
        with self.assertRaisesRegex(ValueError,'预览'):self.bench.save(change)

    def test_context_draft_keeps_human_label_and_requires_same_script_index(self):
        self.preview()
        saved = self.bench.save(self.change())
        original_review = self.bench.review_path.read_bytes()
        index = self.output / 'script-context.json'
        review.atomic_json(index, {'source': 'fixture'})
        source_id = self.bench.catalog['sourceId']
        base = dict(label='视频初标', confidence='关键帧复核', tags=[], basis='视频')
        context = dict(base, label='对白辅助初标', uncertainty='待核对')
        review.atomic_json(self.output / 'agent-annotations.json', dict(
            sourceId=source_id, captureVersion=review.MIN_CAPTURE_VERSION,
            mediaEntries={'face/0/0': base}))
        review.atomic_json(self.output / 'context-annotations.json', dict(
            sourceId=source_id, captureVersion=review.MIN_CAPTURE_VERSION,
            contextIndexSha256=hashlib.sha256(index.read_bytes()).hexdigest(),
            entryDrafts={'face:0/girl:0': context}))

        result = self.bench.data()
        self.assertEqual(result['entries'][0]['drafts'][0], context)
        self.assertNotEqual(result['entries'][0]['drafts'][1], context)
        self.assertEqual(result['review'], saved)

        review.atomic_json(index, {'source': 'new index'})
        self.assertEqual(self.bench.data()['entries'][0]['drafts'][0], base)
        self.assertEqual(self.bench.review_path.read_bytes(), original_review)
    def test_http_range_and_write_origin_protection(self):
        media=self.output/'media/motion/0/0.mp4';media.parent.mkdir(parents=True);media.write_bytes(b'0123456789')
        server=ThreadingHTTPServer(('127.0.0.1',0),review.handler(self.bench));thread=threading.Thread(target=server.serve_forever,daemon=True);thread.start()
        self.addCleanup(server.server_close);self.addCleanup(server.shutdown)
        base=f'http://127.0.0.1:{server.server_port}'
        request=urllib.request.Request(base+'/media/motion/0/0.mp4',headers={'Range':'bytes=2-5'})
        with urllib.request.urlopen(request) as result:self.assertEqual((result.status,result.read(),result.headers['Content-Range']),(206,b'2345','bytes 2-5/10'))
        request=urllib.request.Request(base+'/api/review',data=json.dumps(self.change('pending')).encode(),headers={'Content-Type':'application/json','X-LovePlus-Review':'1','Origin':'https://untrusted.example'})
        with self.assertRaises(urllib.error.HTTPError) as error:urllib.request.urlopen(request)
        self.assertEqual(error.exception.code,403)
        with self.assertRaises(urllib.error.HTTPError):urllib.request.urlopen(base+'/media/../../../private.json')
        self.assertFalse(self.bench.review_path.exists())
    def test_annotations_remain_observable_drafts(self):
        value=annotate(dict(stature=1.5,phases=1,measurements=[dict(head=[0,1.4,0],root=[0,0,0],rotation=[0,0,0],left=[-.5,.8,0],right=[.5,.8,0]),dict(head=[0,1.4,0],root=[0,0,0],rotation=[30,0,0],left=[-.5,1.5,0],right=[.5,.8,0])]))
        self.assertIn('头部俯仰',value['label']);self.assertEqual(value['confidence'],'骨骼分析初标');self.assertNotIn('approved',value)

    def test_initial_labels_require_matching_source_and_media_audit(self):
        self.preview()
        source = self.bench.catalog['sourceId']
        draft = dict(label='fixture label', confidence='视觉初标', tags=[], basis='fixture')
        path = self.output/'agent-annotations.json'
        review.atomic_json(path, dict(sourceId='outdated',captureVersion=review.MIN_CAPTURE_VERSION,entries={'face:0':draft}))
        self.assertNotEqual(self.bench.data()['entries'][0]['drafts'][0]['label'], 'fixture label')
        review.atomic_json(path, dict(sourceId=source,captureVersion=review.MIN_CAPTURE_VERSION,entries={'face:0':draft}))
        self.assertEqual(self.bench.data()['entries'][0]['drafts'][0]['label'], 'fixture label')
        result=self.bench.audit()
        self.assertFalse(result['complete']);self.assertEqual(result['expectedPreviews'],204)
        self.preview()
        self.assertIn('face/0/0',self.bench.audit()['missing'])  # Metadata alone is not a preview.
