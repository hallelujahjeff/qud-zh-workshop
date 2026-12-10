"""用 213 主菜单原画做 Release 包的 800x800 封面，叠中文标题，风格仿原封面。

python tools/release/make_cover.py <主菜单截图.png>
截图取自游戏内测试驱动：隐藏 UI Manager/MainMenu 下除 DiasporaBackground、Creases、Logo Fitter 外的子物体后 shot（4K）。
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

SRC = sys.argv[1]
OUT = str(Path(__file__).with_name("preview-diaspora.png"))
BOLD = "C:/Windows/Fonts/msyhbd.ttc"
REG = "C:/Windows/Fonts/msyh.ttc"

im = Image.open(SRC).convert("RGB")
w, h = im.size  # 3840x2160
side = h
left = (w - side) // 2 - 60  # 略偏左，留住山顶的羊和右侧的狐人
im = im.crop((left, 0, left + side, side)).resize((800, 800), Image.LANCZOS)

# 底部加深色渐变，保证文字可读
shade = Image.new("L", (800, 800), 0)
d = ImageDraw.Draw(shade)
for y in range(470, 800):
    d.line([(0, y), (800, y)], fill=int(215 * min(1, (y - 470) / 230)))
dark = Image.new("RGB", (800, 800), (8, 14, 22))
im = Image.composite(dark, im, shade)

draw = ImageDraw.Draw(im)
cream = (240, 232, 214)
red = (214, 84, 66)

title = "卡德洞窟"
f_title = ImageFont.truetype(BOLD, 132)
tw = draw.textlength(title, font=f_title)
ty = 560
# 轻微投影
shadow = Image.new("RGBA", (800, 800), (0, 0, 0, 0))
ImageDraw.Draw(shadow).text(((800 - tw) / 2 + 4, ty + 5), title, font=f_title, fill=(0, 0, 0, 170))
im.paste(shadow.filter(ImageFilter.GaussianBlur(4)), (0, 0), shadow.filter(ImageFilter.GaussianBlur(4)))
draw = ImageDraw.Draw(im)
draw.text(((800 - tw) / 2, ty), title, font=f_title, fill=cream)

sub = "简体中文汉化 · Diaspora 适配版"
f_sub = ImageFont.truetype(REG, 34)
sw = draw.textlength(sub, font=f_sub)
sy = 728
dash = 46
gap = 18
total = dash + gap + sw
x0 = (800 - total) / 2
draw.rectangle([x0, sy + 22, x0 + dash, sy + 26], fill=red)
draw.text((x0 + dash + gap, sy), sub, font=f_sub, fill=cream)

im.save(OUT, optimize=True)
print(OUT, im.size)
