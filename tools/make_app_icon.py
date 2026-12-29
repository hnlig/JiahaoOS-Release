"""从用户提供的图片生成软件 ICO 图标与左上角圆角 Logo PNG。"""
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
SRC = Path(r"C:\Users\Yuan\AppData\Local\Temp\workbuddy-clipboard-images\clipboard-2026-12-22T14-43-05-441Z-ccdebbf8.jpg")
ASSETS = ROOT / "assets"
ASSETS.mkdir(exist_ok=True)

im = Image.open(SRC).convert("RGB")
bg = im.getpixel((5, 5))
px = im.load()
w, h = im.size
minx, miny, maxx, maxy = w, h, 0, 0
for y in range(h):
    for x in range(w):
        r, g, b = px[x, y]
        if abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2]) > 45:
            minx, miny = min(minx, x), min(miny, y)
            maxx, maxy = max(maxx, x), max(maxy, y)

# 裁出图形并留 8% 边距，做成正方形
crop = im.crop((minx, miny, maxx + 1, maxy + 1))
cw, ch = crop.size
side = int(max(cw, ch) * 1.24)
canvas = Image.new("RGB", (side, side), bg)
canvas.paste(crop, ((side - cw) // 2, (side - ch) // 2))
square = canvas.resize((512, 512), Image.Resampling.LANCZOS)

# 1) 多尺寸 ICO
sizes = [16, 24, 32, 48, 64, 128, 256]
square.save(ASSETS / "app.ico", format="ICO", sizes=[(s, s) for s in sizes])

# 2) 左上角圆角透明 Logo PNG
logo = square.resize((256, 256), Image.Resampling.LANCZOS).convert("RGBA")
mask = Image.new("L", (256, 256), 0)
ImageDraw.Draw(mask).rounded_rectangle((0, 0, 255, 255), radius=56, fill=255)
logo.putalpha(mask)
logo.save(ASSETS / "logo.png", format="PNG")

print("ICON_OK", (ASSETS / "app.ico").stat().st_size, (ASSETS / "logo.png").stat().st_size)
