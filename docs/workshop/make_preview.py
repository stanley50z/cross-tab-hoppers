"""Builds docs/workshop/preview.png, the Workshop preview image (1280x720, under 1 MB).

    uv run --with pillow python docs/workshop/make_preview.py

Inputs in docs/workshop/assets/, captured with `python tests/run_e2e.py --demo` (a throwaway game, no player save):
  bay-window.png        the five-tab Storage Bay window with an Outlet Hopper in tab 1, at 4K (4 screen px per game px)
  store-background.png  the whole game screen, downscaled to 1280x720
The bay is shown from just above its tab strip, its tab labels repainted as 1-5. Arrows arc from the hopper to
tabs 2-5, and the caption reads "Hoppers work across tabs" with the Chinese line 料斗可以跨页 under it.
"""

from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = Path(__file__).resolve().parent
ASSETS = HERE / "assets"
OUT = HERE / "preview.png"
W, H = 1280, 720
SCALE = 3.4  # output px per game px

# Positions in game pixels inside bay-window.png (whose 4K capture has 4 screen px per game px).
CROP = (0, 37, 184, 130)  # from just above the tab strip down through four grid rows
START = (36, 59)  # top edge of the hopper near its right side, clear of the tab 1 label text
TAB_CENTERS_X = [24, 58, 92, 126, 160]  # tabs 1-5
TAB_TOP_Y = 40
TAB_TOPS = [(x, TAB_TOP_Y) for x in TAB_CENTERS_X[1:]]  # arrow targets: tabs 2-5

# The capture's tab labels read 第1页..第5页 (the game ran in Chinese); they are repainted as plain numbers.
# Plate and text colours sampled from the capture: tab 1 is the selected tab.
LABEL_BOX_Y = (162, 193)  # 4K px, label area inside the plates
SELECTED_TAB = ((109, 109, 101), (217, 217, 217))
OTHER_TAB = ((88, 87, 83), (196, 196, 176))

ACCENT = (242, 184, 75)
OUTLINE = (24, 20, 16)
TEXT = (245, 242, 235)
FONT = Path("C:/Windows/Fonts/seguibl.ttf")
FONT_ZH = Path("C:/Windows/Fonts/msyhbd.ttc")
TAB_FONT = Path("C:/Windows/Fonts/msyh.ttc")
CAPTION_EN = ["Hoppers work", "across tabs"]
CAPTION_ZH = "料斗可以跨页"


def background() -> Image.Image:
    bg = Image.open(ASSETS / "store-background.png").convert("RGB").resize((W, H))
    bg = bg.filter(ImageFilter.GaussianBlur(10))
    return Image.blend(bg, Image.new("RGB", (W, H), (12, 12, 16)), 0.62)


def relabel_tabs(capture: Image.Image) -> Image.Image:
    """Paints over each tab label with its plate colour and writes the tab number instead (4K coordinates)."""
    draw = ImageDraw.Draw(capture)
    font = ImageFont.truetype(str(TAB_FONT), 30)
    top, bottom = LABEL_BOX_Y
    for number, x in enumerate(TAB_CENTERS_X, start=1):
        plate, ink = SELECTED_TAB if number == 1 else OTHER_TAB
        cx = x * 4
        draw.rectangle([cx - 44, top, cx + 44, bottom], fill=plate)
        draw.text((cx, (top + bottom) / 2), str(number), font=font, fill=ink, anchor="mm")
    return capture


def window() -> Image.Image:
    """The bay's tab strip and top grid rows at SCALE, fading out at the bottom."""
    # The game draws text at screen resolution, not on the 4x pixel grid, so scale with LANCZOS to keep it legible.
    capture = relabel_tabs(Image.open(ASSETS / "bay-window.png").convert("RGBA"))
    part = capture.crop(tuple(v * 4 for v in CROP))
    win = part.resize((round(part.width * SCALE / 4), round(part.height * SCALE / 4)), Image.LANCZOS)
    fade = Image.new("L", win.size, 255)
    span = 110
    draw = ImageDraw.Draw(fade)
    for y in range(win.height - span, win.height):
        draw.line([(0, y), (win.width, y)], fill=int(255 * (win.height - y) / span))
    win.putalpha(fade)
    return win


def to_canvas(point, origin):
    return (round(origin[0] + (point[0] - CROP[0]) * SCALE), round(origin[1] + (point[1] - CROP[1]) * SCALE))


def bezier(p0, p1, p2, steps=80):
    return [((1 - t) ** 2 * p0[0] + 2 * (1 - t) * t * p1[0] + t ** 2 * p2[0],
             (1 - t) ** 2 * p0[1] + 2 * (1 - t) * t * p1[1] + t ** 2 * p2[1])
            for t in (i / steps for i in range(steps + 1))]


def arrow(draw: ImageDraw.ImageDraw, start, end, peak_y):
    """A curved arrow from start up over peak_y and down onto end, its head pointing at end."""
    head = 24
    base = (end[0], end[1] - head)
    control = ((start[0] + base[0]) / 2, 2 * peak_y - (start[1] + base[1]) / 2)
    points = bezier(start, control, base)
    for width, color in ((15, OUTLINE), (8, ACCENT)):
        draw.line(points, fill=color, width=width, joint="curve")
        r = width / 2
        draw.ellipse([start[0] - r, start[1] - r, start[0] + r, start[1] + r], fill=color)
    draw.polygon([end, (end[0] - 16, base[1]), (end[0] + 16, base[1])], fill=ACCENT, outline=OUTLINE, width=4)


def caption(draw: ImageDraw.ImageDraw, left: int, right: int):
    """English caption sized to fit the column, the Chinese line under it, then an accent bar."""
    size = 84
    while True:
        font = ImageFont.truetype(str(FONT), size)
        if max(draw.textlength(line, font=font) for line in CAPTION_EN) <= right - left or size <= 40:
            break
        size -= 2
    font_zh = ImageFont.truetype(str(FONT_ZH), round(size * 0.82))
    line_h = int(size * 1.18)
    zh_h = int(size * 1.25)
    y0 = (H - line_h * len(CAPTION_EN) - zh_h - 24) // 2
    rows = [(line, font, y0 + i * line_h) for i, line in enumerate(CAPTION_EN)]
    rows.append((CAPTION_ZH, font_zh, y0 + len(CAPTION_EN) * line_h + 8))
    for text, f, y in rows:
        draw.text((left + 4, y + 5), text, font=f, fill=OUTLINE)
        draw.text((left, y), text, font=f, fill=TEXT)
    bar_y = y0 + len(CAPTION_EN) * line_h + zh_h + 14
    draw.rectangle([left, bar_y, left + 140, bar_y + 10], fill=ACCENT)


def main():
    canvas = background().convert("RGBA")
    win = window()
    origin = (56, 290)
    canvas.alpha_composite(win, origin)

    draw = ImageDraw.Draw(canvas)
    start = to_canvas(START, origin)
    for tab, lift in zip(TAB_TOPS, (26, 72, 116, 160)):  # higher arcs for farther tabs, so they nest
        end = to_canvas(tab, origin)
        arrow(draw, start, end, peak_y=end[1] - lift * SCALE / 3)

    caption(draw, origin[0] + win.width + 70, W - 50)
    canvas.convert("RGB").save(OUT, optimize=True)
    print(f"{OUT} {OUT.stat().st_size // 1024} KB")


if __name__ == "__main__":
    main()
