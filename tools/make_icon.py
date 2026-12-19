"""Generate the KeyFlow application icon (all output stays in the workspace)."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "src" / "KeyFlow.App" / "Assets"
OUT.mkdir(parents=True, exist_ok=True)

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))

# Rounded-square gradient tile.
gradient = Image.new("RGBA", (S, S))
px = gradient.load()
for y in range(S):
    for x in range(S):
        t = (x * 0.35 + y * 0.65) / S
        if t < 0.55:
            k = t / 0.55
            c0, c1 = (76, 126, 255), (112, 104, 255)
        else:
            k = (t - 0.55) / 0.45
            c0, c1 = (112, 104, 255), (55, 205, 202)
        px[x, y] = (
            int(c0[0] + (c1[0] - c0[0]) * k),
            int(c0[1] + (c1[1] - c0[1]) * k),
            int(c0[2] + (c1[2] - c0[2]) * k),
            255,
        )

tile_mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(tile_mask).rounded_rectangle((64, 64, S - 64, S - 64), radius=232, fill=255)
tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tile.paste(gradient, (0, 0), tile_mask)

# Soft top-left sheen.
sheen = Image.new("RGBA", (S, S), (0, 0, 0, 0))
sd = ImageDraw.Draw(sheen)
sd.ellipse((-180, -240, 760, 560), fill=(255, 255, 255, 42))
sheen = sheen.filter(ImageFilter.GaussianBlur(90))
sheen.putalpha(Image.composite(sheen.getchannel("A"), Image.new("L", (S, S), 0), tile_mask))
tile = Image.alpha_composite(tile, sheen)

# Drop shadow that keeps the foreground crisp.
shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
ImageDraw.Draw(shadow).rounded_rectangle((64, 88, S - 64, S - 40), radius=232, fill=(3, 9, 34, 130))
shadow = shadow.filter(ImageFilter.GaussianBlur(28))
img = Image.alpha_composite(img, shadow)
img = Image.alpha_composite(img, tile)

# White keycap with inner key bed.
d = ImageDraw.Draw(img)
key_box = (210, 206, 814, 818)
d.rounded_rectangle((key_box[0], key_box[1] + 26, key_box[2], key_box[3] + 26), radius=136, fill=(24, 38, 103, 100))
d.rounded_rectangle(key_box, radius=136, fill=(248, 252, 255, 255))
d.rounded_rectangle((270, 274, 754, 748), radius=94, fill=(233, 242, 255, 255))

# Stylised K mark.
dark = (38, 55, 135, 255)
d.rounded_rectangle((360, 348, 430, 688), radius=32, fill=dark)
d.line([(434, 510), (588, 356)], fill=dark, width=70)
d.line([(434, 518), (606, 684)], fill=dark, width=70)
for x0, y0, x1, y1 in [(434, 510, 588, 356), (434, 518, 606, 684)]:
    d.ellipse((x0 - 35, y0 - 35, x0 + 35, y0 + 35), fill=dark)
    d.ellipse((x1 - 35, y1 - 35, x1 + 35, y1 + 35), fill=dark)

# Small accent LED / press bump at the top-right corner.
d.ellipse((704, 288, 752, 336), fill=(67, 214, 197, 255))

osizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
frames = []
for size in osizes:
    frames.append(img.resize((size, size), Image.Resampling.LANCZOS))
frames[-1].save(OUT / "KeyFlow.ico", format="ICO", sizes=[(s, s) for s in osizes],
                append_images=frames[:-1])
frames[-1].save(OUT / "KeyFlow-256.png")
print("Icon written:", OUT / "KeyFlow.ico")
