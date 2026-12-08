"""Generate the bundled starter animations (original, procedural, MIT with the project).

Usage: python generate.py [--check] <out-dir>
Output is deterministic: the same bytes every run for the same Pillow (generated with Pillow 13.0.0;
other versions may quantise/encode differently, which makes --check report differences).
--check compares instead of writing. Both modes verify every animation loops: frame n (one past
the last) must equal frame 0 pixel for pixel.
"""
import io
import math
import random
import sys
from pathlib import Path

from PIL import Image, ImageDraw

W, H = 320, 170
SEED = 8122026


def quantize(img: Image.Image, colors: int = 32) -> Image.Image:
    return img.convert("RGB").quantize(colors=colors, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))


def ramp(stops, t):
    """Colour from evenly spaced stops, t in [0,1) wrapping."""
    t = (t % 1.0) * len(stops)
    i = int(t)
    return lerp(stops[i % len(stops)], stops[(i + 1) % len(stops)], t - i)


def band(v, levels):
    """Snap v in [0,1) to a flat band index."""
    return min(levels - 1, int(v * levels))


def plasma(extra: int = 0):
    frames, n = [], 32
    stops = [(20, 10, 70), (120, 20, 160), (230, 60, 130), (250, 170, 60), (60, 170, 200)]
    levels = 12
    palette = [ramp(stops, i / levels) for i in range(levels)]
    step = 5
    for f in range(n + extra):
        ph = 2 * math.pi * f / n
        img = Image.new("RGB", (W, H))
        px = img.load()
        for y in range(0, H, step):
            for x in range(0, W, step):
                v = (math.sin(x / 38 + ph) + math.sin(y / 27 - ph) + math.sin((x + y) / 52 + ph)
                     + math.sin(math.hypot(x - 160, y - 85) / 30 - ph))
                c = palette[band((v + 4) / 8 % 1.0 * 0.999 + 0.0005, levels)]
                for dy in range(step):
                    for dx in range(step):
                        if x + dx < W and y + dy < H:
                            px[x + dx, y + dy] = c
        frames.append(quantize(img))
    return frames, 60


def aurora(extra: int = 0):
    frames, n = [], 40
    bg = (4, 8, 24)
    for f in range(n + extra):
        ph = 2 * math.pi * f / n
        img = Image.new("RGB", (W, H), bg)
        d = ImageDraw.Draw(img)
        for layer, col in enumerate([(20, 140, 100), (40, 200, 140), (110, 90, 200)]):
            for x in range(0, W, 4):
                y0 = 55 + layer * 12 + 22 * math.sin(x / 55 + ph + layer) + 9 * math.sin(x / 23 - 2 * ph + layer * 2)
                h = 40 + 18 * math.sin(x / 40 - ph + layer)
                for k in range(4):
                    shade = lerp(bg, col, (1 - k / 4) * 0.9)
                    d.rectangle([x, y0 + k * h / 4, x + 3, y0 + (k + 1) * h / 4], fill=shade)
        rng = random.Random(SEED)
        for _ in range(26):
            sx, sy = rng.randrange(W), rng.randrange(100, H)
            d.point((sx, sy), fill=(150, 160, 200))
        frames.append(quantize(img, 48))
    return frames, 70


def starfield(extra: int = 0):
    n = 48
    rng = random.Random(SEED)
    stars = [(rng.uniform(-1, 1), rng.uniform(-1, 1), rng.randrange(n)) for _ in range(90)]
    frames = []
    for f in range(n + extra):
        img = Image.new("RGB", (W, H), (3, 4, 14))
        d = ImageDraw.Draw(img)
        for sx, sy, off in stars:
            z = 1 - ((f + off) % n) / n  # 1 far -> 0 near, loops exactly
            if z <= 0.02:
                continue
            x, y = 160 + sx * 160 / z * 0.18, 85 + sy * 85 / z * 0.18
            tail = 1 - z
            x2, y2 = 160 + sx * 160 / (z + 0.06) * 0.18, 85 + sy * 85 / (z + 0.06) * 0.18
            v = int(110 + 145 * tail)
            col = (v, v, 255 if tail > .4 else v + 20)
            d.line([x2, y2, x, y], fill=col, width=1 if tail < .6 else 2)
        frames.append(quantize(img, 24))
    return frames, 50


def synthwave_grid(extra: int = 0):
    n = 24
    frames = []
    horizon = 78
    for f in range(n + extra):
        img = Image.new("RGB", (W, H), (14, 4, 40))
        d = ImageDraw.Draw(img)
        for i in range(8):  # flat sky bands
            d.rectangle([0, i * horizon // 8, W, (i + 1) * horizon // 8], fill=lerp((14, 4, 40), (120, 20, 110), i / 8))
        d.ellipse([110, 22, 210, 122], fill=(255, 150, 60))
        d.rectangle([0, horizon, W, H], fill=(10, 2, 30))
        for k in range(-12, 13):  # perspective verticals
            d.line([160 + k * 8, horizon, 160 + k * 60, H], fill=(230, 40, 190))
        for j in range(8):  # scrolling horizontals
            t = (j + f / n) / 8
            y = horizon + (H - horizon) * t * t
            d.line([0, y, W, y], fill=(40, 220, 230))
        d.line([0, horizon, W, horizon], fill=(40, 220, 230))
        frames.append(quantize(img, 16))
    return frames, 60


def rain(extra: int = 0):
    n = 24
    rng = random.Random(SEED)
    drops = [(rng.randrange(W), rng.randrange(H), rng.choice([2, 3, 3, 4])) for _ in range(70)]
    frames = []
    for f in range(n + extra):
        img = Image.new("RGB", (W, H), (12, 20, 38))
        d = ImageDraw.Draw(img)
        d.rectangle([0, 150, W, H], fill=(18, 32, 58))
        for x, y0, sp in drops:
            y = (y0 + f * sp * H // n) % H
            col = (90, 140, 200) if sp > 2 else (60, 100, 150)
            d.line([x, y, x - 2, y + 8 + sp], fill=col, width=1)
        frames.append(quantize(img, 12))
    return frames, 50


def embers(extra: int = 0):
    n = 48
    rng = random.Random(SEED)
    sparks = [(rng.randrange(W), rng.randrange(H), rng.choice([1, 2, 2, 3]), rng.uniform(0, 6.28), rng.choice([4, 6, 8]))
              for _ in range(60)]
    frames = []
    glow = [lerp((20, 4, 2), (80, 14, 4), i / 5) for i in range(6)]
    for f in range(n + extra):
        img = Image.new("RGB", (W, H), (10, 3, 2))
        d = ImageDraw.Draw(img)
        for i in range(6):
            d.rectangle([0, H - (i + 1) * 12, W, H], fill=glow[5 - i])
        for x, y0, sp, ph, amp in sparks:
            y = (y0 - f * sp * H / n) % H
            xx = x + amp * math.sin(2 * math.pi * f / n * sp + ph)
            heat = y / H
            col = (255, int(90 + 140 * (1 - heat)), int(20 + 80 * (1 - heat) ** 2))
            d.rectangle([xx, y, xx + 1, y + 1], fill=col)
        frames.append(quantize(img, 24))
    return frames, 60


def stickman(extra: int = 0):
    n = 16
    frames = []
    bg, ink, ground = (24, 28, 52), (240, 240, 250), (60, 70, 110)
    for f in range(n + extra):
        t = 2 * math.pi * f / n
        img = Image.new("RGB", (W, H), bg)
        d = ImageDraw.Draw(img)
        d.rectangle([0, 138, W, H], fill=ground)
        # figure walks in place; scenery marks slide left for the sense of travel
        for k in range(8):
            mx = (k * 48 - f * 48 / n) % (8 * 48) - 24
            d.rectangle([mx, 146, mx + 14, 148], fill=(90, 100, 150))
        cx, hip_y = 160, 98
        bob = abs(math.sin(t)) * -3
        hip = (cx, hip_y + bob)
        neck = (cx + 2, hip_y - 36 + bob)
        for side in (0, math.pi):
            a = math.sin(t + side) * 0.7
            knee = (hip[0] + math.sin(a) * 18, hip[1] + math.cos(a) * 20)
            lift = max(0, math.sin(t + side + math.pi / 2)) * 8
            foot = (knee[0] + math.sin(a * 0.6) * 14 + 3, min(138, knee[1] + 18 - lift * 0.5))
            d.line([hip, knee, foot], fill=ink, width=4)
            sh = (neck[0], neck[1] + 6)
            ea = -math.sin(t + side) * 0.8
            elbow = (sh[0] + math.sin(ea) * 14, sh[1] + math.cos(ea) * 14)
            hand = (elbow[0] + math.sin(ea + 0.4) * 13, elbow[1] + math.cos(ea + 0.4) * 13)
            d.line([sh, elbow, hand], fill=ink, width=4)
        d.line([hip, neck], fill=ink, width=4)
        d.ellipse([neck[0] - 11, neck[1] - 22, neck[0] + 11, neck[1] + 0], outline=ink, width=4)
        frames.append(quantize(img, 8))
    return frames, 60


ANIMATIONS = {
    "plasma": plasma,
    "aurora": aurora,
    "starfield": starfield,
    "synthwave-grid": synthwave_grid,
    "rain": rain,
    "embers": embers,
    "stickman": stickman,
}


def encode(frames, delay):
    buf = io.BytesIO()
    frames[0].save(buf, format="GIF", save_all=True, append_images=frames[1:], duration=delay,
                   loop=0, disposal=1, optimize=False)
    return buf.getvalue()


def verify_loop(name, fn):
    """Frame n (one past the end) must equal frame 0, so the last frame flows into the first."""
    frames, _ = fn(extra=1)
    return frames[-1].convert("RGB").tobytes() == frames[0].convert("RGB").tobytes()


def main(argv):
    check = "--check" in argv
    args = [a for a in argv if a != "--check"]
    if len(args) != 1:
        print(__doc__)
        return 2
    out = Path(args[0])
    bad = 0
    for name, fn in ANIMATIONS.items():
        if not verify_loop(name, fn):
            print("not seamless:", name)
            bad = 1
        frames, delay = fn()
        data = encode(frames, delay)
        target = out / (name + ".gif")
        if check:
            if not target.exists() or target.read_bytes() != data:
                print("differs:", target)
                bad = 1
        else:
            out.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
            print(f"{name}: {len(frames)} frames, {delay} ms, {len(data)} bytes")
    return bad


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
