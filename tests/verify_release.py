"""Read the PE/CLI metadata of both real assemblies without loading Windows code."""
import hashlib
import io
import json
from pathlib import Path
import struct
import sys
import zipfile

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT/'installer/assets'
SCHEMAS = [
 'u2 str guid guid guid', 'ResolutionScope str str', 'u4 str str TypeDefOrRef 4 6',
 '4','u2 str blob','6','u4 u2 u2 str blob 8','8','u2 u2 str','2 TypeDefOrRef',
 'MemberRefParent str blob','u2 HasConstant blob','HasCustomAttribute CustomAttributeType blob',
 'HasFieldMarshal blob','u2 HasDeclSecurity blob','u2 u4 2','u4 4','blob','2 20','20',
 'u2 str TypeDefOrRef','2 23','23','u2 str blob','u2 6 HasSemantics',
 '2 MethodDefOrRef MethodDefOrRef','str','blob','u2 MemberForwarded str 26','u4 4',
 'u4 u4','u4','u4 u2 u2 u2 u2 u4 blob str str','u4','u4 u4 u4',
 'u2 u2 u2 u2 u4 blob str str blob','u4 35','u4 u4 u4 35','u4 str blob',
 'u4 u4 str str Implementation','u4 u4 str Implementation','2 2',
 'u2 u2 TypeOrMethodDef str','MethodDefOrRef blob','42 TypeDefOrRef'
]
CODED = {
 'TypeDefOrRef': (2,[2,1,27]), 'HasConstant': (2,[4,8,23]),
 'HasCustomAttribute': (5,[6,4,1,2,8,9,10,0,14,23,20,17,26,27,32,35,38,39,40,42,44,43]),
 'HasFieldMarshal': (1,[4,8]), 'HasDeclSecurity': (2,[2,6,32]),
 'MemberRefParent': (3,[2,1,26,6,27]), 'HasSemantics': (1,[20,23]),
 'MethodDefOrRef': (1,[6,10]), 'MemberForwarded': (1,[4,6]),
 'Implementation': (2,[38,35,39]), 'CustomAttributeType': (3,[6,10]),
 'ResolutionScope': (2,[0,26,35,1]), 'TypeOrMethodDef': (1,[2,6])
}

def check(ok, error):
    if not ok:
        raise ValueError(error)

def u16(b,p): return struct.unpack_from('<H',b,p)[0]
def u32(b,p): return struct.unpack_from('<I',b,p)[0]

class Assembly:
    def __init__(self,b):
        self.b=b
        pe=u32(b,60)
        check(b[:2]==b'MZ' and b[pe:pe+6]==b'PE\x00\x00\x64\x86','Not an x64 PE')
        opt=pe+24
        check(u16(b,opt)==0x20b and u16(b,opt+68)==2,'Not a 64-bit GUI executable')
        self.sections=[]
        for i in range(u16(b,pe+6)):
            pos=opt+u16(b,pe+20)+i*40
            vs,va,size,data=struct.unpack_from('<IIII',b,pos+8)
            self.sections.append((va,size,data))
        self.native=self.offset(u32(b,opt+112+2*8))
        clr_rva=u32(b,opt+112+14*8)
        check(clr_rva!=0,'Missing precompiled CLR assembly; legacy bootstrap rejected')
        clr=self.offset(clr_rva)
        check(u32(b,clr+16)&1 and u32(b,clr+20)>>24==6,'Missing managed entry point')
        md=self.offset(u32(b,clr+8))
        check(b[md:md+4]==b'BSJB','Invalid CLR metadata')
        resources=self.offset(u32(b,clr+24))
        rc_size=u32(b,clr+28)
        start=md+16+u32(b,md+12)
        pos=start+4
        streams={}
        for i in range(u16(b,start+2)):
            off,length=struct.unpack_from('<II',b,pos)
            end=b.index(b'\0',pos+8)
            name=b[pos+8:end].decode('ascii')
            streams[name]=b[md+off:md+off+length]
            pos=(end+4)&~3
        tab=streams.get('#~',streams.get('#-'))
        strings=streams['#Strings']
        def name(index): return strings[index:strings.index(0,index)].decode('utf-8')
        valid=struct.unpack_from('<Q',tab,8)[0]; pos=24
        rows=[0]*64
        for i in range(64):
            if valid>>i&1:
                rows[i]=u32(tab,pos);pos+=4
        def size(kind):
            if kind in ('u2','u4'): return int(kind[1])
            if kind in ('str','guid','blob'):
                return 4 if tab[6]&{'str':1,'guid':2,'blob':4}[kind] else 2
            if kind.isnumeric():return 4 if rows[int(kind)]>=65536 else 2
            bits,tables=CODED[kind]
            return 4 if max(rows[t] for t in tables)>=1<<(16-bits) else 2
        self.refs=[];self.resources={}
        for table,count in enumerate(rows):
            if count==0: continue
            widths=[size(x) for x in SCHEMAS[table].split()]
            stride=sum(widths)
            if table in (6,32,35,40):
                for i in range(count):
                    row=pos+i*stride; fields=[]
                    for w in widths:
                        fields.append(int.from_bytes(tab[row:row+w],'little'));row+=w
                    if table==6 and i+1==(u32(b,clr+20)&0xffffff):
                        check(name(fields[3])=='Main','Unexpected entry point')
                    elif table==32: self.name=name(fields[7])
                    elif table==35: self.refs.append(name(fields[6]))
                    elif table==40:
                        off=fields[0];check(fields[3]==0,'External resource dependency')
                        length=u32(b,resources+off)
                        check(off+4+length<=rc_size,'Invalid resource extent')
                        self.resources[name(fields[2])]=b[resources+off+4:resources+off+4+length]
            pos+=stride*count

    def offset(self,rva):
        for va,size,pos in self.sections:
            if va<=rva<va+size: return pos+rva-va
        raise ValueError('Invalid PE section address')

    def native_resource(self,*ids):
        base=self.native;node=base
        for key in ids:
            count=u16(self.b,node+12)+u16(self.b,node+14)
            children=dict(struct.unpack_from('<II',self.b,node+16+i*8) for i in range(count))
            value=next(iter(children.values())) if key is None else children[key]
            node=base+(value&0x7fffffff)
        rva,size=struct.unpack_from('<II',self.b,node);start=self.offset(rva)
        return self.b[start:start+size]

    def check_icons(self):
        ico=(ASSETS/'logo.ico').read_bytes()
        group=self.native_resource(14,None,None)
        count=u16(ico,4)
        check(u16(group,4)==count,'Icon count')
        for i in range(count):
            off=6+16*i; length,start=struct.unpack_from('<II',ico,off+8)
            icon_id=u16(group,6+14*i+12)
            check(self.native_resource(3,icon_id,None)==ico[start:start+length],'Incorrect executable icon')

def verify(path):
    sys.path.insert(0,str(ROOT))
    from build_release import APP_REFS, SETUP_REFS, DESKTOP_RES, SETUP_RES
    setup=Assembly(path.read_bytes())
    check(setup.name=='5qdPanel.setup','Installer assembly identity')
    with zipfile.ZipFile(io.BytesIO(setup.resources['5qdPanel.Payload.zip'])) as z:
        check(z.testzip() is None,'Corrupt ZIP')
        meta=json.loads(z.read('product.json'))
        expected=json.loads((ROOT/'desktop/product.json').read_text(encoding='utf-8'))
        check({k:meta[k] for k in expected}==expected,'Incorrect product')
        check(set(z.namelist())=={'product.json','app/5qdPanel.exe'} and len(z.infolist())==2,'Unexpected payload')
        data=z.read('app/5qdPanel.exe');f=meta['files']
        check(len(f)==1 and f[0]['path']==meta['entry'] and len(data)==f[0]['size']
              and hashlib.sha256(data).hexdigest()==f[0]['sha256'],'Invalid application digest')
    app=Assembly(data)
    check(app.name=='5qdPanel','Application assembly identity')
    for asm,allowed,res in [(app,APP_REFS,DESKTOP_RES),(setup,SETUP_REFS,SETUP_RES)]:
        check(len(asm.refs)==len(set(n.casefold() for n in asm.refs)) and set(asm.refs)<=set(allowed),'Duplicate or external assembly dependencies: '+str(asm.refs))
        check({'mscorlib','PresentationFramework','PresentationCore','WindowsBase'}<=set(asm.refs),'WPF references missing')
        check(set(asm.resources)==set(res)|({'5qdPanel.Payload.zip'} if asm==setup else set()),'Unexpected managed resources')
        for key,file in res.items(): check(asm.resources[key]==file.read_bytes(),key)
        asm.check_icons()

if __name__=='__main__':
    verify(Path(sys.argv[1]))
    print('PE, CLR identities, resources, icons, references and application hash verified.')
