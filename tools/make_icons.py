"""Builds LanShifter's icon and image assets from the original brand logo.

    python tools/make_icons.py

Input:  assets/brand/LanShifter-logo-original.jpg  (the final logo, as supplied: mark and
        wordmark on a flat navy background)
Output: assets/brand/LanShifter-mark.png      the mark (the A and ف with the arrow) on transparency, full resolution
        assets/brand/LanShifter-logo.png      mark + wordmark on transparency, full resolution
        src/LanShifter/Assets/LanShifter.ico  16, 24, 32, 48, 64, 128 and 256 px frames
        src/LanShifter/Assets/Mark.png        512 px wide mark used inside the app
        src/LanShifter/Assets/Logo.png        logo with wordmark used on the About page

The logo is not redrawn. Its flat background is removed by colour distance with a soft edge,
and edge colours are un-mixed from the background so they don't keep a dark fringe. Every size
is resampled with Lanczos from the full-resolution cut-out, keeping the logo's proportions
(the mark is centred in each square icon frame, never stretched).
Requires Pillow and numpy.
"""
import io
import os
import struct
import sys

import numpy as np
from PIL import Image, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "assets", "brand", "LanShifter-logo-original.jpg")
BRAND = os.path.join(ROOT, "assets", "brand")
APP_ASSETS = os.path.join(ROOT, "src", "LanShifter", "Assets")
ICON_SIZES = [16, 24, 32, 48, 64, 128, 256]

# Distance (in RGB units) from the background colour at which a pixel starts to count as logo,
# and at which it is fully opaque.
EDGE_LO, EDGE_HI = 14.0, 58.0


def cut_out(rgb):
    img = rgb.astype(np.float64)
    h, w, _ = img.shape
    border = np.concatenate([img[:40].reshape(-1, 3), img[-40:].reshape(-1, 3),
                             img[:, :40].reshape(-1, 3), img[:, -40:].reshape(-1, 3)])
    bg = np.median(border, axis=0)
    dist = np.sqrt(((img - bg) ** 2).sum(-1))
    alpha = np.clip((dist - EDGE_LO) / (EDGE_HI - EDGE_LO), 0.0, 1.0)
    # Un-mix the background from semi-transparent edge pixels: c = (observed - (1-a) * bg) / a.
    a3 = alpha[..., None]
    with np.errstate(divide="ignore", invalid="ignore"):
        color = np.where(a3 > 0.02, (img - (1 - a3) * bg) / np.maximum(a3, 1e-6), 0)
    color = np.clip(color, 0, 255)
    rgba = np.dstack([color, alpha * 255]).round().astype(np.uint8)
    return Image.fromarray(rgba, "RGBA"), bg


def bands(alpha, axis_rows=True, min_gap=20):
    """Groups of rows that hold logo pixels, separated by at least min_gap empty rows."""
    filled = np.where((alpha > 128).any(axis=1))[0]
    groups, start, prev = [], filled[0], filled[0]
    for r in filled[1:]:
        if r - prev > min_gap:
            groups.append((start, prev))
            start = r
        prev = r
    groups.append((start, prev))
    return groups


def crop_to(img, rows):
    a = np.asarray(img)[..., 3]
    top, bottom = rows
    cols = np.where((a[top:bottom + 1] > 8).any(axis=0))[0]
    rws = np.where((a > 8).any(axis=1))[0]
    rws = rws[(rws >= top - 4) & (rws <= bottom + 4)]
    return img.crop((cols.min(), rws.min(), cols.max() + 1, rws.max() + 1))


def fit_square(img, size, pad_ratio):
    """Scales img to fit a size x size square (keeping its proportions) and centres it."""
    inner = size * (1 - 2 * pad_ratio)
    scale = min(inner / img.width, inner / img.height)
    w, h = max(1, round(img.width * scale)), max(1, round(img.height * scale))
    # Downscale in premultiplied space so transparent pixels don't bleed dark colour into the edges.
    small = premultiplied_resize(img, (w, h))
    if size <= 32:
        small = small.filter(ImageFilter.UnsharpMask(radius=0.6, percent=60, threshold=0))
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.paste(small, ((size - w) // 2, (size - h) // 2), small)
    return canvas


def premultiplied_resize(img, size):
    arr = np.asarray(img).astype(np.float64)
    a = arr[..., 3:4] / 255.0
    pre = np.dstack([arr[..., :3] * a, arr[..., 3:4]])
    chans = [Image.fromarray(pre[..., i].astype(np.float32), "F").resize(size, Image.LANCZOS) for i in range(4)]
    out = np.dstack([np.asarray(c) for c in chans])
    alpha = np.clip(out[..., 3], 0, 255)
    with np.errstate(divide="ignore", invalid="ignore"):
        rgb = np.where(alpha[..., None] > 0.5, out[..., :3] / (alpha[..., None] / 255.0), 0)
    rgba = np.dstack([np.clip(rgb, 0, 255), alpha]).round().astype(np.uint8)
    return Image.fromarray(rgba, "RGBA")


def scale_width(img, width):
    h = round(img.height * width / img.width)
    return premultiplied_resize(img, (width, h))


def write_ico(path, frames):
    """A multi-resolution .ico with every frame stored as PNG (Windows Vista and later read these)."""
    blobs = []
    for f in frames:
        buf = io.BytesIO()
        f.save(buf, "PNG", optimize=True)
        blobs.append(buf.getvalue())
    header = struct.pack("<HHH", 0, 1, len(frames))
    offset = 6 + 16 * len(frames)
    entries = b""
    for f, blob in zip(frames, blobs):
        w = 0 if f.width >= 256 else f.width
        h = 0 if f.height >= 256 else f.height
        entries += struct.pack("<BBBBHHII", w, h, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    with open(path, "wb") as fh:
        fh.write(header + entries + b"".join(blobs))


def main():
    src = Image.open(SRC).convert("RGB")
    cut, bg = cut_out(np.asarray(src))
    groups = bands(np.asarray(cut)[..., 3])
    if len(groups) < 2:
        sys.exit("Expected the mark and the wordmark as two separate bands in the logo image.")
    mark = crop_to(cut, groups[0])
    logo = crop_to(cut, (groups[0][0], groups[-1][1]))

    os.makedirs(APP_ASSETS, exist_ok=True)
    mark.save(os.path.join(BRAND, "LanShifter-mark.png"), optimize=True)
    logo.save(os.path.join(BRAND, "LanShifter-logo.png"), optimize=True)
    scale_width(mark, 512).save(os.path.join(APP_ASSETS, "Mark.png"), optimize=True)
    scale_width(logo, 480).save(os.path.join(APP_ASSETS, "Logo.png"), optimize=True)

    frames = [fit_square(mark, s, 0.0 if s <= 32 else 0.04) for s in ICON_SIZES]
    write_ico(os.path.join(APP_ASSETS, "LanShifter.ico"), frames)
    preview = Image.new("RGBA", (sum(ICON_SIZES) + 10 * len(ICON_SIZES), 256 + 20), (11, 16, 38, 255))
    x = 5
    for f in frames:
        preview.paste(f, (x, 10), f)
        x += f.width + 10
    preview.save(os.path.join(BRAND, "icon-sizes-preview.png"))
    print("background", bg.round(), "mark", mark.size, "logo", logo.size, "icon frames", ICON_SIZES)


if __name__ == "__main__":
    main()
