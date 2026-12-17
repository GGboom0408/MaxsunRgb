"""Generate MaxsunRgb's original vector-style icon (no third-party artwork)."""
from colorsys import hsv_to_rgb
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter


ROOT = Path(__file__).resolve().parent.parent
ASSETS = ROOT / "assets"
SIZE = 1024


def rgba(r, g, b, a=255):
    return (round(r * 255), round(g * 255), round(b * 255), a)


def build_master():
    image = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    # Midnight rounded tile, designed to stay legible against light/dark taskbars.
    draw.rounded_rectangle((50, 50, 974, 974), radius=210, fill=(11, 22, 36, 255))
    draw.rounded_rectangle((60, 60, 964, 964), radius=200, outline=(43, 72, 98, 255), width=16)

    # Soft cyan bloom behind the luminous ring.
    glow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((206, 206, 818, 818), fill=(72, 198, 255, 140))
    image = Image.alpha_composite(image, glow.filter(ImageFilter.GaussianBlur(74)))
    draw = ImageDraw.Draw(image)

    # Full-spectrum ring: the colour-map visual language used by the desktop UI.
    box = (214, 214, 810, 810)
    for angle in range(0, 360, 2):
        h = (0.51 + angle / 360.0) % 1.0
        r, g, b = hsv_to_rgb(h, 0.72, 1.0)
        draw.arc(box, angle - 1, angle + 3, fill=rgba(r, g, b, 255), width=92)
    # Inner bevel keeps the ring from looking flat at small tray sizes.
    draw.ellipse((310, 310, 714, 714), fill=(12, 27, 44, 255))
    draw.ellipse((310, 310, 714, 714), outline=(91, 205, 248, 100), width=12)
    core = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    ImageDraw.Draw(core).ellipse((368, 368, 656, 656), fill=(130, 234, 255, 220))
    image = Image.alpha_composite(image, core.filter(ImageFilter.GaussianBlur(32)))
    draw = ImageDraw.Draw(image)
    draw.ellipse((394, 394, 630, 630), fill=(175, 244, 255, 255))
    draw.ellipse((434, 430, 546, 542), fill=(239, 253, 255, 255))
    return image


def main():
    ASSETS.mkdir(parents=True, exist_ok=True)
    master = build_master()
    master.resize((256, 256), Image.Resampling.LANCZOS).save(ASSETS / "MaxsunRgb-256.png")
    master.save(
        ASSETS / "MaxsunRgb.ico",
        format="ICO",
        sizes=[(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)],
    )
    print("generated", ASSETS / "MaxsunRgb.ico", "and", ASSETS / "MaxsunRgb-256.png")


if __name__ == "__main__":
    main()
