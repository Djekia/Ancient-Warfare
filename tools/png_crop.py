"""Minimal stdlib RGBA PNG crop utility (no Pillow dependency)."""
import argparse
import struct
import zlib


def read_png(path):
    with open(path, "rb") as fh:
        assert fh.read(8) == b"\x89PNG\r\n\x1a\n"
        chunks = []
        while True:
            size_data = fh.read(4)
            if not size_data:
                break
            size = struct.unpack(">I", size_data)[0]
            kind = fh.read(4)
            data = fh.read(size)
            fh.read(4)
            chunks.append((kind, data))
            if kind == b"IEND":
                break
    ihdr = next(d for k, d in chunks if k == b"IHDR")
    width, height, depth, color, comp, filt, inter = struct.unpack(">IIBBBBB", ihdr)
    assert depth == 8 and color == 6 and inter == 0, (depth, color, inter)
    raw = zlib.decompress(b"".join(d for k, d in chunks if k == b"IDAT"))
    stride = width * 4
    rows = []
    prev = bytearray(stride)
    pos = 0
    for _ in range(height):
        mode = raw[pos]
        row = bytearray(raw[pos + 1:pos + 1 + stride])
        pos += stride + 1
        for x in range(stride):
            a = row[x - 4] if x >= 4 else 0
            b = prev[x]
            c = prev[x - 4] if x >= 4 else 0
            if mode == 1:
                row[x] = (row[x] + a) & 255
            elif mode == 2:
                row[x] = (row[x] + b) & 255
            elif mode == 3:
                row[x] = (row[x] + ((a + b) >> 1)) & 255
            elif mode == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pr = a if pa <= pb and pa <= pc else b if pb <= pc else c
                row[x] = (row[x] + pr) & 255
            elif mode != 0:
                raise ValueError("bad filter " + str(mode))
        rows.append(row)
        prev = row
    return width, height, rows


def chunk(kind, data):
    return (struct.pack(">I", len(data)) + kind + data
            + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF))


def write_png(path, rows):
    h = len(rows)
    w = len(rows[0]) // 4
    out = bytearray(b"\x89PNG\r\n\x1a\n")
    out += chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0))
    out += chunk(b"IDAT", zlib.compress(b"".join(b"\x00" + bytes(r) for r in rows), 6))
    out += chunk(b"IEND", b"")
    with open(path, "wb") as fh:
        fh.write(out)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src")
    ap.add_argument("dst")
    ap.add_argument("--x", type=int, default=0)
    ap.add_argument("--y", type=int, default=0)
    ap.add_argument("--w", type=int, default=800)
    ap.add_argument("--h", type=int, default=300)
    ap.add_argument("--downsample", type=int, default=1,
                    help="integer box downsample factor applied after cropping")
    args = ap.parse_args()
    width, height, rows = read_png(args.src)
    x1, y1 = min(args.x, width), min(args.y, height)
    x2, y2 = min(x1 + args.w, width), min(y1 + args.h, height)
    cropped = [r[x1 * 4:x2 * 4] for r in rows[y1:y2]]
    factor = max(1, args.downsample)
    if factor > 1:
        small = []
        for y in range(0, len(cropped), factor):
            block = cropped[y:y + factor]
            row = bytearray()
            for x in range(0, len(cropped[0]) // 4, factor):
                for c in range(4):
                    total = 0
                    for r in block:
                        for k in range(factor):
                            idx = (x + k) * 4 + c
                            if idx < len(r):
                                total += r[idx]
                    row.append(total // (len(block) * factor))
            small.append(row)
        cropped = small
    write_png(args.dst, cropped)
    print("cropped {0}x{1} -> {2}".format(width, height, (len(cropped[0]) // 4, len(cropped))))


if __name__ == "__main__":
    main()
