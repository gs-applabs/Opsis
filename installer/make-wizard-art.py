"""Generate OPSIS product and installer artwork from the original Spectrum sphere."""

from pathlib import Path

from PIL import Image, ImageDraw


ROOT = Path(__file__).resolve().parents[1]
WIZARD = ROOT / "installer" / "wizard"
SIZES = (16, 24, 32, 48, 64, 128, 256)


def place_sphere(canvas, sphere, size):
    mark = sphere.resize((size, size), Image.Resampling.LANCZOS)
    canvas.alpha_composite(mark, ((canvas.width - size) // 2, (canvas.height - size) // 2))


def panel(width, height, sphere):
    canvas = Image.new("RGBA", (width, height))
    draw = ImageDraw.Draw(canvas)
    top, bottom = (10, 19, 39), (16, 46, 83)
    for y in range(height):
        fraction = y / (height - 1)
        color = tuple(round(a + (b - a) * fraction) for a, b in zip(top, bottom))
        draw.line((0, y, width, y), fill=color)
    place_sphere(canvas, sphere, round(width * 0.80))
    return canvas


def main():
    with Image.open(ROOT / "tools" / "intro" / "icons" / "spectrum-blue.png") as original:
        sphere = original.convert("RGBA")
    frames = [sphere.resize((size, size), Image.Resampling.LANCZOS) for size in SIZES]
    frames[-1].save(
        ROOT / "assets" / "Opsis.ico",
        sizes=[(size, size) for size in SIZES],
        append_images=frames[:-1],
    )
    WIZARD.mkdir(exist_ok=True)
    for dpi in (100, 125, 150, 200):
        scale = dpi / 100
        panel(round(164 * scale), round(314 * scale), sphere).save(WIZARD / f"large-{dpi}.png")
        side = round(55 * scale)
        small = Image.new("RGBA", (side, side))
        place_sphere(small, sphere, round(side * 0.88))
        small.save(WIZARD / f"small-{dpi}.png")


if __name__ == "__main__":
    main()
