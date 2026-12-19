# Draws the Annex Planner icon (Assets/AnnexPlanner.ico) at 16-256 px; small sizes use a simplified design.
# Usage: python tools/make_icon.py  (needs Pillow), then copy AnnexPlanner.ico to src/AnnexPlanning.App/Assets/.
from PIL import Image, ImageDraw

SS = 4  # supersampling

def lerp(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))

def draw(size, simple):
    S = size * SS
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    u = S / 256.0  # design units: 256 grid
    def R(*v): return [x * u for x in v]

    # Rounded-square background with a vertical gradient.
    bg = Image.new("RGBA", (S, S))
    top, bot = (0x3C, 0x7F, 0xB8), (0x24, 0x4E, 0x7A)
    gd = ImageDraw.Draw(bg)
    for y in range(S):
        gd.line([(0, y), (S, y)], fill=lerp(top, bot, y / S) + (255,))
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle(R(8, 8, 248, 248), radius=52 * u, fill=255)
    img.paste(bg, (0, 0), mask)

    d = ImageDraw.Draw(img)
    white = (255, 255, 255, 255)
    wood = (0xEC, 0xC6, 0x8C, 255)
    wood_edge = (0xB8, 0x8A, 0x4E, 255)
    w = (22 if simple else 14) * u  # wall thickness

    # Room: outer walls of an L-shaped plan (like the kitchen/living area).
    L, T, Rr, B = 52, 52, 204, 204
    notch_x, notch_y = 140, 138
    outline = [(L, T), (Rr, T), (Rr, notch_y), (notch_x, notch_y), (notch_x, B), (L, B)]
    pts = [(x * u, y * u) for x, y in outline] + [(L * u, T * u)]

    if simple:
        d.line(pts, fill=white, width=int(w), joint="curve")
    else:
        # Leave a door gap in the bottom wall.
        gap0, gap1 = 70, 110
        d.line([(L * u, B * u), (L * u, T * u), (Rr * u, T * u), (Rr * u, notch_y * u), (notch_x * u, notch_y * u), (notch_x * u, B * u), (gap1 * u, B * u)], fill=white, width=int(w), joint="curve")
        d.line([(L * u, B * u), (gap0 * u, B * u)], fill=white, width=int(w))
        # Square off wall ends so corners look crisp.
        for x, y in [(L, B), (L, T), (Rr, T), (Rr, notch_y), (notch_x, notch_y), (notch_x, B)]:
            d.rectangle(R(x - 7, y - 7, x + 7, y + 7), fill=white)
        # Door leaf and swing.
        d.line(R(gap0, B, gap0, B - 40), fill=white, width=int(5 * u))
        d.arc(R(gap0 - 40, B - 40, gap0 + 40, B + 40), start=270, end=360, fill=white, width=int(4 * u))

    # Cabinets along the top wall and down the right side (an L run with a corner unit).
    inner = T + (11 if simple else 7)
    if simple:
        d.rectangle(R(L + 18, inner, Rr - 18, inner + 34), fill=wood)
    else:
        depth = 30
        xs = [(L + 10, 104), (106, 150), (152, Rr - 7)]
        for x0, x1 in xs:
            d.rectangle(R(x0, inner, x1, inner + depth), fill=wood, outline=wood_edge, width=int(3 * u))
        # Corner run going down the right wall.
        d.rectangle(R(Rr - 7 - depth, inner + depth + 2, Rr - 7, notch_y - 9), fill=wood, outline=wood_edge, width=int(3 * u))
        # Front edges (darker) facing into the room.
        for x0, x1 in xs:
            d.line(R(x0, inner + depth, x1, inner + depth), fill=wood_edge, width=int(5 * u))

    return img.resize((size, size), Image.LANCZOS)

sizes = [256, 128, 64, 48, 32, 24, 16]
imgs = [draw(s, simple=s <= 32) for s in sizes]
imgs[0].save("AnnexPlanner.png")
imgs[0].save("AnnexPlanner.ico", format="ICO", sizes=[(s, s) for s in sizes], append_images=imgs[1:])

# Preview sheet
sheet = Image.new("RGBA", (256 + 128 + 64 + 48 + 32 + 24 + 16 + 80, 270), (240, 240, 240, 255))
x = 10
for im in imgs:
    sheet.paste(im, (x, 260 - im.size[1]), im)
    x += im.size[0] + 10
sheet.save("preview.png")
