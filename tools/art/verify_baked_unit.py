"""Sanity-check a baked unit asset (AWM1): pose counts, triangle counts, bounds, truncation.

Usage: python verify_baked_unit.py <unit.bytes> [...]
"""
import struct
import sys


def check(path):
    data = open(path, "rb").read()
    magic, idle, walk, attack = struct.unpack_from("<4s3B", data, 0)
    stride = 36 if magic == b"AWM2" else 28
    print(f"{path}\n  magic={magic!r} poses idle={idle} walk={walk} attack={attack} bytes={len(data)}")
    offset, max_verts, triangles, nan = 7, 0, set(), False
    for clip, count in (("idle", idle), ("walk", walk), ("attack", attack)):
        for index in range(count):
            start = offset
            verts, indices = struct.unpack_from("<HI", data, start)
            # AWM1: <6f4B (28B); AWM2: <8f4B (36B, includes UV).
            block = [struct.unpack_from("<3f", data, start + 6 + v * stride) for v in range(verts)]
            offset = start + 6 + verts * stride + indices * 2
            max_verts = max(max_verts, verts)
            triangles.add(indices // 3)
            nan = nan or any(value != value for point in block for value in point)
            if index == 0:
                print(f"  {clip}[0]: verts={verts} tris={indices // 3} "
                      f"x[{min(p[0] for p in block):.2f},{max(p[0] for p in block):.2f}] "
                      f"y[{min(p[1] for p in block):.2f},{max(p[1] for p in block):.2f}] "
                      f"z[{min(p[2] for p in block):.2f},{max(p[2] for p in block):.2f}]")
    print(f"  triangles per pose={sorted(triangles)} max verts={max_verts} nan={nan} "
          f"consumed={offset}/{len(data)}")


if __name__ == "__main__":
    for argument in sys.argv[1:]:
        check(argument)
