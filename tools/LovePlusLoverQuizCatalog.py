"""Stage original static quiz questions and original 937 script routes.

Text is extracted from the installed game/translation resources, never invented.
Dynamic relationship questions in categories5..8 are intentionally not flattened.
"""
from pathlib import Path
import hashlib
import json
import struct
from tools.LovePlusDreamGalleryCatalog import ROOT, CODE_HASH
from tools.LovePlusFriendGalleryEvidence import MainText
from tools.LovePlusScriptDisassembler import Sbn2File, build_scenario_object_ir


def build_catalog(root=ROOT):
    code=(root/'extracted/partition0/exefs/code.bin').read_bytes()
    if hashlib.sha256(code).hexdigest()!=CODE_HASH: raise ValueError('Unknown code.bin')
    path=root/'extracted/patch/SystemData/TextResource/textresource_jpn.trb'
    if not path.exists(): path=root/'extracted/partition0/romfs/SystemData/TextResource/textresource_jpn.trb'
    data=path.read_bytes(); text=MainText(data)
    questions=[]
    for category in range(5):
        table_id=struct.unpack_from('<H',code,0x8A470E-0x100000+category*2)[0]
        table=text.table(table_id)
        for index in range(60):
            ids=struct.unpack_from('<4H',code,0x8A471E-0x100000+category*0x1E0+index*8)
            questions.append(dict(category=category,index=index,text=table[ids[0]],
                answers=[table[i] for i in ids[1:]],textIds=list(ids),tableId=table_id))
    relationship=[]
    for category in range(5,8):
        table=text.table(0x6100+category)
        for index in range(15):
            ids=struct.unpack_from('<4H',code,0x8A471E-0x100000+category*0x1E0+index*8)
            relationship.append(dict(category=category,index=index,text=table[ids[0]],
                answers=[None if i==65535 else table[i] for i in ids[1:]],textIds=list(ids),tableId=0x6100+category))
    return dict(schema='loveplus-lover-quiz-v1',codeSha256=CODE_HASH,
        textSha256=hashlib.sha256(data).hexdigest(),dontKnow=text.table(0x6108)[0],questions=questions,
        relationshipQuestions=relationship,months=text.table(0x103),days=text.table(0x102),
        giftNames=text.table(0x404),receivedGiftNames=text.table(0x40a),spotNames=text.table(0x301),
        firstDateSpots=list(struct.unpack_from('<3h',code,0x8a4708-0x100000)),
        wrongSpotPool=list(struct.unpack_from('<31h',code,0x7c732c-0x100000)),
        rinkoFirstMeeting=[text.table(0x6106)[11],text.table(0x6106)[10]])


def stage(root=ROOT):
    out=root/'unity-assets/content/LovePlusDemo/Runtime/LoverQuiz';out.mkdir(parents=True,exist_ok=True)
    catalog=build_catalog(root);routes=[]
    for girl,owner in enumerate(('t937','k937','a937')):
        bank=Sbn2File.read(root/f'extracted/partition0/romfs/script/bin/script/{owner}.sbin2')
        for index in (12,13,14):
            token=f'{bank.records[index].dispatch_token(0):016x}'
            filename=f'{owner}_{index}'
            (out/(filename+'.json')).write_text(json.dumps(build_scenario_object_ir(bank.objects[index]),ensure_ascii=False,separators=(',',':'))+'\n')
            routes.append(dict(girl=girl,owner=owner,objectIndex=index,token=token,resourcePath='LovePlusDemo/Runtime/LoverQuiz/'+filename))
    catalog['routes']=routes
    (out/'catalog.json').write_text(json.dumps(catalog,ensure_ascii=False,separators=(',',':'))+'\n')
    print(f'Staged {len(catalog["questions"])} original quiz questions, {len(routes)} original routes')
    return catalog

if __name__=='__main__': stage()
