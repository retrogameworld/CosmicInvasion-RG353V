#!/usr/bin/env python3
"""CI-RG353V texture converter (the first version, for an x86 PC; the setup uses the C# port in patcher/TexConv.cs).

Rewrites the game's Color (32-bit) .zxnb textures into the carriers our FNA3D build reads
with CI_TEXFORMATS=1 (see patches/fna3d_ci_formats.py):
  - palette-indexed sprite sheets (their .zpbn names a ...Palette): only the red channel
    (the palette index) as 1 byte per pixel, labelled Dxt3. Lossless.
  - everything else: ASTC 4x4, labelled Dxt5 (astcenc -medium; Content/Fonts -thorough:
    grey glyphs + alpha, 4096x4096 pages).
Writes only converted files into OUT (same relative paths). Tiny textures stay.
usage: convert_textures.py CONTENT_DIR OUT_DIR ASTCENC [JOBS] [ONLY_SUBDIR]
"""
import os, re, sys, zlib, struct, subprocess, tempfile, json
from multiprocessing import Pool
import numpy as np
from PIL import Image

SRC, OUT, ASTCENC = sys.argv[1], sys.argv[2], sys.argv[3]
JOBS = int(sys.argv[4]) if len(sys.argv) > 4 else 16
ONLY = sys.argv[5] if len(sys.argv) > 5 else None
COLOR, DXT1, DXT3, DXT5 = 0, 4, 5, 6

def v7(x, k):
    r = s = 0
    while True:
        b = x[k]; k += 1; r |= (b & 0x7f) << s; s += 7
        if b < 0x80: return r, k

def parse(x):
    k = 10
    n, k = v7(x, k)
    for _ in range(n):
        l, k = v7(x, k); k += l + 4
    _, k = v7(x, k); _, k = v7(x, k)
    fmt, w, h, lv = struct.unpack_from('<iiii', x, k)
    head = k
    k += 16; levels = []
    for i in range(lv):
        sz = struct.unpack_from('<i', x, k)[0]; k += 4
        levels.append(x[k:k + sz]); k += sz
    return head, fmt, w, h, lv, levels, x[k:]

def build(x, head, fmt, w, h, levels, tail):
    body = x[:head] + struct.pack('<iiii', fmt, w, h, len(levels))
    for d in levels: body += struct.pack('<i', len(d)) + d
    body += tail
    body = body[:6] + struct.pack('<I', len(body)) + body[10:]
    c = zlib.compressobj(6, zlib.DEFLATED, -15)
    return c.compress(body) + c.flush()

def paletted_set():
    pal = set()
    for root, _, files in os.walk(SRC):
        for f in files:
            if not f.endswith('.zpbn'): continue
            try: x = zlib.decompress(open(os.path.join(root, f), 'rb').read(), -15)
            except Exception: continue
            strs = set(m.group().decode() for m in re.finditer(rb'[ -~]{4,}', x))
            if not any(s.endswith('Palette') for s in strs): continue
            for s in strs:
                if 'Texture' in s and 'Palette' not in s:
                    p = os.path.join(root, s.replace('\\', '/') + '.zxnb')
                    if os.path.exists(p): pal.add(os.path.normpath(p))
    return pal

def astc(rgba, w, h, preset='-medium'):
    with tempfile.TemporaryDirectory() as t:
        Image.frombuffer('RGBA', (w, h), rgba, 'raw', 'RGBA', 0, 1).save(t + '/i.png')
        subprocess.run([ASTCENC, '-cl', t + '/i.png', t + '/o.astc', '4x4', preset, '-j', '1', '-silent'],
                       check=True, stdout=subprocess.DEVNULL)
        d = open(t + '/o.astc', 'rb').read()[16:]
    assert len(d) == ((w + 3) // 4) * ((h + 3) // 4) * 16, (len(d), w, h)
    return d

def r8(rgba, w, h):
    a = np.frombuffer(rgba, np.uint8).reshape(h, w, 4)[:, :, 0]
    pw, ph = (w + 3) & ~3, (h + 3) & ~3
    out = np.zeros((ph, pw), np.uint8); out[:h, :w] = a
    return out.tobytes()

def work(job):
    path, isPal = job
    rel = os.path.relpath(path, SRC)
    try:
        x = zlib.decompress(open(path, 'rb').read(), -15)
        head, fmt, w, h, lv, levels, tail = parse(x)
        if fmt != COLOR or w * h < 64 * 64: return (rel, 'keep', 0, 0)
        new = []
        for i, d in enumerate(levels):
            lw, lh = max(w >> i, 1), max(h >> i, 1)
            new.append(r8(d, lw, lh) if isPal else astc(d, lw, lh, '-thorough' if rel.startswith('Fonts') else '-medium'))
        data = build(x, head, DXT3 if isPal else DXT5, w, h, new, tail)
        o = os.path.join(OUT, rel); os.makedirs(os.path.dirname(o), exist_ok=True)
        open(o, 'wb').write(data)
        return (rel, 'r8' if isPal else 'astc', sum(map(len, levels)), sum(map(len, new)))
    except Exception as e:
        return (rel, 'ERROR ' + repr(e), 0, 0)

if __name__ == '__main__':
    pal = paletted_set()
    jobs = []
    for root, _, files in os.walk(SRC):
        if ONLY and os.path.relpath(root, SRC).split(os.sep)[0] != ONLY: continue
        for f in files:
            if f.endswith('.zxnb'):
                p = os.path.normpath(os.path.join(root, f)); jobs.append((p, p in pal))
    print(len(jobs), 'textures,', sum(1 for _, p in jobs if p), 'paletted', flush=True)
    res = []
    with Pool(JOBS) as pool:
        for i, r in enumerate(pool.imap_unordered(work, sorted(jobs, key=lambda j: -os.path.getsize(j[0])))):
            res.append(r)
            if r[1].startswith('ERROR'): print(r, flush=True)
            if i % 100 == 0: print(i, flush=True)
    tot = {}
    for _, kind, a, b in res:
        t = tot.setdefault(kind.split()[0], [0, 0, 0]); t[0] += 1; t[1] += a; t[2] += b
    for k, (n, a, b) in tot.items(): print(k, n, 'files', a >> 20, 'MB ->', b >> 20, 'MB')
    json.dump(res, open(os.path.join(OUT, '.convert_report%s.json' % ('_' + ONLY if ONLY else '')), 'w'), indent=0)
