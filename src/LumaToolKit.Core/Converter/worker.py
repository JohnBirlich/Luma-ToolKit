"""LTK conversion worker. One JSON request on stdin, one staged result."""
import json, os, sys, subprocess, tempfile, shutil, io, warnings
from pathlib import Path
request=json.load(sys.stdin)
paths=list(map(Path,request['inputs']))
src=paths[0]
dst=Path(request['output'])
opt=request['options']
kind=src.suffix.lower()[1:]
fmt=dst.suffix[1:]
quality=max(1,min(100,opt['quality']))
threads=max(1,min(16,opt['threads']))
width=max(0,min(8192,opt['width']))
fps=max(0,min(120,opt['fps']))
images='png jpg jpeg webp bmp tif tiff gif avif heic heif ico tga dds psd'.split()
movies='mp4 mov mkv avi webm flv wmv mpeg ts m4v'.split()
audio='mp3 wav flac aac ogg opus m4a wma aiff'.split()
def ffmpeg(args,output=dst):
    exe=next(Path.cwd().glob('imageio_ffmpeg/binaries/ffmpeg*.exe'))
    cmd=[str(exe),'-nostdin','-v','error','-n','-threads',str(threads),'-protocol_whitelist','file',
         '-format_whitelist','mov,matroska,webm,avi,flv,asf,mpeg,mpegts,mp3,wav,flac,aac,ogg,aiff',
         '-i',str(src),'-map_metadata','-1' if opt['strip'] else '0',*args,'-threads',str(threads),str(output)]
    res=subprocess.run(cmd,stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.PIPE,creationflags=subprocess.CREATE_NO_WINDOW)
    if res.returncode:raise ValueError(res.stderr.decode('utf8','replace')[-350:])
def image_convert():
    from PIL import Image,ImageOps
    if kind in ('heic','heif') or fmt=='heic':
        import pillow_heif
        pillow_heif.register_heif_opener()
    warnings.simplefilter('error',Image.DecompressionBombWarning)
    with Image.open(src) as original:
        im=ImageOps.exif_transpose(original)
        if width and width<im.width:im.thumbnail((width,im.height),Image.Resampling.LANCZOS)
        if fmt in ('jpg','bmp','heic','pdf'):
            bg=Image.new('RGB', im.size, 'white')
            layer=im.convert('RGBA')
            bg.paste(layer,mask=layer.getchannel('A'))
            im=bg
        if fmt=='ico':
            im=ImageOps.pad(im.convert('RGBA'),(256,256),color=(0,0,0,0))
        if opt['strip']:im.info.clear()
        opts={'quality':quality} if fmt in ('jpg','webp','avif','heic') else {}
        if fmt=='png':opts.update(optimize=True)
        im.save(dst,**opts)
def media():
    if fmt in audio:
        return ffmpeg(['-vn','-map','0:a:0']+(['-b:a',str(max(64,quality*3))+'k'] if fmt in ('mp3','m4a','aac','wma') else []))
    filters=[]
    if width:filters.append('scale='+str(max(2,width//2*2))+':-2')
    if fps or fmt=='gif':filters.append('fps='+str(fps or 12))
    args=['-map','0:v:0','-map','0:a:0?']
    if filters:args+=['-vf',','.join(filters)]
    if fmt=='gif':return ffmpeg(['-an']+args[4:])
    if fmt=='webm':return ffmpeg(args+['-c:v','libvpx-vp9','-crf',str(55-quality//2),'-b:v','0','-c:a','libopus'])
    if fmt=='avi':return ffmpeg(args+['-c:v','mpeg4','-q:v','4','-c:a','mp3'])
    if opt['hardware']:
        for codec in ('h264_nvenc','h264_qsv','h264_amf'):
            try:return ffmpeg(args+['-c:v',codec,'-b:v',str(quality*70)+'k','-c:a','aac'])
            except ValueError:dst.unlink(missing_ok=True)
    ffmpeg(args+['-c:v','libx264','-preset','veryfast','-crf',str(40-quality*26//100),'-pix_fmt','yuv420p','-c:a','aac'])
def pdf_work():
    import pymupdf as pdf
    if kind=='pdf':
        with pdf.open(src) as doc:
            if fmt in ('png','jpg'):
                page=doc[0]
                scale=min(4,(width or 1440)/max(page.rect.width,1))
                if page.rect.height*scale>16000:raise ValueError('Page dimensions')
                page.get_pixmap(matrix=pdf.Matrix(scale,scale)).save(dst)
                return
            if fmt=='pdf':
                for path in paths[1:]:
                    with pdf.open(path) as other:doc.insert_pdf(other)
                if opt['strip']:doc.set_metadata({})
                doc.save(dst,garbage=4,deflate=True,clean=True)
                return
            return save_text('\n\n'.join(p.get_text() for p in doc))
    with pdf.open() as doc:
        from PIL import Image,ImageOps
        for path in paths:
            import pillow_heif
            pillow_heif.register_heif_opener()
            with Image.open(path) as im:
                im=ImageOps.exif_transpose(im).convert('RGB')
                data=io.BytesIO()
                im.save(data,'JPEG',quality=quality)
                page=doc.new_page(width=595,height=842)
                page.insert_image(page.rect,stream=data.getvalue())
        doc.save(dst,deflate=True)

def save_text(text):
    if fmt in ('fb2','epub'):return book_write(text)
    import html
    if fmt=='txt':dst.write_text(text,'utf-8')
    elif fmt=='html':
        dst.write_text('<!doctype html><meta charset="utf-8"><pre>'+html.escape(text)+'</pre>','utf-8')
    elif fmt=='docx':
        import docx
        doc=docx.Document()
        for line in text.splitlines():doc.add_paragraph(line)
        doc.save(dst)
    elif fmt=='pdf':
        import pymupdf as pdf
        from textwrap import wrap
        font=Path(os.environ['SystemRoot'])/'Fonts/arial.ttf'
        with pdf.open() as doc:
            y=900
            for line in text.splitlines() or ['']:
                for part in wrap(line,75) or ['']:
                    if y>792:
                        page=doc.new_page()
                        page.insert_font(fontname='ltk',fontfile=str(font));y=45
                    page.insert_text((36,y),part,fontsize=10,fontname='ltk')
                    y+=15
            doc.save(dst,deflate=True)
    else: raise ValueError(fmt)

def text_doc():
    if kind=='docx':
        import docx
        doc=docx.Document(src)
        text='\n'.join(p.text for p in doc.paragraphs)
        for tbl in doc.tables:
            text+='\n'+'\n'.join('\t'.join(c.text for c in r.cells) for r in tbl.rows)
    else:
        text=src.read_text('utf-8-sig')
        if kind=='md':
            from markdown_it import MarkdownIt
            text=MarkdownIt('commonmark',{'html':False}).render(text)
        if kind in ('html','htm','md'):
            from bs4 import BeautifulSoup
            text=BeautifulSoup(text,'html.parser').get_text('\n',strip=True)
    save_text(text)

def structured():
    import csv,yaml
    if kind=='json':value=json.loads(src.read_text('utf-8-sig'))
    elif kind in ('yaml','yml'):value=yaml.safe_load(src.read_text('utf-8-sig'))
    elif kind=='xml':
        from defusedxml.ElementTree import parse
        def tree(e):
            return dict(tag=e.tag,attributes=e.attrib,text=e.text,tail=e.tail,children=[tree(x) for x in e])
        value=tree(parse(src).getroot())
    else:
        if kind=='xls':
            import xlrd
            book=xlrd.open_workbook(str(src),on_demand=True)
            try:
                sheet=book.sheet_by_index(0)
                rows=[sheet.row_values(i) for i in range(sheet.nrows)]
            finally:book.release_resources()
        elif kind=='xlsx':
            import openpyxl
            book=openpyxl.load_workbook(src,read_only=True,data_only=True,keep_links=False)
            try:rows=[list(r) for r in book.active.values]
            finally:book.close()
        else:
            with src.open(encoding='utf-8-sig',newline='') as f:rows=list(csv.reader(f,delimiter=',' if kind=='csv' else '\t'))
        if not rows:raise ValueError('Empty table')
        if fmt=='json' and len(set(rows[0]))!=len(rows[0]):raise ValueError('Duplicate column names')
        if fmt=='json' and any(len(r)!=len(rows[0]) for r in rows):raise ValueError('Column count')
        value=[dict(zip(rows[0],r)) for r in rows[1:]]
    if fmt=='json':dst.write_text(json.dumps(value,ensure_ascii=False,indent=2,default=str),'utf-8')
    elif fmt=='yaml':dst.write_text(yaml.safe_dump(value,allow_unicode=True,sort_keys=False),'utf-8')
    elif fmt=='xml':
        from xml.etree import ElementTree as et
        def convert(x):
            if isinstance(x,dict) and set(x)=={'tag','attributes','text','tail','children'}:
                import re
                if any(not re.fullmatch(r'(\{[^{}]*\})?[\w.-]+',s) for s in [x['tag'],*x['attributes']]):raise ValueError('XML name')
                e=et.Element(x['tag'],x['attributes']);e.text=x['text'];e.tail=x['tail']
                for child in x['children']:e.append(convert(child))
            else:
                e=et.Element('value')
                if isinstance(x,(list,dict)):
                    for k,v in (x.items() if isinstance(x,dict) else enumerate(x)):
                        c=convert(v);c.set('key',str(k));e.append(c)
                else:e.text=str(x)
            return e
        et.ElementTree(convert(value)).write(dst,encoding='utf-8',xml_declaration=True)
    else:
        if kind=='json':
            if not isinstance(value,list) or not value or not all(isinstance(r,dict) for r in value):raise ValueError('JSON array of objects required')
            keys=list(dict.fromkeys(k for row in value for k in row))
            rows=[keys]+[[r.get(k,'') for k in keys] for r in value]
        if fmt=='xls':
            import xlwt
            book=xlwt.Workbook();sheet=book.add_sheet('Sheet1')
            for i,row in enumerate(rows):
                for j,v in enumerate(row):sheet.write(i,j,v)
            book.save(str(dst))
        elif fmt=='xlsx':
            from openpyxl import Workbook
            from openpyxl.cell import WriteOnlyCell
            book=Workbook(write_only=True);sheet=book.create_sheet()
            def cell(v):
                c=WriteOnlyCell(sheet,value=v)
                if isinstance(v,str):c.data_type='s'
                return c
            for row in rows:sheet.append([cell(v) for v in row])
            book.save(dst)
        else:
            def safe(v):return "'"+v if isinstance(v,str) and v.lstrip().startswith(('=','+','-','@')) else v
            with dst.open('w',encoding='utf-8-sig',newline='') as f:
                writer=csv.writer(f,delimiter=',' if fmt=='csv' else '\t')
                for r in rows:writer.writerow([safe(v) for v in r])

def archive():
    import tarfile,zipfile,contextlib
    from pathlib import PureWindowsPath
    used=set()
    with contextlib.ExitStack() as stack:
        if fmt=='zip':out=stack.enter_context(zipfile.ZipFile(dst,'x',zipfile.ZIP_DEFLATED))
        elif fmt=='7z':
            import py7zr
            out=stack.enter_context(py7zr.SevenZipFile(dst,'w'))
        else:out=stack.enter_context(tarfile.open(dst,'w:gz' if fmt=='tgz' else 'w'))
        total=0
        def put(name,s,amount):
            nonlocal total
            p=PureWindowsPath(name)
            if p.anchor or '..' in p.parts or ':' in name or not p.name or p.as_posix().casefold() in used:raise ValueError('Invalid or duplicate archive member')
            used.add(p.as_posix().casefold())
            total+=amount
            if total>2**30 or len(used)>10000:raise ValueError('Archive limit 1 GiB / 10000 entries')
            if fmt=='zip':
                with out.open(p.as_posix(),'w') as w:shutil.copyfileobj(s,w)
            elif fmt=='7z':
                if amount>128*1024**2:raise ValueError('7z entry limit 128 MiB')
                out.writestr(s.read(),p.as_posix())
            else:
                info=tarfile.TarInfo(p.as_posix());info.size=amount
                out.addfile(info,s)
        if kind=='zip':
            with zipfile.ZipFile(src) as z:
                for m in z.infolist():
                    if not m.is_dir():
                        with z.open(m) as s:put(m.filename,s,m.file_size)
        elif kind in ('tar','tgz'):
            with tarfile.open(src) as z:
                for m in z:
                    if m.isfile():
                        with z.extractfile(m) as s:put(m.name,s,m.size)
                    elif not m.isdir():raise ValueError('Only regular files supported')
        else:
            for path in paths:
                with path.open('rb') as s:put(path.name,s,path.stat().st_size)
    if not used:raise ValueError('Empty archive')

def ocr():
    import tesserocr,pillow_heif
    from PIL import Image,ImageOps
    pillow_heif.register_heif_opener()
    lang={'en':'eng','ru':'rus'}.get(opt['language'],'rus+eng')
    with Image.open(src) as im:
        im=ImageOps.exif_transpose(im).convert('RGB')
        result=tesserocr.image_to_text(im,lang=lang,path=str(Path.cwd())).strip()
    if not result:raise ValueError('OCR · No text')
    dst.write_text(result,'utf8')

def speech():
    import wave,tarfile,numpy as np,sherpa_onnx
    names=['tiny-encoder.int8.onnx','tiny-decoder.int8.onnx','tiny-tokens.txt']
    if not all(Path(x).exists() for x in names):
        with tarfile.open('tiny.tar.bz2') as z:
            for m in z:
                if m.isfile() and Path(m.name).name in names:
                    target=Path(Path(m.name).name)
                    temporary=target.with_suffix('.partial')
                    temporary.write_bytes(z.extractfile(m).read())
                    temporary.replace(target)
    lang=opt['language']
    engine=sherpa_onnx.OfflineRecognizer.from_whisper(encoder=names[0],decoder=names[1],tokens=names[2],
        language='' if lang=='auto' else lang,num_threads=threads)
    wav=Path.cwd()/'speech.wav'
    wav.unlink(missing_ok=True)
    try:
        ffmpeg(['-vn','-ar','16000','-ac','1','-c:a','pcm_s16le'],wav)
        with wave.open(str(wav),'rb') as f, dst.open('w',encoding='utf8') as out:
            while data:=f.readframes(16000*25):
                stream=engine.create_stream()
                stream.accept_waveform(16000,np.frombuffer(data,dtype=np.int16).astype(np.float32)/32768.)
                engine.decode_stream(stream)
                if stream.result.text.strip():print(stream.result.text.strip(),file=out)
    finally:wav.unlink(missing_ok=True)

def book_read():
    import zipfile,posixpath
    from defusedxml.ElementTree import fromstring
    if kind=='fb2':
        root=fromstring(src.read_bytes())
        return '\n'.join(''.join(p.itertext()) for p in root.findall('.//{*}body//{*}p'))
    with zipfile.ZipFile(src) as z:
        if sum(x.file_size for x in z.infolist())>256*1024**2:raise ValueError('EPUB limit 256 MiB')
        opf=fromstring(z.read('META-INF/container.xml')).find('.//{*}rootfile').attrib['full-path']
        tree=fromstring(z.read(opf))
        files={x.get('id'):x.get('href') for x in tree.findall('.//{*}manifest/{*}item')}
        from bs4 import BeautifulSoup
        from urllib.parse import unquote
        parts=[]
        for item in tree.findall('.//{*}spine/{*}itemref'):
            name=posixpath.normpath(posixpath.join(posixpath.dirname(opf),unquote(files[item.get('idref')])))
            body=BeautifulSoup(z.read(name).decode('utf-8-sig'),'html.parser')
            parts.append((body.body or body).get_text('\n',strip=True))
        return '\n'.join(parts)

def book_write(text):
    import zipfile,html,uuid
    name=html.escape(src.stem)
    body=''.join('<p>'+html.escape(line)+'</p>' for line in text.splitlines())
    uid='urn:uuid:'+str(uuid.uuid4())
    if fmt=='fb2':
        dst.write_text(f'<?xml version="1.0" encoding="UTF-8"?><FictionBook xmlns="http://www.gribuser.ru/xml/fictionbook/2.0"><description><title-info><genre>other</genre><author><nickname>LTK</nickname></author><book-title>{name}</book-title><lang>und</lang></title-info><document-info><author><nickname>LTK</nickname></author><date>unknown</date><id>{uid}</id><version>1.0</version></document-info></description><body><section>{body}</section></body></FictionBook>','utf8')
        return
    with zipfile.ZipFile(dst,'x') as z:
        z.writestr('mimetype','application/epub+zip')
        z.writestr('META-INF/container.xml','<container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="package.opf" media-type="application/oebps-package+xml"/></rootfiles></container>')
        z.writestr('package.opf',f'<package xmlns="http://www.idpf.org/2007/opf" version="2.0" unique-identifier="uid"><metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:identifier id="uid">{uid}</dc:identifier><dc:title>{name}</dc:title><dc:language>und</dc:language></metadata><manifest><item id="c" href="content.xhtml" media-type="application/xhtml+xml"/><item id="toc" href="toc.ncx" media-type="application/x-dtbncx+xml"/></manifest><spine toc="toc"><itemref idref="c"/></spine></package>')
        z.writestr('toc.ncx',f'<ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1"><head><meta name="dtb:uid" content="{uid}"/></head><docTitle><text>{name}</text></docTitle><navMap><navPoint id="one" playOrder="1"><navLabel><text>{name}</text></navLabel><content src="content.xhtml"/></navPoint></navMap></ncx>')
        z.writestr('content.xhtml',f'<html xmlns="http://www.w3.org/1999/xhtml"><head><title>{name}</title></head><body>{body}</body></html>',zipfile.ZIP_DEFLATED)

def mesh():
    import trimesh
    from trimesh.resolvers import ZipResolver
    if src.stat().st_size>256*1024**2:raise ValueError('Mesh limit 256 MiB')
    with io.BytesIO(src.read_bytes()) as data:
        scene=trimesh.load_scene(data,file_type=kind,resolver=ZipResolver({}),allow_remote=False,skip_materials=True)
    obj=scene.to_mesh()
    if not len(obj.faces):raise ValueError('No triangles')
    obj.export(str(dst),file_type=fmt)

def font():
    from fontTools.ttLib import TTFont
    with TTFont(src) as f:
        if 'OS/2' in f and (f['OS/2'].fsType & 2):raise ValueError('Restricted font')
        if fmt in ('ttf','otf') and ((fmt=='ttf') != ('glyf' in f)):
            raise ValueError('Choose TTF for TrueType or OTF for CFF')
        f.flavor=fmt if fmt in ('woff','woff2') else None
        f.save(dst)

def disk():
    import struct,time,uuid
    length=src.stat().st_size
    with src.open('rb') as s,dst.open('xb') as out:
        if kind=='vhd':
            if length<1024 or length%512:raise ValueError('Invalid VHD size')
            s.seek(-512,2);footer=bytearray(s.read())
            checksum=struct.unpack_from('>I',footer,64)[0]
            footer[64:68]=bytes(4)
            if (footer[:8]!=b'conectix' or struct.unpack_from('>I',footer,60)[0]!=2 or
                checksum!=(~sum(footer)&0xffffffff) or struct.unpack_from('>Q',footer,48)[0]!=length-512):
                raise ValueError('Only valid fixed-size VHD supported')
            s.seek(0)
            left=length-512
            while left:
                chunk=s.read(min(1048576,left))
                if not chunk:raise ValueError('Truncated image')
                out.write(chunk);left-=len(chunk)
            return
        if not length or length%512 or length>2040*1024**3:raise ValueError('512-byte sectors required, maximum 2040 GiB')
        sectors=min(length//512,65535*16*255)
        if sectors>=65535*16*63:heads,spt=16,255
        else:
            spt=17
            heads=max(4,((sectors//spt)+1023)//1024)
            if heads>16 or sectors//spt>=heads*1024:heads,spt=16,31
            if sectors//spt>=heads*1024:heads,spt=16,63
        cylinders=sectors//(heads*spt)
        footer=bytearray(512)
        struct.pack_into('>8sIIQI4sI4sQQHBBII16s',footer,0,b'conectix',2,65536,2**64-1,int(time.time())-946684800,
            b'LTK5',65536,b'Wi2k',length,length,cylinders,heads,spt,2,0,uuid.uuid4().bytes)
        struct.pack_into('>I',footer,64,~sum(footer)&0xffffffff)
        shutil.copyfileobj(s,out)
        if out.tell()!=length:raise ValueError('Image changed')
        out.write(footer)

def iso():
    import pycdlib,zipfile,contextlib
    from pathlib import PureWindowsPath
    cd=pycdlib.PyCdlib()
    if kind=='zip':
        with zipfile.ZipFile(src) as z,contextlib.ExitStack() as stack:
            cd.new(interchange_level=3,joliet=3,vol_ident='LUMA')
            stack.callback(cd.close)
            folders={'':''}
            if len(z.infolist())>5000 or sum(x.file_size for x in z.infolist())>512*1024**2:raise ValueError('ISO limit 512 MiB / 5000 entries')
            for i,x in enumerate(z.infolist()):
                name=PureWindowsPath(x.filename)
                if name.anchor or '..' in name.parts or ':' in x.filename:raise ValueError('Relative paths only')
                folder=''
                for part in name.parts[:-1]:
                    prev=folder;folder+='/'+part
                    if folder not in folders:
                        folders[folder]=folders[prev]+'/D'+str(len(folders))
                        cd.add_directory(iso_path=folders[folder],joliet_path=folder)
                if not x.is_dir():
                    cd.add_fp(io.BytesIO(z.read(x)),x.file_size,iso_path=folders[folder]+'/F'+str(i)+';1',joliet_path=folder+'/'+name.name)
            cd.write(str(dst))
    else:
        cd.open(str(src))
        try:
            pathkey='joliet_path' if cd.has_joliet() else 'iso_path'
            total=count=0
            with zipfile.ZipFile(dst,'x',zipfile.ZIP_DEFLATED) as z:
                for folder,dirs,files in cd.walk(**{pathkey:'/'}):
                    for name in files:
                        full=folder.rstrip('/')+'/'+name
                        path=full.lstrip('/').removesuffix(';1')
                        if '..' in PureWindowsPath(path).parts or ':' in path or '\\' in path:raise ValueError('Invalid path')
                        params={pathkey:full}
                        total+=cd.get_record(**params).data_length;count+=1
                        if total>1024**3 or count>10000:raise ValueError('ISO limit 1 GiB / 10000 entries')
                        with z.open(path,'w') as stream:cd.get_file_from_iso_fp(stream,**params)
        finally:cd.close()

def pdf_split():
    import pymupdf as pdf,zipfile
    with pdf.open(src) as doc,zipfile.ZipFile(dst,'x',zipfile.ZIP_DEFLATED) as z:
        if len(doc)>2000:raise ValueError('2000 page limit')
        for i in range(len(doc)):
            with pdf.open() as part:
                part.insert_pdf(doc,from_page=i,to_page=i)
                z.writestr(f'page-{i+1:04}.pdf',part.tobytes(garbage=4,deflate=True))

def frames():
    import zipfile
    with tempfile.TemporaryDirectory(dir=Path.cwd()) as temp,zipfile.ZipFile(dst,'x',zipfile.ZIP_STORED) as z:
        pattern=Path(temp)/'frame-%04d.jpg'
        ffmpeg(['-an','-vf',f'fps={fps or 1},scale={min(width or 1280,1920)}:-2','-frames:v','500','-q:v','4'],pattern)
        files=sorted(Path(temp).glob('*.jpg'))
        if not files:raise ValueError('No frames')
        for path in files:z.write(path,path.name)

def legacy_doc():
    import olefile,struct,re
    with olefile.OleFileIO(str(src)) as doc:
        word=doc.openstream('WordDocument').read()
        if word[:2]!=b'\xec\xa5' or struct.unpack_from('<H',word,2)[0]<193:
            raise ValueError('Word 97–2003 required')
        flags=struct.unpack_from('<H',word,10)[0]
        if flags & 0x8100:raise ValueError('Protected document')
        table=doc.openstream('1Table' if flags&512 else '0Table').read()
        off,size=struct.unpack_from('<II',word,418)
        limit=struct.unpack_from('<I',word,76)[0]
        if limit>16000000:raise ValueError('DOC length')
        clx=table[off:off+size]
        pos=0
        while clx[pos]==1:pos+=3+struct.unpack_from('<H',clx,pos+1)[0]
        if clx[pos]!=2:raise ValueError('DOC piece table')
        count=(struct.unpack_from('<I',clx,pos+1)[0]-4)//12
        if not 0<count<1000000:raise ValueError('DOC piece count')
        base=pos+5
        chunks=[]
        codec='cp1251' if struct.unpack_from('<H',word,6)[0]&1023==25 else 'cp1252'
        expected=0
        for i in range(count):
            start,end=struct.unpack_from('<II',clx,base+4*i)
            if start>=limit:break
            if end<start or start!=expected:raise ValueError('DOC character offsets')
            expected=end
            fc=struct.unpack_from('<I',clx,base+4*(count+1)+8*i+2)[0]
            compressed=bool(fc&0x40000000)
            offset=(fc&0x3fffffff)//(2 if compressed else 1)
            length=(min(limit,end)-start)*(1 if compressed else 2)
            if offset+length>len(word):raise ValueError('Truncated DOC')
            chunks.append(word[offset:offset+length].decode(codec if compressed else 'utf-16le',errors='replace'))
        text=re.sub('[\x00-\x08\x0b\x0c\x0e-\x1f]','', ''.join(chunks).replace('\x07','\t').replace('\r','\n'))
        if not text.strip():raise ValueError('Empty DOC')
        return save_text(text)

def mobi_read():
    import struct
    from bs4 import BeautifulSoup
    if src.stat().st_size>128*1024**2:raise ValueError('MOBI limit')
    b=src.read_bytes()
    if b[60:68]!=b'BOOKMOBI':raise ValueError('MOBI header')
    count=struct.unpack_from('>H',b,76)[0]
    offsets=[struct.unpack_from('>I',b,78+8*i)[0] for i in range(count)]+[len(b)]
    if not all(lo<hi for lo,hi in zip(offsets,offsets[1:])):raise ValueError('MOBI offsets')
    head=b[offsets[0]:offsets[1]]
    comp,size,num,lock=struct.unpack_from('>H2xIH2xH',head,0)
    if lock:raise ValueError('Protected book')
    if not 0<num<count or comp not in (1,2) or not 0<size<=64*1024**2:raise ValueError('PalmDOC with plain text or LZ77 required')
    if head[16:20]!=b'MOBI':raise ValueError('MOBI header')
    encoding=struct.unpack_from('>I',head,28)[0]
    flags=struct.unpack_from('>H',head,242)[0] if struct.unpack_from('>I',head,20)[0]>=228 else 0
    data=bytearray()
    for i in range(1,num+1):
        block=b[offsets[i]:offsets[i+1]]
        for x in range(1,16):
            if flags&(1<<x):
                n=0
                for c in block[-4:]:n=(0 if c&128 else n)*128+(c&127)
                if not n or n>len(block):raise ValueError('MOBI trailer')
                block=block[:-n]
        if flags&1:block=block[:-(1+(block[-1]&3))]
        if comp==1:data.extend(block)
        else:
            out=bytearray()
            it=iter(block)
            for x in it:
                if x==0 or 9<=x<=127:out.append(x)
                elif x<9:out.extend(next(it) for _ in range(x))
                elif x>=192:out.extend((32,x^128))
                else:
                    pair=(x<<8)|next(it);distance=(pair>>3)&2047
                    if not distance or distance>len(out):raise ValueError('MOBI back reference')
                    for _ in range((pair&7)+3):out.append(out[-distance])
                if len(out)>65536:raise ValueError('MOBI record')
            data.extend(out)
        if len(data)>size+65536:raise ValueError('MOBI length')
    if len(data)<size:raise ValueError('Truncated MOBI')
    text=BeautifulSoup(data[:size].decode({65001:'utf8',1252:'cp1252'}[encoding]),'html.parser').get_text('\n',strip=True)
    return save_text(text)

def rar_to_zip():
    import zipfile,tarfile
    from pathlib import PureWindowsPath
    tar=Path(os.environ['SystemRoot'])/'System32/tar.exe'
    with subprocess.Popen([str(tar),'-cf','-','@'+str(src)],stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,
            stderr=subprocess.DEVNULL,creationflags=subprocess.CREATE_NO_WINDOW) as proc:
        try:
            used=set();total=0
            with tarfile.open(fileobj=proc.stdout,mode='r|') as archive, zipfile.ZipFile(dst,'x',zipfile.ZIP_DEFLATED) as z:
                for m in archive:
                    p=PureWindowsPath(m.name)
                    if m.isdir():continue
                    if not m.isfile() or p.anchor or ':' in m.name or '..' in p.parts or p in used:
                        raise ValueError('Only regular relative files without links are supported')
                    used.add(p);total+=m.size
                    if total>1024**3 or len(used)>10000:raise ValueError('RAR limit')
                    with archive.extractfile(m) as r,z.open(p.as_posix(),'w') as w:shutil.copyfileobj(r,w)
            while proc.stdout.read(65536):pass
            if proc.wait()!=0 or not used:raise ValueError('Windows tar could not decode RAR')
        finally:
            if proc.poll() is None:proc.kill()

def fbx():
    import assimp_py as a,numpy as np,trimesh
    if src.stat().st_size>256*1024**2:raise ValueError('FBX limit')
    scene=a.import_file(str(src),a.Process_Triangulate|a.Process_PreTransformVertices|a.Process_SortByPType)
    parts=[trimesh.Trimesh(np.asarray(m.vertices).reshape(-1,3),np.asarray(m.indices).reshape(-1,3),process=False)
           for m in scene.meshes if m.num_indices and m.num_indices==m.num_faces*3]
    if not parts:raise ValueError('No triangles')
    trimesh.util.concatenate(parts).export(str(dst),file_type=fmt)

def virtual_image():
    import struct,uuid
    from dissect.hypervisor.disk import vmdk,vhdx,qcow2
    from dissect.hypervisor.disk import c_vhdx as ids
    MiB=1<<20
    cap=128*1024*MiB
    def padded(x,n):return (x+n-1)//n*n
    with src.open('rb') as raw,dst.open('xb') as out:
        if kind in ('qcow2','vhdx','vmdk'):
            # No filename or path available for secondary extents or parent disks.
            class Reader:
                read,seek,tell=raw.read,raw.seek,raw.tell
            stream=Reader()
            if kind=='vmdk':
                if raw.read(4)!=b'KDMV':raise ValueError('Single sparse VMDK only')
                raw.seek(0)
                data=vmdk.VMDK(stream)
            elif kind=='vhdx':
                data=vhdx.VHDX(stream)
                if any(data.header.log_guid):raise ValueError('VHDX requires log replay')
            else:
                q=qcow2.QCow2(stream)
                if q.header.crypt_method or q.header.backing_file_offset or q.needs_data_file:raise ValueError('Standalone unencrypted QCOW2 required')
                data=q.open()
            if not 0<data.size<=cap:raise ValueError('Disk size limit 128 GiB')
            if shutil.disk_usage(dst.parent).free<data.size+MiB:raise ValueError('Disk space')
            left=data.size
            while left:
                chunk=data.read(min(MiB,left))
                if not chunk:raise ValueError('Truncated disk')
                out.write(chunk);left-=len(chunk)
            return
        size=src.stat().st_size
        if not 0<size<=cap or size%512:raise ValueError('512-byte sectors, maximum 128 GiB')
        if shutil.disk_usage(dst.parent).free<size+128*MiB:raise ValueError('Disk space')
        def write(pos,data):
            out.seek(pos);out.write(data)
        if fmt=='qcow2':
            cluster=65536
            n=padded(size,cluster)//cluster
            tables=(n+8191)//8192
            refs=(n+tables+3+32767)//32768
            while refs*32768<n+tables+3+refs:refs+=1
            base=3+refs+tables
            write(0,struct.pack('>IIQIIQIIQQIIQ',0x514649fb,2,0,0,16,size,0,tables,cluster,2*cluster,1,0,0))
            def mapping(index,num):
                return b''.join(struct.pack('>Q',1<<63|(index+i)*cluster) for i in range(num))
            write(cluster,mapping(3+refs,tables))
            write(cluster*2,b''.join(struct.pack('>Q',(3+i)*cluster) for i in range(refs)))
            write(cluster*3,b'\x00\x01'*(n+base))
            write(cluster*(3+refs),mapping(base,n))
            offset=base*cluster
            length=cluster*n
        elif fmt=='vmdk':
            grain=128
            sectors=size//512
            n=(sectors+grain-1)//grain
            tables=(n+511)//512
            gd=21
            gt=gd+padded(tables*4,512)//512
            first=padded(gt+tables*4,grain)
            header=struct.pack('<4sIIQQQQIQQQ5BH',b'KDMV',1,1,sectors,grain,1,20,512,0,gd,first,0,10,32,13,10,0)
            write(0,header)
            label=request.get('finalName',dst.name)
            desc=f'# Disk DescriptorFile\nversion=1\nencoding="UTF-8"\nCID=1234abcd\nparentCID=ffffffff\ncreateType="monolithicSparse"\n\nRW {sectors} SPARSE "{label}"\n\nddb.adapterType = "lsilogic"\nddb.geometry.cylinders = "{max(1,sectors//16065)}"\nddb.geometry.heads = "255"\nddb.geometry.sectors = "63"\n'
            write(512,desc.encode())
            write(gd*512,b''.join(struct.pack('<I',gt+4*i) for i in range(tables)))
            write(gt*512,b''.join(struct.pack('<I',first+grain*i) for i in range(n)))
            offset=first*512;length=grain*n*512
        else:
            def crc(b):
                c=0xffffffff
                for x in b:
                    c^=x
                    for _ in range(8):c=(c>>1)^(0x82f63b78 if c&1 else 0)
                return c^0xffffffff
            def signed(buf):
                struct.pack_into('<I',buf,4,crc(buf))
                return buf
            block=2*MiB
            blocks=padded(size,block)//block
            write(0,b'vhdxfile'+'LTK'.encode('utf-16le'))
            fileid=uuid.uuid4().bytes_le;dataid=uuid.uuid4().bytes_le
            for seq in [1,2]:
                h=bytearray(4096)
                struct.pack_into('<4sIQ16s16s16sHHIQ',h,0,b'head',0,seq,fileid,dataid,bytes(16),0,1,MiB,MiB)
                write(seq*65536,signed(h))
            r=bytearray(65536)
            struct.pack_into('<4sIII',r,0,b'regi',0,2,0)
            for i,g in enumerate([ids.METADATA_REGION_GUID,ids.BAT_REGION_GUID]):
                struct.pack_into('<16sQII',r,16+32*i,g.bytes_le,(2+i)*MiB,MiB,1)
            write(3*65536,signed(r));write(4*65536,r)
            m=bytearray(MiB)
            struct.pack_into('<8sHH',m,0,b'metadata',0,5)
            entries=[(ids.FILE_PARAMETERS_GUID,struct.pack('<II',block,1)),(ids.VIRTUAL_DISK_SIZE_GUID,struct.pack('<Q',size)),(ids.VIRTUAL_DISK_ID_GUID,uuid.uuid4().bytes_le),(ids.LOGICAL_SECTOR_SIZE_GUID,struct.pack('<I',512)),(ids.PHYSICAL_SECTOR_SIZE_GUID,struct.pack('<I',4096))]
            for i,(g,value) in enumerate(entries):
                pos=65536+32*i
                struct.pack_into('<16sIIII',m,32+i*32,g.bytes_le,pos,len(value),6 if i else 4,0)
                m[pos:pos+len(value)]=value
            write(2*MiB,m)
            for i in range(blocks):write(3*MiB+8*(i+i//2048),struct.pack('<Q',4*MiB+block*i+6))
            offset=4*MiB;length=blocks*block
        out.seek(offset);shutil.copyfileobj(raw,out)
        if out.tell()!=offset+size:raise ValueError('Disk changed')
        if length>size:out.write(bytes(length-size))

def main():
    # dispatch
    if kind=='doc':return legacy_doc()
    if kind=='rar':return rar_to_zip()
    if kind=='mobi':return mobi_read()
    if kind=='fbx':return fbx()
    if kind=='xls':return structured()
    if kind in ('qcow2','vhdx','vmdk') or fmt in ('qcow2','vhdx','vmdk'):return virtual_image()
    if opt['mode']=='pack':return archive()
    if opt['mode']=='split':return pdf_split()
    if opt['mode']=='frames':return frames()
    if kind in ('obj','ply','stl','glb','off'):return mesh()
    if kind in ('ttf','otf','woff','woff2'):return font()
    if kind in ('img','raw','vhd'):return disk()
    if kind=='iso' or fmt=='iso':return iso()
    if kind in images and fmt=='txt':return ocr()
    if kind in movies+audio and fmt=='txt':return speech()
    if kind in ('epub','fb2'):return save_text(book_read())
    if fmt in ('zip','tar','tgz','7z'):return archive()
    if kind=='pdf' or (kind in images and fmt=='pdf'):return pdf_work()
    if kind in ('txt','md','htm','html','docx'):return text_doc()
    if kind in ('json','xml','yaml','yml','csv','tsv','xlsx'):return structured()
    if kind in images:return image_convert()
    if kind in audio+movies:return media()
    raise ValueError('Unsupported input')
try:main()
except Exception as error:
    print(str(error) or type(error).__name__,file=sys.stderr)
    sys.exit(1)
