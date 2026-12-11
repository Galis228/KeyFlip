"""Draws app.ico (gradient tile with "A" and "Я"). Requires Pillow."""
from PIL import Image, ImageDraw, ImageFont
import os
S = 512
img = Image.new('RGBA', (S, S), (0, 0, 0, 0))
grad = Image.new('RGBA', (S, S))
c1, c2 = (0x5B, 0x6C, 0xFF), (0xA8, 0x5C, 0xF5)
px = grad.load()
for y in range(S):
    for x in range(S):
        t = (x + y) / (2 * S)
        px[x, y] = tuple(int(c1[i] + (c2[i] - c1[i]) * t) for i in range(3)) + (255,)
mask = Image.new('L', (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([16, 16, S - 16, S - 16], radius=120, fill=255)
img.paste(grad, (0, 0), mask)
d = ImageDraw.Draw(img)
font = ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf', 210)
d.text((S * 0.33, S * 0.36), 'A', font=font, fill=(255, 255, 255, 255), anchor='mm')
d.text((S * 0.67, S * 0.66), 'Я', font=font, fill=(255, 255, 255, 220), anchor='mm')
dst = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'app.ico')
img.save(dst, sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)])
img.resize((128, 128), Image.LANCZOS).save(os.path.join(os.path.dirname(dst), 'docs', 'logo.png'))
print('ok')
