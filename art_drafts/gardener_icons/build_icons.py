"""Native 16px pixel artwork. Run from any directory; requires Pillow."""
from pathlib import Path
import json
import re
import xml.etree.ElementTree as ET
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).resolve().parent
ROOT = OUT.parent.parent
WHITE = '#F2EFE9'
ITEMS = []

def icon(key, name, group, motif, rows):
    rows = rows.strip().split()
    assert len(rows) <= 14 and all(len(r) <= 14 and set(r) <= {'.', '#'} for r in rows), key
    # Author on the interior 14px grid, retaining a transparent outer margin.
    grid = ['.' * 16] + ['.' + r.ljust(14, '.') + '.' for r in rows]
    grid += ['.' * 16] * (16 - len(grid))
    ITEMS.append(dict(id=key, name=name, group=group, motif=motif, pixels=grid))

icon('mother-root','母根','植物','双叶粗根与分叉根须', '''
...###....###
...####..####
....###..###
......####
......####
.....######
....##.##.##
...##..##..##
..##...##...##
..#..#.##.#..#
....##.##.##
...##..##..##
..##...##...##
''')
icon('thorn-vine','荆棘藤','植物','弯曲藤干与交错三角刺', '''
........##
.....#####
....##...#
..#.##
..####..#
....#####
......##
...#..##..#
...########
.....##
..#####
..#..##
.....####
''')
icon('nut-shrub','坚果灌木','植物','叶帽宽果壳与中缝', '''
......##
...##.##.##
...########
..##......##
.##...#....##
.#....#.....#
.#....#.....#
.#....#.....#
.##...#....##
..##..#..##
...######
.....##
...######
''')
icon('spike-grass','地刺草','植物','三簇高低不同的尖叶', '''
......#
......##
..#...##
..##..##...#
..##..##..##
..##..##..##
..##..##..##
..##..##..##
...##.##.##
....######
..##########
...#..##..#
''')
icon('dew-flower','露珠花','植物','水滴花心与托瓣', '''
......#
.....###
....##.##
....#...#
..#..###..#
..##.....##
...#######
.....###
......#
..##..#
..###.#.###
....#####
......#
''')
icon('burst-pod','爆裂种荚','植物','分叉枝条悬挂两枚开裂种荚', '''
.......##
....#####
...##...###
...#......#
..###....###
.#.#.#..#.#.#
.#.#.#..#.#.#
.#..##..##..#
..#.#....#.#
..###....###
...#......#
''')
icon('parasitic-moss','寄生苔','植物','低矮苔毯与卷须', '''
.......###
......##.##
......#...#
......#.###
......###
.......#
...###.#.###
..##.#####.##
.##...##....#
.############
..#..#..#..#
..##....##
''')
icon('mirror-lotus','镜叶莲','植物','菱形镜叶与宽莲座', '''
......##
.....#..#
....#....#
...#..#...#
....#..#.#
.....#..#
......##
.#....##....#
.##...##...##
..##..##..##
...########
.....####
''')
icon('elder-root','盘根古树','植物','宽树冠、空心树干和盘根', '''
.....####
...###..###
..##..##..##
..#........#
.##.#....#.##
.#..######..#
.####....####
....##..##
....##..##
...###..###
..##.#..#.##
.##..####..##
..###....###
''')
icon('ore-sprout','矿芽','植物','叶片托起矿晶', '''
......##
.....####
....##..##
...##.#..##
....##..##
.....####
......##
..##..##..##
..###.##.###
....######
......##
....######
''')
icon('lore-fern','识露蕨','植物','内卷蕨尖与交错羽叶', '''
......####
.....##..##
.....#.##.#
.....#....#
.....####
.......#
...##..#.##
....#####
..##...#.###
...######
....##.#.##
.....####
.......#
''')
icon('growth-tonic','基础生长素','栽培','窄颈瓶与单叶刻纹', '''
.....####
......##
......##
.....#..#
....#....#
...#......#
...#..##..#
...#..###.#
...#...#..#
...#......#
...########
''')
icon('concentrated-tonic','浓缩生长素','栽培','双耳矮瓶与双层液面', '''
.....####
.....#..#
..##########
..#........#
..#..##.##.#
..#...###..#
..#....#...#
..#........#
..##########
..#........#
..##########
''')
icon('humus-soil','腐殖土','栽培','分层土块与新芽', '''
...##...##
...###.###
.....###
......#
..##########
..#........#
..#..##..#.#
..##########
..#.#...#..#
..##########
''')
icon('shell-fertilizer','硬壳肥','栽培','束口袋与盾形标签', '''
....#....#
....######
.....####
....######
...#......#
..#..####..#
..#..#..#..#
..#..#..#..#
..#...##...#
..#........#
...########
''')
icon('thorn-fertilizer','刺质肥','栽培','束口袋与棘刺标签', '''
....#....#
....######
.....####
....######
...#......#
..#....#...#
..#..###...#
..#...###..#
..#....#...#
..#........#
...########
''')
icon('nutrient-pot','缓释营养盆','栽培','宽盆口、根系和排水脚', '''
....##..##
....######
......##
.############
..#........#
..#...##...#
..#..####..#
...#.#..#.#
...#......#
....######
....#....#
''')
icon('seed','种子','状态','带胚芽缝的倾斜种仁', '''
.........###
......####.#
....###....#
...##..##..#
..##..##..##
..#..##..##
..#.....##
..#######
''')
icon('seedling','幼苗','状态','一对嫩叶与短根', '''
...
...
..###....###
..####..####
....######
......##
......##
......##
....######
''')
icon('grown','成株','状态','两层分枝叶', '''
......##
..##..##..##
..###.##.###
....######
......##
..##..##..##
..###.##.###
....######
......##
....######
''')
icon('bloom','盛株','状态','开放花冠与双叶', '''
.....####
...##....##
...#..##..#
...#..##..#
...##....##
.....####
......##
..##..##..##
..###.##.###
....######
......##
''')
icon('retaliation','反击强度','属性','折返箭头与棘刺', '''
.....#
....##
...########
....##....##
.....#.....#
...........#
....#......#
....###...##
..#########
....###
....#
''')
icon('growth-rate','生长速度','属性','新芽与向上箭头', '''
..........#
.........###
..##....#####
..###.....#
....##....#
.....#.##.#
.....####.#
.....#....#
.....#
...#####
''')
icon('root-shield','根系护盾','属性','盾面与分叉根纹', '''
..##########
..#........#
..#...##...#
..#...##...#
..#..####..#
..#.#.##.#.#
...#..##..#
...#......#
....#....#
.....####
''')
icon('greenhouse','温室','科技','尖顶玻璃棚与内部芽苗', '''
......##
.....####
....##..##
...##....##
..##......##
.############
..#...##...#
..#.#.##.#.#
..#.######.#
..#...##...#
..#...##...#
.############
''')
icon('transplant','移栽保护','科技','双手托住幼苗根团', '''
....##..##
....######
......##
.....####
.....#..#
..#..####..#
..#........#
..##......##
...########
....#....#
''')
icon('branching','分枝','科技','粗干分成三条叶枝', '''
.#....##....#
.##...##...##
..##..##..##
...##.##.##
....######
......##
......##
......##
....######
''')
icon('diversity','群植','科技','三种不同叶冠共用土床', '''
.......#
..##..###..##
..##...#..####
...#...#...#
...#...#...#
...#...#...#
.############
..#........#
..##########
''')
icon('cultivation','专养','科技','开放花冠置于培养框', '''
.###......###
.#...####...#
....##..##
....#.##.#
....##..##
.....####
......##
...##.##.##
....######
.#....##....#
.###......###
''')
icon('perennial','宿根','科技','地平线下保留的粗根', '''
.....##
.....###.##
.......###
........#
.############
.......##
.....######
....##.##.##
...##..##..##
..##...##...#
..#....##
''')
icon('thorn-crown','荆冠','科技','三尖冠与横绕刺藤', '''
.#....##....#
.##...##...##
.#.#..##..#.#
.#..######..#
.##........##
..##########
...#..#..#
..##########
....#..#..#
''')
icon('unyielding','不屈','科技','开裂盾壳中长出新芽', '''
..#####.####
..#....#...#
..#...#....#
..#.##.##..#
..#..###...#
..#...#....#
...#..#...#
...#......#
....#....#
.....####
''')

def raster(path):
    tree = ET.parse(path)
    im = Image.new('RGBA', (16,16))
    draw = ImageDraw.Draw(im)
    for r in tree.iter('{http://www.w3.org/2000/svg}rect'):
        x,y,w,h = [int(r.get(k)) for k in ('x','y','width','height')]
        assert 0 <= x < x+w <= 16 and 0 <= y < y+h <= 16
        draw.rectangle((x,y,x+w-1,y+h-1), fill=WHITE)
    return im

def build():
    for folder in ('svg','png'):
        (OUT/folder).mkdir(exist_ok=True)
    for item in ITEMS:
        rects=[]
        for y,row in enumerate(item['pixels']):
            for m in re.finditer('#+',row):
                rects.append(f'    <rect x="{m.start()}" y="{y}" width="{len(m[0])}" height="1"/>')
        text = '<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16" viewBox="0 0 16 16" shape-rendering="crispEdges">\n'
        text += f'  <title>{item["name"]}</title>\n  <g fill="{WHITE}">\n'+'\n'.join(rects)+'\n  </g>\n</svg>\n'
        path=OUT/'svg'/f'{item["id"]}.svg'
        path.write_text(text,encoding='utf-8')
        im=raster(path)
        expected=[255 if c=='#' else 0 for row in item['pixels'] for c in row]
        assert list(im.getchannel('A').tobytes()) == expected
        im.save(OUT/'png'/f'{item["id"]}.png')
    (OUT/'manifest.json').write_text(json.dumps(ITEMS,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    preview()
    print(f'Validated {len(ITEMS)} unique 16x16 SVG + PNG icons against source grids.')

def preview():
    fontpath=ROOT/'assets/fonts/chill-bitmap/ChillBitmap_16px.ttf'
    font=ImageFont.truetype(str(fontpath),16)
    title=ImageFont.truetype(str(fontpath),32)
    groups=[('现有图标 / 画风参照', [dict(id=n,name=t,existing=True) for n,t in [('pulse-gun','脉冲枪'),('amplifier-coil','增幅线圈'),('refinery','精炼炉'),('soul-collector','灵魂收集器'),('bark-wrap','树皮护腕'),('fang-stone','磨牙石')]])]
    for group in ['植物','栽培','状态','属性','科技']:
        groups.append((group,[i for i in ITEMS if i['group']==group]))
    width=1008
    height=140+sum(44+((len(items)+5)//6)*140 for _,items in groups)+40
    sheet=Image.new('RGB',(width,height),'#151d21');d=ImageDraw.Draw(sheet)
    d.text((28,22),'园丁 / 像素图标提案',font=title,fill=WHITE)
    d.text((28,72),'16×16 · 暖白与透明 · 每格左侧 4 倍，右侧原尺寸',font=font,fill='#a6b5b0')
    y=120
    for label,items in groups:
        d.text((28,y),label,font=font,fill='#d6b478');y+=36
        for n,item in enumerate(items):
            x=24+(n%6)*160; yy=y+(n//6)*140
            d.rectangle((x,yy,x+151,yy+126),fill='#1d292d')
            path=ROOT/'assets/ui/pixel-svg'/f'{item["id"]}.svg' if item.get('existing') else OUT/'svg'/f'{item["id"]}.svg'
            im=raster(path)
            sheet.paste(im.resize((64,64),Image.Resampling.NEAREST),(x+20,yy+16),im.resize((64,64),Image.Resampling.NEAREST))
            sheet.paste(im,(x+116,yy+40),im)
            d.text((x+12,yy+96),item['name'],font=font,fill=WHITE)
        y+=((len(items)+5)//6)*140+8
    sheet.save(OUT/'园丁图标总览.png')
    # Module icons on the existing four category backgrounds, at native scale.
    strip=Image.new('RGB',(640,160),'#151d21');ds=ImageDraw.Draw(strip)
    for row,bg in enumerate(['#53401F','#543040','#263F5A','#24483B']):
        for n,item in enumerate(ITEMS[:17]):
            x=8+n*36;y=8+row*36
            ds.rectangle((x,y,x+27,y+27),fill=bg)
            im=raster(OUT/'svg'/f'{item["id"]}.svg');strip.paste(im,(x+6,y+6),im)
    strip.save(OUT/'原尺寸底色检查.png')

if __name__ == '__main__':
    build()
