import os, glob, json
from PIL import Image
from style_v2 import pixel_art

BASE = r'D:\小狮子\raw\kaka'
OUT = r'D:\小狮子\build\assets'
SKIN = os.environ.get('SKIN', 'flat')   # original | flat
CANVAS = 256

groups = {}
for f in glob.glob(BASE + r'\*.png'):
    n = os.path.basename(f)[:-4]
    a, _, num = n.rpartition('__')
    groups.setdefault(a, []).append((int(num), f))
for a in groups:
    groups[a].sort()

os.makedirs(OUT, exist_ok=True)
acts = sorted(groups)
counts = []
for act in acts:
    frames = groups[act]
    imgs = []
    for n, p in frames:
        im = Image.open(p).convert('RGBA')
        if SKIN == 'flat':
            im = pixel_art(im, 9, 2)
        imgs.append(im)
    sheet = Image.new('RGBA', (CANVAS * len(imgs), CANVAS), (0, 0, 0, 0))
    for i, im in enumerate(imgs):
        ox = i * CANVAS + (CANVAS - im.width) // 2
        oy = CANVAS - im.height
        sheet.alpha_composite(im, (ox, oy))
    sheet.save(os.path.join(OUT, 'sheet_%s.png' % act))
    counts.append(len(imgs))
    print(act, len(imgs))

# 生成 C# 表
with open(r'D:\小狮子\build\AnimTable.cs', 'w', encoding='utf-8') as f:
    f.write('// auto-generated\n')
    f.write('namespace KakaPet {\n  static class AnimTable {\n')
    f.write('    public static readonly string[] Names = {%s};\n' % ','.join('"%s"' % a for a in acts))
    f.write('    public static readonly int[] Frames = {%s};\n' % ','.join(str(c) for c in counts))
    f.write('  }\n}\n')
print('skin', SKIN, 'actions', len(acts), 'total frames', sum(counts))
