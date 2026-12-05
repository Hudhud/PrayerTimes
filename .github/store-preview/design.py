from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageOps
import shutil
import math

out=Path('release-package')
def font(size):
    return ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf',size)
def color(a,b,t):
    return tuple(round(x+(y-x)*t) for x,y in zip(a,b))
headlines={
  'da': {'today':'Se næste bøn','calendar':'Se månedens bønnetider','settings':'Vælg dine indstillinger'},
  'en': {'today':'See the next prayer','calendar':'Explore the monthly timetable','settings':'Choose your settings'}}
for platform in ('ios','android'):
    platform_dir=out/platform
    if not (platform_dir/'da'/'screenshots').exists(): continue
    width,height=(1320,2868) if platform=='ios' else (1080,1920)
    for language in ('da','en'):
        locale_dir=platform_dir/language
        originals=locale_dir/'screenshots'
        originals.rename(locale_dir/'native-originals')
        target=locale_dir/'upload-ready'
        target.mkdir()
        thumbs=[]
        for num,screen in enumerate(('today','calendar','settings'),1):
            src=locale_dir/'native-originals'/(screen+'.png')
            shot=Image.open(src).convert('RGB')
            assert shot.size==(width,height)
            title=headlines[language][screen]
            if platform=='ios' and screen=='settings':
                title='Hvornår begynder bønnen?' if language=='da' else 'When does prayer begin?'
            # Feature the intact native screen; the surrounding canvas carries the headline.
            bg=Image.new('RGB',(width,height)); pen=ImageDraw.Draw(bg)
            for y in range(height):
                t=min(y/(height*.8),1)
                pen.line((0,y,width,y),fill=color((47,44,40),(21,26,29),t))
            image_height=round(height*.873)
            image_width=round(width*image_height/height)
            left=(width-image_width)//2
            top=height-round(height*.014)-image_height
            headline_size=round(width*.055)
            f=font(headline_size)
            while pen.textlength(title,font=f)>width-2*left:
                headline_size-=1;f=font(headline_size)
            pen.rounded_rectangle((left,round(top*.22),left+round(width*.067),round(top*.22)+max(4,width//200)),radius=3,fill='#F5CE78')
            pen.text((left,round(top*.56)),title,font=f,anchor='lm',fill='#FFF4DE',stroke_width=0)
            pen.rounded_rectangle((left-2,top-2,left+image_width+1,top+image_height+1),radius=3,fill='#797268')
            bg.paste(shot.resize((image_width,image_height),Image.Resampling.LANCZOS),(left,top))
            name=f'{num:02d}-{screen}-{platform}-{language}-{width}x{height}.png'
            bg.save(target/name,optimize=True)
            assert (target/name).stat().st_size<=8_000_000
            print(name, title, 'native screen scale', round(image_height/height,3))
            thumb=bg.copy();thumb.thumbnail((264,574),Image.Resampling.LANCZOS);thumbs.append(thumb)
        tw,th=thumbs[0].size
        sheet=Image.new('RGB',(3*tw+4*18,th+36),'#EDE9E0')
        for ix,thumb in enumerate(thumbs):sheet.paste(thumb,(18+ix*(tw+18),18))
        sheet.save(platform_dir/f'preview-{language}.jpg',quality=88,optimize=True)
