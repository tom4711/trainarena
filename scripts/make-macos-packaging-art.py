#!/usr/bin/env python3
"""Build the macOS app icon and DMG background from docs/brand artwork."""
from __future__ import annotations

import io
import struct
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]
BRAND_ICON = ROOT / "docs" / "brand" / "logo-icon-arena.png"
ICNS_PATH = ROOT / "docs" / "macos" / "TrainArena.icns"
BACKGROUND_PATH = ROOT / "docs" / "macos" / "dmg-background.png"
BACKGROUND_2X_PATH = ROOT / "docs" / "macos" / "dmg-background@2x.png"
PREVIEW_PATH = Path("/tmp/TrainArena-icon-preview.png")

# Brand colors from docs/brand/README.md
NAVY = (0x15, 0x20, 0x38, 255)
BLUE = (0x00, 0x32, 0xC3, 255)
CYAN = (0x0A, 0xCD, 0xDE, 255)
WHITE = (255, 255, 255, 255)

# PNG-backed ICNS types used by current macOS Finder.
ICNS_SIZES = (
    ("icp4", 16),
    ("icp5", 32),
    ("icp6", 64),
    ("ic07", 128),
    ("ic08", 256),
    ("ic09", 512),
    ("ic10", 1024),
    ("ic11", 32),
    ("ic12", 64),
    ("ic13", 256),
    ("ic14", 512),
)


def rounded_mask(size: int, radius: int) -> Image.Image:
    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return mask


def make_app_icon(master: Image.Image, size: int = 1024) -> Image.Image:
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    margin = int(size * 0.06)
    radius = int(size * 0.22)
    plate = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(plate)
    draw.rounded_rectangle(
        (margin, margin, size - margin - 1, size - margin - 1),
        radius=radius,
        fill=NAVY,
    )
    # Soft inner highlight so the mark stays readable on light and dark Finder.
    highlight = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(highlight).rounded_rectangle(
        (margin, margin, size - margin - 1, int(size * 0.48)),
        radius=radius,
        fill=(255, 255, 255, 28),
    )
    plate = Image.alpha_composite(plate, highlight)

    mark = master.convert("RGBA")
    mark_box = int(size * 0.62)
    mark = mark.resize((mark_box, mark_box), Image.Resampling.LANCZOS)
    offset = ((size - mark_box) // 2, (size - mark_box) // 2)
    plate.alpha_composite(mark, offset)
    canvas.alpha_composite(plate)
    return canvas


def png_bytes(image: Image.Image) -> bytes:
    buf = io.BytesIO()
    image.save(buf, format="PNG")
    return buf.getvalue()


def write_icns(path: Path, master_icon: Image.Image) -> None:
    chunks: list[bytes] = []
    for ostype, size in ICNS_SIZES:
        resized = master_icon.resize((size, size), Image.Resampling.LANCZOS)
        payload = png_bytes(resized)
        chunks.append(ostype.encode("ascii") + struct.pack(">I", 8 + len(payload)) + payload)
    body = b"".join(chunks)
    path.write_bytes(b"icns" + struct.pack(">I", 8 + len(body)) + body)


def load_font(size: int) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    for candidate in (
        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/Library/Fonts/Arial.ttf",
    ):
        if Path(candidate).is_file():
            return ImageFont.truetype(candidate, size=size)
    return ImageFont.load_default()


def make_background(width: int, height: int) -> Image.Image:
    image = Image.new("RGBA", (width, height), (0xF4, 0xF7, 0xFB, 255))
    draw = ImageDraw.Draw(image)

    # Soft brand wash behind the two icons.
    wash = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    wash_draw = ImageDraw.Draw(wash)
    wash_draw.ellipse(
        (-int(width * 0.15), -int(height * 0.35), int(width * 0.55), int(height * 0.85)),
        fill=(*BLUE[:3], 28),
    )
    wash_draw.ellipse(
        (int(width * 0.45), -int(height * 0.25), int(width * 1.15), int(height * 0.95)),
        fill=(*CYAN[:3], 32),
    )
    wash = wash.filter(ImageFilter.GaussianBlur(radius=max(12, width // 40)))
    image = Image.alpha_composite(image, wash)
    draw = ImageDraw.Draw(image)

    # Arrow between the app (left) and Applications (right).
    cy = int(height * 0.46)
    left = int(width * 0.40)
    right = int(width * 0.60)
    shaft = max(6, width // 90)
    head = max(16, width // 28)
    draw.line((left, cy, right - head, cy), fill=BLUE, width=shaft)
    draw.polygon(
        [(right, cy), (right - head, cy - head // 2), (right - head, cy + head // 2)],
        fill=BLUE,
    )

    title_font = load_font(max(18, width // 28))
    hint_font = load_font(max(14, width // 38))
    title = "TrainArena installieren"
    hint = "App nach Programme ziehen"
    title_box = draw.textbbox((0, 0), title, font=title_font)
    hint_box = draw.textbbox((0, 0), hint, font=hint_font)
    title_w = title_box[2] - title_box[0]
    hint_w = hint_box[2] - hint_box[0]
    draw.text(((width - title_w) / 2, int(height * 0.78)), title, font=title_font, fill=NAVY)
    draw.text(((width - hint_w) / 2, int(height * 0.86)), hint, font=hint_font, fill=BLUE)
    return image.convert("RGB")


def main() -> None:
    if not BRAND_ICON.is_file():
        raise SystemExit(f"missing brand icon: {BRAND_ICON}")

    master = Image.open(BRAND_ICON)
    icon = make_app_icon(master, 1024)
    ICNS_PATH.parent.mkdir(parents=True, exist_ok=True)
    write_icns(ICNS_PATH, icon)
    icon.resize((256, 256), Image.Resampling.LANCZOS).save(PREVIEW_PATH)

    make_background(660, 400).save(BACKGROUND_PATH, format="PNG")
    make_background(1320, 800).save(BACKGROUND_2X_PATH, format="PNG")
    print(f"wrote {ICNS_PATH.relative_to(ROOT)}")
    print(f"wrote {BACKGROUND_PATH.relative_to(ROOT)}")
    print(f"wrote {BACKGROUND_2X_PATH.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
