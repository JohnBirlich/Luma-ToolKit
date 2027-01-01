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
def main():
    # dispatch
    if kind in images:return image_convert()
    if kind in audio+movies:return media()
    raise ValueError('Unsupported input')
try:main()
except Exception as error:
    print(str(error) or type(error).__name__,file=sys.stderr)
    sys.exit(1)
