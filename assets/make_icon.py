"""Generate the Break Reminder application icon (original artwork)."""
from PIL import Image, ImageDraw

S = 1024
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
# vertical gradient background
bg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
bd = ImageDraw.Draw(bg)
for y in range(S):
    t = y / (S - 1)
    r = int(8 + (14 - 8) * t)
    g = int(30 + (66 - 30) * t)
    b = int(52 + (92 - 52) * t)
    bd.line([(0, y), (S, y)], fill=(r, g, b, 255))
mask = Image.new("L", (S, S), 0)
md = ImageDraw.Draw(mask)
md.rounded_rectangle([32, 32, S - 32, S - 32], radius=210, fill=255)
img.paste(bg, (0, 0), mask)

d = ImageDraw.Draw(img)
# clock face ring
cx = cy = S // 2
for radius, width, color in [(330, 54, (186, 230, 253, 255)), (330, 34, (125, 211, 252, 255))]:
    pad = width // 2
    d.ellipse([cx - radius, cy - radius, cx + radius, cy + radius], outline=color, width=width)
# clock hands (10:10-ish)
def hand(angle_deg, length, width, color):
    import math
    a = math.radians(angle_deg - 90)
    x = cx + int(math.cos(a) * length)
    y = cy + int(math.sin(a) * length)
    d.line([(cx, cy), (x, y)], fill=color, width=width)
    r = width // 2
    d.ellipse([x - r, y - r, x + r, y + r], fill=color)
hand(300, 230, 62, (240, 249, 255, 255))   # hour hand
hand(60, 300, 46, (45, 212, 191, 255))     # minute hand
d.ellipse([cx - 54, cy - 54, cx + 54, cy + 54], fill=(240, 249, 255, 255))
d.ellipse([cx - 24, cy - 24, cx + 24, cy + 24], fill=(14, 52, 78, 255))
# corner accent dot
d.ellipse([S - 230, 130, S - 120, 240], fill=(45, 212, 191, 255))

sizes = [(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
img.save("app.ico", format="ICO", sizes=sizes)
img.resize((256, 256), Image.LANCZOS).save("app-icon-preview.png")
print("wrote app.ico", len(open("app.ico", "rb").read()), "bytes")
