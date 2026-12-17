"""Genera los assets propios de skins y capas de TorettoLauncher."""

from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets" / "Cosmetics"

SKIN = ASSETS / "Skins"
CAPES = ASSETS / "Capes"
PREVIEWS = ASSETS / "Previews"
for folder in (SKIN, CAPES, PREVIEWS):
    folder.mkdir(parents=True, exist_ok=True)


def rect(draw, x, y, w, h, color):
    draw.rectangle((x, y, x + w - 1, y + h - 1), fill=color)


def make_skin(path, hoodie, hoodie_dark, accent, pants, shoes, skin_tone, hair):
    skin_shadow = "#b7825c"
    img = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # Cabeza: caras superior, inferior, derecha, frente, izquierda y espalda.
    rect(d, 8, 0, 8, 8, hair)
    rect(d, 16, 0, 8, 8, skin_shadow)
    rect(d, 0, 8, 8, 8, hair)
    rect(d, 8, 8, 8, 8, skin_tone)
    rect(d, 16, 8, 8, 8, hair)
    rect(d, 24, 8, 8, 8, hair)

    # Peinado y cara en la cara frontal.
    rect(d, 8, 8, 8, 2, hair)
    rect(d, 8, 10, 1, 2, hair)
    rect(d, 15, 10, 1, 2, hair)
    rect(d, 9, 12, 1, 1, "#1b1b1b")
    rect(d, 14, 12, 1, 1, "#1b1b1b")
    rect(d, 9, 11, 1, 1, hair)
    rect(d, 14, 11, 1, 1, hair)
    rect(d, 11, 14, 2, 1, "#8b4b43")
    rect(d, 10, 12, 1, 1, "#f2c6a3")

    # Lados: pelo arriba, piel y oreja abajo.
    rect(d, 0, 8, 8, 4, hair)
    rect(d, 0, 12, 8, 4, skin_tone)
    rect(d, 2, 12, 2, 2, "#c48f68")
    rect(d, 16, 8, 8, 4, hair)
    rect(d, 16, 12, 8, 4, skin_tone)
    rect(d, 22, 12, 2, 2, "#c48f68")

    # Torso: capucha, frente con logo, lados y espalda.
    rect(d, 20, 16, 8, 4, hoodie_dark)
    rect(d, 28, 16, 8, 4, pants)
    rect(d, 16, 20, 4, 12, hoodie_dark)
    rect(d, 20, 20, 8, 12, hoodie)
    rect(d, 28, 20, 4, 12, hoodie_dark)
    rect(d, 32, 20, 8, 12, hoodie)
    rect(d, 20, 20, 8, 2, hoodie_dark)
    # Cordones.
    rect(d, 22, 22, 1, 3, accent)
    rect(d, 25, 22, 1, 3, accent)
    # Franja y logo T en el pecho.
    rect(d, 22, 26, 4, 1, accent)
    rect(d, 23, 27, 2, 3, accent)
    rect(d, 34, 22, 4, 8, hoodie_dark)
    rect(d, 35, 24, 2, 4, accent)

    # Brazo derecho.
    rect(d, 44, 16, 4, 4, hoodie)
    rect(d, 48, 16, 4, 4, skin_tone)
    rect(d, 40, 20, 4, 12, hoodie_dark)
    rect(d, 44, 20, 4, 12, hoodie)
    rect(d, 48, 20, 4, 12, hoodie_dark)
    rect(d, 52, 20, 4, 12, hoodie)
    rect(d, 44, 27, 4, 1, accent)
    for x in (40, 44, 48, 52):
        rect(d, x, 28, 4, 4, skin_tone)

    # Brazo izquierdo.
    rect(d, 36, 48, 4, 4, hoodie)
    rect(d, 40, 48, 4, 4, skin_tone)
    rect(d, 32, 52, 4, 12, hoodie_dark)
    rect(d, 36, 52, 4, 12, hoodie)
    rect(d, 40, 52, 4, 12, hoodie_dark)
    rect(d, 44, 52, 4, 12, hoodie)
    rect(d, 36, 59, 4, 1, accent)
    for x in (32, 36, 40, 44):
        rect(d, x, 60, 4, 4, skin_tone)

    # Pierna derecha.
    rect(d, 4, 16, 4, 4, pants)
    rect(d, 8, 16, 4, 4, pants)
    rect(d, 0, 20, 4, 12, pants)
    rect(d, 4, 20, 4, 12, pants)
    rect(d, 8, 20, 4, 12, pants)
    rect(d, 12, 20, 4, 12, pants)
    for x in (0, 4, 8, 12):
        rect(d, x, 29, 4, 3, shoes)

    # Pierna izquierda.
    rect(d, 20, 48, 4, 4, pants)
    rect(d, 24, 48, 4, 4, pants)
    rect(d, 16, 52, 4, 12, pants)
    rect(d, 20, 52, 4, 12, pants)
    rect(d, 24, 52, 4, 12, pants)
    rect(d, 28, 52, 4, 12, pants)
    for x in (16, 20, 24, 28):
        rect(d, x, 61, 4, 3, shoes)

    img.save(path)


def front_preview(skin_path, output_path, scale=6):
    """Vista frontal 2D del skin, usada para revisar/maquetar el armario."""
    skin = Image.open(skin_path).convert("RGBA")
    canvas = Image.new("RGBA", (16, 32), (0, 0, 0, 0))
    parts = [
        ((4, 20, 4, 12), (4, 20)),
        ((20, 52, 4, 12), (8, 20)),
        ((44, 20, 4, 12), (0, 8)),
        ((36, 52, 4, 12), (12, 8)),
        ((20, 20, 8, 12), (4, 8)),
        ((8, 8, 8, 8), (4, 0)),
        ((40, 8, 8, 8), (4, 0)),
    ]
    for (sx, sy, w, h), (dx, dy) in parts:
        piece = skin.crop((sx, sy, sx + w, sy + h))
        canvas.alpha_composite(piece, (dx, dy))
    canvas = canvas.resize((16 * scale, 32 * scale), Image.Resampling.NEAREST)
    canvas.save(output_path)


def make_cape(path, base, secondary, accent, style):
    img = Image.new("RGBA", (64, 32), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rect(d, 0, 0, 22, 17, base)
    if style == "toretto":
        rect(d, 8, 0, 6, 17, secondary)
        rect(d, 10, 5, 2, 6, accent)
        rect(d, 7, 5, 8, 2, accent)
        rect(d, 0, 0, 22, 2, secondary)
        rect(d, 0, 15, 22, 2, secondary)
    elif style == "garage":
        rect(d, 0, 0, 22, 2, "#090b0e")
        rect(d, 0, 15, 22, 2, "#090b0e")
        rect(d, 2, 3, 2, 11, accent)
        rect(d, 18, 3, 2, 11, accent)
        rect(d, 8, 5, 2, 6, accent)
        rect(d, 6, 5, 10, 2, accent)
    elif style == "racing":
        for y in range(0, 17, 4):
            for x in range(0, 22, 4):
                color = "#f1f2f5" if ((x // 4 + y // 4) % 2 == 0) else "#1a1d23"
                rect(d, x, y, min(4, 22 - x), min(4, 17 - y), color)
        rect(d, 0, 0, 22, 3, accent)
        rect(d, 0, 14, 22, 3, accent)
        rect(d, 8, 6, 2, 5, "#ff6a13")
        rect(d, 6, 6, 10, 2, "#ff6a13")
    else:
        for y in range(17):
            t = y / 16
            r = int(255 * (1 - t) + 211 * t)
            g = int(132 * (1 - t) + 52 * t)
            b = int(61 * (1 - t) + 124 * t)
            rect(d, 0, y, 22, 1, (r, g, b, 255))
        rect(d, 0, 12, 22, 2, "#2a1730")
        rect(d, 8, 4, 5, 5, "#ffd166")
        rect(d, 9, 3, 3, 7, "#ffd166")
        rect(d, 0, 0, 22, 2, "#3a1d3d")
        rect(d, 0, 15, 22, 2, "#241329")
    img.save(path)
    preview = img.crop((0, 0, 22, 17)).resize((22 * 6, 17 * 6), Image.Resampling.NEAREST)
    preview.save(PREVIEWS / (path.stem + ".preview.png"))


# Skin base propia.
make_skin(
    SKIN / "default.png",
    hoodie="#ff6a13",
    hoodie_dark="#c44a06",
    accent="#0c0e12",
    pants="#222731",
    shoes="#f2f2f2",
    skin_tone="#e0b08c",
    hair="#261b18",
)
front_preview(SKIN / "default.png", PREVIEWS / "skin-default.png", scale=8)

# Capas.
make_cape(CAPES / "cape-toretto.png", "#ff6a13", "#111318", "#fff3e0", "toretto")
make_cape(CAPES / "cape-garage.png", "#1a1d24", "#ff6a13", "#ff6a13", "garage")
make_cape(CAPES / "cape-racing.png", "#f1f2f5", "#1a1d23", "#ff6a13", "racing")
make_cape(CAPES / "cape-sunset.png", "#ff8a3d", "#d43b83", "#ffd166", "sunset")

# Placeholder para "sin capa".
placeholder = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
pd = ImageDraw.Draw(placeholder)
pd.rounded_rectangle((18, 18, 110, 110), radius=22, fill="#151922", outline="#303642", width=3)
pd.line((42, 42, 86, 86), fill="#ff6a13", width=6)
pd.line((86, 42, 42, 86), fill="#ff6a13", width=6)
placeholder.save(PREVIEWS / "none.png")

print("Cosmetics assets generated.")
