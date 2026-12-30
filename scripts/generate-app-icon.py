from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

SIZE = 768
S = SIZE / 256
ASSETS = Path(__file__).resolve().parents[1] / "src" / "LumaToolKit" / "Assets"
SIZES = [(n, n) for n in (16, 20, 24, 32, 40, 48, 64, 128, 256)]


def box(v):
    return tuple(round(x * S) for x in v)


def rounded(bounds, radius):
    mask = Image.new("L", (SIZE, SIZE))
    ImageDraw.Draw(mask).rounded_rectangle(box(bounds), radius=round(radius * S), fill=255)
    return mask


def gradient(colors, axis):
    ramp = Image.new("RGB", (256, 1))
    for x in range(256):
        pos = x / 255
        a, b = colors[0], colors[-1]
        for lo, hi in zip(colors, colors[1:]):
            if lo[0] <= pos <= hi[0]:
                a, b = lo, hi
                break
        t = (pos - a[0]) / (b[0] - a[0])
        ramp.putpixel((x, 0), tuple(round(c + (d-c)*t) for c, d in zip(a[1], b[1])))
    result = ramp.resize((SIZE, SIZE), Image.Resampling.BICUBIC)
    if axis == "vertical":
        result = result.transpose(Image.Transpose.ROTATE_270)
    return result.convert("RGBA")


def composite(base, layer, mask):
    base.paste(layer, (0, 0), mask)


def generate():
    img = Image.new("RGBA", (SIZE, SIZE))
    outer = rounded((8, 8, 248, 248), 59)
    composite(img, gradient([(0, (121, 113, 248)), (0.53, (45, 98, 214)), (1, (20, 187, 211))], "horizontal"), outer)
    inner = rounded((11, 11, 245, 245), 56)
    bg = gradient([(0, (42, 54, 117)), (0.46, (23, 45, 92)), (1, (13, 30, 65))], "vertical")
    tint = gradient([(0, (77, 54, 149)), (0.5, (25, 68, 124)), (1, (10, 106, 139))], "horizontal")
    bg = Image.blend(bg, tint, 0.34)
    composite(img, bg, inner)
    # A quiet inset highlight defines the tile without competing with the monogram.
    border = Image.new("L", (SIZE, SIZE))
    ImageDraw.Draw(border).rounded_rectangle(box((18, 18, 238, 238)), radius=round(49*S), outline=46, width=round(1.3*S))
    composite(img, Image.new("RGBA", (SIZE, SIZE), (190, 219, 255, 255)), border)
    # Bold rounded L, designed as a single silhouette rather than a font glyph.
    glyph = Image.new("L", (SIZE, SIZE))
    g = ImageDraw.Draw(glyph)
    g.rounded_rectangle(box((65, 53, 113, 198)), radius=round(14*S), fill=255)
    g.rounded_rectangle(box((65, 151, 196, 198)), radius=round(14*S), fill=255)
    shadow = Image.new("L", (SIZE, SIZE))
    shadow.paste(glyph, (0, round(5*S)))
    shadow = shadow.filter(ImageFilter.GaussianBlur(5*S)).point(lambda v: v*120//255)
    composite(img, Image.new("RGBA", (SIZE, SIZE), (2, 10, 35, 255)), shadow)
    composite(img, gradient([(0, (255, 255, 255)), (0.45, (224, 242, 255)), (1, (100, 210, 243))], "vertical"), glyph)
    # Three small blocks evoke the toolkit's organized application categories.
    accent = Image.new("L", (SIZE, SIZE))
    a = ImageDraw.Draw(accent)
    for x,y in [(146,64),(172,64),(172,90)]:
        a.rounded_rectangle(box((x,y,x+19,y+19)), radius=round(4.5*S), fill=255)
    composite(img, gradient([(0, (129, 175, 253)), (1, (54, 205, 230))], "horizontal"), accent)
    icon = img.resize((256,256), Image.Resampling.LANCZOS)
    icon.save(ASSETS / "luma-256.png", optimize=True)
    icon.save(ASSETS / "luma.ico", sizes=SIZES)
    generated = Image.open(ASSETS / "luma.ico")
    assert generated.ico.sizes() == set(SIZES)
    for size in SIZES:
        frame = generated.ico.getimage(size).convert("RGBA")
        assert frame.size == size and frame.getpixel((0,0))[3] < 32


if __name__ == "__main__":
    generate()
