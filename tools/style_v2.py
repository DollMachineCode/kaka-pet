import os
from PIL import Image, ImageFilter, ImageChops, ImageDraw
import numpy as np

BASE = r'D:\小狮子\raw\kaka'
PREV = r'D:\小狮子\preview'


def load(name):
    return Image.open(os.path.join(BASE, name)).convert('RGBA')


def _ring(alpha, width):
    """alpha 边缘外扩 width 像素的环"""
    dil = alpha.filter(ImageFilter.MaxFilter(width * 2 + 1))
    return ImageChops.subtract(dil, alpha)


def pixel_art(im, colors=14, outline_px=1):
    """2x 上处理：中值去噪 → 分色 → 加暗描边 → 缩回 1x"""
    w, h = im.size
    big = im.resize((w * 2, h * 2), Image.LANCZOS)
    rgb = big.convert('RGB').filter(ImageFilter.MedianFilter(3))
    q = rgb.quantize(colors=colors, method=Image.MEDIANCUT).convert('RGB')
    # 提高对比：暗部压暗、亮部提亮
    arr = np.array(q).astype(np.float32)
    arr = np.clip((arr - 128) * 1.18 + 128, 0, 255)
    q = Image.fromarray(arr.astype(np.uint8), 'RGB')
    # 描边
    alpha = big.split()[3].filter(ImageFilter.MedianFilter(3))
    ring = _ring(alpha, outline_px * 2)
    line = Image.new('RGBA', big.size, (32, 18, 10, 255))
    line.putalpha(ring)
    body = q.convert('RGBA')
    body.putalpha(alpha)
    out = Image.new('RGBA', big.size, (0, 0, 0, 0))
    out.alpha_composite(line)
    out.alpha_composite(body)
    return out.resize((w, h), Image.LANCZOS)


if __name__ == '__main__':
    names = ['Stand__1.png', 'Stand__25.png', 'Happy__16.png', 'EatWatermelon__17.png',
             'Sleep2__20.png', 'Grimace__10.png', 'Arrogance__20.png', 'ScratchHead__39.png']
    rows = [('原图', lambda i: i),
            ('2D 化 14色', lambda i: pixel_art(i, 14, 1)),
            ('2D 化 9色', lambda i: pixel_art(i, 9, 1)),
            ('2D 化 9色+粗边', lambda i: pixel_art(i, 9, 2))]
    S = 3
    cell = 128 * S
    cols = len(names)
    img = Image.new('RGB', (cols * cell, len(rows) * (cell + 22)), (28, 28, 32))
    d = ImageDraw.Draw(img)
    for r, (vn, fn) in enumerate(rows):
        for c, nm in enumerate(names):
            out = fn(load(nm)).resize((cell, cell), Image.NEAREST)
            img.paste(out, (c * cell, r * (cell + 22)), out)
        d.text((4, r * (cell + 22) + cell + 4), vn, fill=(255, 214, 90))
    img.save(os.path.join(PREV, 'style_v2.png'))
    print('saved')
