"""Assemble the showcase frames into a looping GIF with one shared palette (so only changed areas are stored)."""
import sys, os
from PIL import Image

src, out, width = sys.argv[1], sys.argv[2], int(sys.argv[3])
lines = [l.split() for l in open(os.path.join(src, "frames.txt")) if l.strip()]
names = [n for n, _ in lines]
times = [int(t) for _, t in lines]

def load(n):
    im = Image.open(os.path.join(src, n)).convert("RGB")
    h = round(im.height * width / im.width)
    return im.resize((width, h), Image.LANCZOS)

frames = [load(n) for n in names]

# A palette built from a spread of frames, so every ink colour is in it.
sample_idx = [int(i * (len(frames) - 1) / 11) for i in range(12)]
w, h = frames[0].size
sheet = Image.new("RGB", (w, h * len(sample_idx)))
for k, i in enumerate(sample_idx):
    sheet.paste(frames[i], (0, h * k))
base = sheet.quantize(colors=150, method=Image.Quantize.MEDIANCUT).getpalette()[:150 * 3]

# Reserve the pen colours (and their anti-aliased blends with the dark backgrounds) so ink stays vivid.
inks = [(0x3B, 0x8B, 0xFF), (0xFF, 0x45, 0x3A), (0xFF, 0xD6, 0x0A), (0x30, 0xD1, 0x58), (0xFF, 0x9F, 0x0A),
        (0x34, 0xC7, 0x59), (0xFF, 0xD8, 0x6B), (0xF0, 0xA0, 0x30)]
bgs = [(0x2E, 0x30, 0x35), (0x1E, 0x1F, 0x22), (0x26, 0x28, 0x2C)]
extra = []
for c in inks:
    extra.append(c)
    for bg in bgs:
        for a in (0.3, 0.55, 0.8):
            extra.append(tuple(round(bg[k] + (c[k] - bg[k]) * a) for k in range(3)))
extra = extra[:256 - 150]
flat = base + [v for c in extra for v in c]
flat += [0] * (768 - len(flat))
pal = Image.new("P", (1, 1))
pal.putpalette(flat)

q = [f.quantize(palette=pal, dither=Image.Dither.NONE) for f in frames]

# Drop frames identical to the previous one, adding their time to it.
keep, durs = [q[0]], []
last_t = times[0]
for i in range(1, len(q)):
    if q[i].tobytes() == keep[-1].tobytes():
        continue
    durs.append(times[i] - last_t)
    last_t = times[i]
    keep.append(q[i])
durs.append(1500)  # hold the last frame before looping
durs = [max(40, d) for d in durs]

keep[0].save(out, save_all=True, append_images=keep[1:], duration=durs, loop=0, optimize=False, disposal=1)
print(f"{len(keep)} frames, {sum(durs)/1000:.1f}s, {os.path.getsize(out)/1e6:.2f} MB")
