#!/usr/bin/env python3
"""Builds the Android launcher icons from the locked app icon art (docs/brand/pockethedron-app-icon.svg).

Why this exists: at launcher size the cube in the v1.0 icon was too small to read, because the launcher shrinks a
plain (legacy) icon and the cube only filled about half of it. This script keeps the art exactly as it is and
only scales and centres it:
  - an adaptive icon (Android 8 and newer): a background layer and a foreground layer with a bigger cube,
    sized so the cube fills about three quarters of the shape the launcher cuts out;
  - plain square and round icons with a bigger cube, for launchers that don't use adaptive icons.
Needs Python 3 with Pillow, and rsvg-convert (librsvg). Writes the SVG layers to docs/brand and the PNGs to
port/FezAndroid/Resources/mipmap-*.

Usage: python3 tools/brand/make_app_icons.py
"""
import pathlib, re, subprocess
from PIL import Image, ImageDraw

ROOT = pathlib.Path(__file__).resolve().parents[2]
BRAND = ROOT / "docs/brand"; RES = ROOT / "port/FezAndroid/Resources"
src = (BRAND / "pockethedron-app-icon.svg").read_text()

defs = re.search(r"<defs>.*?</defs>", src, re.S).group(0)     # background gradients
cube = src[src.index('<svg x="4"'):src.rindex("</svg>")]        # the cube, sparkle and glow, as drawn in the v1.0 icon
# Middle of the cube art (sparkle included) in the icon's 240-unit grid, and its height, measured once from a render.
MID_X, MID_Y, ART_H = 110.75, 125.0, 146.0

def scaled(height):
    k = height / ART_H
    return f'<g transform="translate(120 120) scale({k:.4f}) translate({-MID_X} {-MID_Y})">{cube}</g>'

background = '<rect width="240" height="240" fill="url(#apbg)"/><rect width="240" height="240" fill="url(#apvig)"/>'
svg = lambda body: f'<svg viewBox="0 0 240 240" xmlns="http://www.w3.org/2000/svg">{body}</svg>'

# Adaptive layers: 108 dp each, of which the launcher shows the middle 72 dp (160 of 240 units).
layers = {
    "pockethedron-app-icon-background.svg": svg(defs + background),
    "pockethedron-app-icon-foreground.svg": svg(scaled(0.76 * 160)),
}
# Plain icons: the v1.0 rounded square, with the cube at three quarters of the icon instead of about 60%.
plain_body = defs + '<rect width="240" height="240" rx="54" fill="url(#apbg)"/><rect width="240" height="240" rx="54" fill="url(#apvig)"/>' \
    + '<rect x="1" y="1" width="238" height="238" rx="53" fill="none" stroke="#ffffff" stroke-opacity=".08" stroke-width="2"/>' + scaled(0.75 * 240)
layers["pockethedron-app-icon-large.svg"] = svg(plain_body)
for name, text in layers.items(): (BRAND / name).write_text(text + "\n")

def render(name, px, out):
    subprocess.run(["rsvg-convert", "-w", str(px), "-h", str(px), str(BRAND / name), "-o", str(out)], check=True)

DENSITIES = {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}
for d, f in DENSITIES.items():
    folder = RES / f"mipmap-{d}"; folder.mkdir(parents=True, exist_ok=True)
    render("pockethedron-app-icon-background.svg", int(108 * f), folder / "appicon_background.png")
    render("pockethedron-app-icon-foreground.svg", int(108 * f), folder / "appicon_foreground.png")
    render("pockethedron-app-icon-large.svg", int(48 * f), folder / "appicon.png")
    # Round plain icon: the same background and cube inside a circle.
    size = int(48 * f); tmp = folder / "appicon_round.png"
    render("pockethedron-app-icon-background.svg", size, tmp)
    bg = Image.open(tmp).convert("RGBA")
    fg_name = "pockethedron-app-icon-foreground.svg"; fg_tmp = folder / "_fg.png"
    render(fg_name, int(size * 1.5), fg_tmp)   # 48 dp round icon shows the same middle two thirds as a 72 dp mask
    fg = Image.open(fg_tmp).convert("RGBA"); fg_tmp.unlink()
    off = (size - fg.width) // 2; bg.alpha_composite(fg.crop((-off, -off, -off + size, -off + size)))
    m = Image.new("L", (size * 4, size * 4), 0); ImageDraw.Draw(m).ellipse((0, 0, size * 4 - 1, size * 4 - 1), fill=255)
    bg.putalpha(m.resize((size, size), Image.LANCZOS)); bg.save(tmp)

anydpi = RES / "mipmap-anydpi-v26"; anydpi.mkdir(exist_ok=True)
xml = ('<?xml version="1.0" encoding="utf-8"?>\n<adaptive-icon xmlns:android="http://schemas.android.com/apk/res/android">\n'
       '  <background android:drawable="@mipmap/appicon_background" />\n  <foreground android:drawable="@mipmap/appicon_foreground" />\n</adaptive-icon>\n')
for n in ("appicon.xml", "appicon_round.xml"): (anydpi / n).write_text(xml)
print("icons written")
