"""Package copy spans and replacement bytes for one verified Terraria build."""
import gzip
import struct
import sys
from pathlib import Path

src, dst, output = map(Path, sys.argv[1:])
old, new = src.read_bytes(), dst.read_bytes()
index = {old[p:p + 24]: p for p in range(0, len(old) - 24, 128)}
pos = literal = 0
with gzip.open(output, "wb", compresslevel=9) as out:
    while pos + 24 <= len(new):
        at = index.get(new[pos:pos + 24])
        if at is None:
            pos += 1
            continue
        start = pos
        while start > literal and at and new[start - 1] == old[at - 1]:
            start -= 1
            at -= 1
        if literal < start:
            out.write(b"L" + struct.pack("<i", start - literal) + new[literal:start])
        size = pos + 24 - start
        for step in (65536, 1024, 32, 1):
            while (start + size + step <= len(new) and at + size + step <= len(old)
                   and new[start + size:start + size + step] == old[at + size:at + size + step]):
                size += step
        out.write(b"C" + struct.pack("<ii", at, size))
        literal = pos = start + size
    if literal < len(new):
        out.write(b"L" + struct.pack("<i", len(new) - literal) + new[literal:])
    out.write(b"E")
