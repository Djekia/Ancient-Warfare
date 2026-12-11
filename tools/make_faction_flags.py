"""Generate the three faction flags that were not supplied as reference art.

Flat heraldic style, 512x320, supersampled 2x. Stdlib only (no Pillow).
"""
import math
import struct
import zlib


W, H = 512, 320
SS = 2


def chunk(kind, data):
    return (struct.pack(">I", len(data)) + kind + data
            + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF))


class Canvas:
    def __init__(self, bg):
        self.bg = bg
        self.px = [[bg for _ in range(W * SS)] for _ in range(H * SS)]

    def put(self, x, y, color):
        if 0 <= x < W * SS and 0 <= y < H * SS:
            self.px[y][x] = color

    def rect(self, x0, y0, x1, y1, color):
        for y in range(max(0, int(y0 * SS)), min(H * SS, int(y1 * SS))):
            row = self.px[y]
            for x in range(max(0, int(x0 * SS)), min(W * SS, int(x1 * SS))):
                row[x] = color

    def line(self, x0, y0, x1, y1, width, color):
        x0, y0, x1, y1 = x0 * SS, y0 * SS, x1 * SS, y1 * SS
        w = width * SS * 0.5
        steps = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        for i in range(steps + 1):
            t = i / steps
            cx = x0 + (x1 - x0) * t
            cy = y0 + (y1 - y0) * t
            for yy in range(int(cy - w), int(cy + w) + 1):
                for xx in range(int(cx - w), int(cx + w) + 1):
                    if (xx - cx) ** 2 + (yy - cy) ** 2 <= w * w:
                        self.put(xx, yy, color)

    def poly(self, points, color):
        pts = [(x * SS, y * SS) for x, y in points]
        minx = int(min(p[0] for p in pts)); maxx = int(max(p[0] for p in pts))
        miny = int(min(p[1] for p in pts)); maxy = int(max(p[1] for p in pts))
        for y in range(max(0, miny), min(H * SS, maxy + 1)):
            for x in range(max(0, minx), min(W * SS, maxx + 1)):
                inside = False
                j = len(pts) - 1
                for i in range(len(pts)):
                    xi, yi = pts[i]
                    xj, yj = pts[j]
                    if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
                        inside = not inside
                    j = i
                if inside:
                    self.px[y][x] = color

    def circle(self, cx, cy, r, color):
        cx, cy, r = cx * SS, cy * SS, r * SS
        for y in range(int(cy - r), int(cy + r) + 1):
            for x in range(int(cx - r), int(cx + r) + 1):
                if (x - cx) ** 2 + (y - cy) ** 2 <= r * r:
                    self.px[y][x] = color

    def ring(self, cx, cy, r, width, color):
        cx, cy, r = cx * SS, cy * SS, r * SS
        w = width * SS * 0.5
        for y in range(int(cy - r - w), int(cy + r + w) + 1):
            for x in range(int(cx - r - w), int(cx + r + w) + 1):
                d = math.hypot(x - cx, y - cy)
                if abs(d - r) <= w:
                    self.px[y][x] = color

    def save(self, path):
        rows = []
        for y in range(H):
            row = bytearray()
            for x in range(W):
                rs = gs = bs = 0
                for dy in range(SS):
                    for dx in range(SS):
                        c = self.px[y * SS + dy][x * SS + dx]
                        rs += c[0]; gs += c[1]; bs += c[2]
                n = SS * SS
                row += bytes((rs // n, gs // n, bs // n, 255))
            rows.append(b"\x00" + bytes(row))
        out = bytearray(b"\x89PNG\r\n\x1a\n")
        out += chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 6, 0, 0, 0))
        out += chunk(b"IDAT", zlib.compress(b"".join(rows), 6))
        out += chunk(b"IEND", b"")
        with open(path, "wb") as fh:
            fh.write(out)


def greek():
    c = Canvas((0x1D, 0x3E, 0x8A))
    white = (0xF2, 0xF2, 0xE8)
    c.rect(10, 10, W - 10, H - 10, white)
    c.rect(18, 18, W - 18, H - 18, (0x1D, 0x3E, 0x8A))
    # Simplified meander: repeated key blocks along the border.
    for i in range(0, 14):
        x = 22 + i * 34
        c.rect(x, 14, x + 20, 22, white)
        c.rect(x, 22, x + 6, 34, white)
    for i in range(0, 14):
        x = 22 + i * 34
        c.rect(x, H - 22, x + 20, H - 14, white)
        c.rect(x + 14, H - 34, x + 20, H - 22, white)
    # Lambda.
    c.line(256, 86, 166, 238, 26, white)
    c.line(256, 86, 346, 238, 26, white)
    c.rect(150, 234, 362, 248, white)
    return c


def epirote():
    c = Canvas((0x14, 0x30, 0x5C))
    gold = (0xD4, 0xAF, 0x37)
    # Spread eagle: wings, body, head, beak.
    c.poly([(250, 150), (130, 104), (96, 128), (116, 150), (92, 166), (150, 184), (250, 194)], gold)
    c.poly([(262, 150), (382, 104), (416, 128), (396, 150), (420, 166), (362, 184), (262, 194)], gold)
    c.poly([(240, 120), (272, 120), (282, 206), (256, 242), (230, 206)], gold)
    c.circle(256, 104, 22, gold)
    c.poly([(274, 100), (300, 112), (274, 120)], gold)
    # Thunderbolt under the eagle.
    c.poly([(236, 224), (276, 224), (252, 258), (282, 258), (224, 302), (242, 266), (216, 266)], gold)
    return c


def seleucid():
    c = Canvas((0x5E, 0x10, 0x24))
    gold = (0xD4, 0xAF, 0x37)
    # Anchor: ring, shaft, stock, curved arms, flukes.
    c.ring(256, 84, 18, 8, gold)
    c.rect(250, 100, 262, 250, gold)
    c.rect(196, 132, 316, 144, gold)
    for i in range(0, 22):
        t = i / 21.0
        x = 256 - 92 * math.sin(t * math.pi * 0.5)
        y = 170 + 76 * (1 - math.cos(t * math.pi * 0.5))
        c.circle(x, y, 7, gold)
        x2 = 256 + 92 * math.sin(t * math.pi * 0.5)
        c.circle(x2, y, 7, gold)
    c.poly([(164, 232), (190, 244), (172, 260), (152, 248)], gold)
    c.poly([(348, 232), (322, 244), (340, 260), (360, 248)], gold)
    # Star above the ring.
    pts = []
    for i in range(10):
        a = -math.pi / 2 + i * math.pi / 5
        r = 14 if i % 2 == 0 else 6
        pts.append((256 + math.cos(a) * r, 44 + math.sin(a) * r))
    c.poly(pts, gold)
    return c


if __name__ == "__main__":
    import os
    out = os.path.join(os.path.dirname(__file__), "..", "Assets", "Resources", "Flags")
    os.makedirs(out, exist_ok=True)
    greek().save(os.path.join(out, "greeks.png"))
    epirote().save(os.path.join(out, "epirote.png"))
    seleucid().save(os.path.join(out, "seleucid.png"))
    print("wrote flags to", out)
