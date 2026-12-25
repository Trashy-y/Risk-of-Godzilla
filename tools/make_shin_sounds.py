"""Builds every Shin Godzilla sound out of real recordings and packs them into a Wwise sound bank the game can load.
path/to/Blender/5.x/python/bin/python.exe tools/make_shin_sounds.py <folder of decoded recordings> [folder for .wav copies]
(any Python with numpy will do; Blender's own has it.) Writes Shin/Sounds.bytes, a gzipped .bnk for Wwise 2023.1 (bank version 150).
The recordings are CC0: animals, rockfalls, fire, steam and sparks from the USC / Sunset Editorial effects libraries on archive.org,
and wet and crunching impacts from OpenGameArt. They are not in this repository; docs/shin-sound-sources.txt lists them."""
import sys, os, gzip, struct, wave, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, "..", "Shin", "Sounds.bytes")
SR, RAW = 32000, 48000
rng = np.random.default_rng(1954)

# ---------------------------------------------------------------- tools

def T(seconds): return np.arange(int(seconds * SR)) / SR
def smooth(t, *points):
    x, y = zip(*points); c = np.interp(t, x, y); k = np.hanning(max(3, int(0.03 * SR))); return np.convolve(np.pad(c, len(k) // 2, "edge"), k / k.sum(), "valid")[:len(t)]
def band(x, low, high, soft=.35, sr=SR):
    """Zero-phase band filter with soft shoulders (in octaves)."""
    # Padded, or the filter's ringing would wrap round to the other end of the sound.
    pad = int(.08 * sr); size = len(x); x = np.pad(x, pad); n = len(x); f = np.fft.rfftfreq(n, 1 / sr); f[0] = 1e-3
    g = 1 / (1 + np.exp(-np.log2(f / max(low, 1e-2)) / soft * 3)) * (1 / (1 + np.exp(np.log2(f / high) / soft * 3)))
    return np.fft.irfft(np.fft.rfft(x) * g, n)[pad:pad + size]
def fade(x, a=.004, b=.03):
    x = x.copy(); i, j = max(1, int(a * SR)), max(1, int(b * SR)); x[:i] *= np.linspace(0, 1, i); x[-j:] *= np.linspace(1, 0, j) ** 2; return x
def norm(x, level=1.): return x * (level / (np.abs(x).max() + 1e-9))
def mix(seconds, *parts):
    out = np.zeros(int(seconds * SR))
    for at, x, g in parts:
        i = int(at * SR); x = x[:max(0, len(out) - i)]; out[i:i + len(x)] += x * g
    return out
def drive(x, amount): return np.tanh(x * amount) / np.tanh(amount)
def fft_convolve(x, h):
    n = len(x) + len(h) - 1; m = 1 << (n - 1).bit_length(); return np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(h, m), m)[:n]
def space(x, seconds, wet, dark=2500.):
    """The size of the world around him: a dark tail behind the sound. Keeps the length."""
    t = T(seconds); h = band(rng.standard_normal(len(t)) * np.exp(-t * 6.2 / seconds), 90, dark); h /= np.sqrt((h ** 2).sum())
    return x + wet * fft_convolve(x, h)[:len(x)]
def clean(x, keep=.08, block=2048):
    """Takes the steady hiss of an old recording out: every pitch is measured where the reel is quietest and turned down there."""
    hop = block // 4; win = np.hanning(block + 1)[:-1]; x = np.pad(x, block); at = np.arange(0, len(x) - block, hop)
    f = np.fft.rfft(np.stack([x[i:i + block] for i in at]) * win); p = np.abs(f); p2 = (p + np.roll(p, 1, 0) + np.roll(p, -1, 0)) / 3
    g = np.clip(1 - (2.2 * np.percentile(p2, 8, axis=0) / (p2 + 1e-9)) ** 2, keep, 1); y = np.fft.irfft(f * g, block) * win; out = np.zeros(len(x))
    for i, b in zip(at, y): out[i:i + block] += b
    return out[block:-block] / 1.5
REEL = {}
def cut(name, start, end, speed=1., low=45, high=14000, bend=((0, 0), (1, 0)), a=.01, b=.06):
    """A piece of a recording, slowed like tape (so it gets lower and bigger). bend: (part of the way through, semitones)."""
    if name not in REEL:
        x = np.load(os.path.join(sys.argv[1], name + ".npy")).astype(float); REEL[name] = clean(x) if name in NOISY else x
    x = REEL[name][int(start * RAW):int(end * RAW)]; x = band(x, 20, 14500, .2, RAW); step = speed * RAW / SR; n = int(len(x) / step)
    u, s = zip(*bend); r = step * 2 ** (np.interp(np.linspace(0, 1, n), u, s) / 12); p = np.cumsum(r); p = p[p < len(x) - 3]; i = p.astype(int); q = p - i; x = np.pad(x, 1)
    a0, a1, a2, a3 = x[i], x[i + 1], x[i + 2], x[i + 3]
    y = a1 + .5 * q * (a2 - a0 + q * (2 * a0 - 5 * a1 + 4 * a2 - a3 + q * (3 * (a1 - a2) + a3 - a0)))
    return norm(fade(band(y, low, high), min(a, len(y) / SR / 3), min(b, len(y) / SR / 2)))
NOISY = {"pig_squeal", "pig_snort", "crunch", "bodyfall", "bones", "heart", "donkey", "camel", "elephant", "bear", "tesla"}
def shaped(x, *points): return x * smooth(np.arange(len(x)) / SR, *points)
def follow(x, lead, amount=1.):
    """Makes one sound breathe with another."""
    k = np.hanning(int(.05 * SR)); e = np.convolve(np.abs(lead), k / k.sum(), "same"); e = e / e.max(); n = min(len(x), len(e)); return x[:n] * (1 - amount + amount * e[:n])
def sub(seconds, start, end, decay):
    """A little bass under the biggest impacts, below what the old recordings reach."""
    t = T(seconds); f = end + (start - end) * np.exp(-t / .08); return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / decay) * np.clip((seconds - t) / (.3 * seconds), 0, 1) * np.clip(t / .006, 0, 1)

# ---------------------------------------------------------------- pieces used again and again

def landed(x):
    """Starts a recorded impact at the moment it is felt, so it meets his foot or his teeth."""
    h = SR // 200; e = np.sqrt((x[:len(x) // h * h].reshape(-1, h) ** 2).mean(1)); i = max(0, int(np.argmax(e > e.max() * .5)) * h - h // 2); return fade(x[i:], .002, .05)
def rubble(at, seconds, speed, low=60, high=9000, decay=.35):
    x = cut("rocks", at, at + seconds * speed, speed, low, high); return x * np.exp(-np.arange(len(x)) / SR / decay)
def boom(seconds, speed, decay, high=1400):
    x = landed(cut("explosion", .27, .27 + seconds * speed, speed, 28, high, a=.003)); return x * np.exp(-np.arange(len(x)) / SR / decay)
def fall(k, speed): at = (4.78, 8.42, 11.32)[k % 3]; return landed(cut("bodyfall", at, at + .75, speed, 50, 7000, a=.004, b=.2))
def splat(k, speed=1., low=60): return landed(cut(f"impactsplat0{k % 8 + 1}", .08, (1., .95, .7, .75, 1.3, 1., .5, .65)[k % 8], speed, low, a=.003, b=.12))
def snap(k, speed=1., low=80): return landed(cut(*(("bones", 2.05, 2.45), ("bones", 4.98, 5.3), ("bones", 2.7, 2.95), ("impactcrunch03", .08, .7), ("impactcrunch01", .08, .6), ("impactcrunch04", .08, .8))[k % 6], speed, low, a=.002, b=.08))
def blood(at, seconds, speed=.8, low=90): return cut("gurgle", at, at + seconds * speed, speed, low, 7000)
def air(k, speed): at = (3.2, 5.45, 7.63, 9.78, 11.75)[k % 5]; return cut("whip_whoosh", at, at + .62, speed, 45, 9000, a=.02, b=.2)
def hiss(seconds, *loud, at=1., speed=.8): return shaped(cut("steam", at, at + seconds * speed, speed, 120), *loud)
def bright(x, amount, low=700, high=7000): return norm(x + amount * band(x, low, high))
def voice(seconds, size, wet, amount, edge, *layers): return drive(space(bright(mix(seconds, *layers), edge), size, wet), amount)

S = {}
def even(takes):
    """Turns the louder takes of a sound down towards the quietest, so repeats feel equally strong."""
    k = np.ones(SR // 10) * 10 / SR; e = [np.sqrt(np.convolve(band(x, 60, 9000) ** 2, k, "same").max()) for x in takes]; return [x * (min(e) / v) ** .8 for x, v in zip(takes, e)]
def add(name, db, spread, *takes): S[name] = (db, spread, even([fade(norm(x, .92), .003, min(.25, len(x) / SR * .25)) for x in takes]))
def many(n, f): return [f(i) for i in range(n)]

# ---------------------------------------------------------------- footsteps

# His second form steps twice as often as the others, so it is only a dull, dry thump and a scrape: anything wetter or sharper turns into a noise of its own.
add("step_2", -11, 160, *many(4, lambda i: band(mix(.5, (0, boom(.45, (1.1, 1.2, 1.05, 1.15)[i], .075, 700), 1.), (0, sub(.34, 92, 46, .07), .55), (.03, rubble(22 + 3 * i, .42, .8, 120, 2600, .11), .35)), 30, 3000)))
add("step_3", -8, 160, *many(3, lambda i: space(mix(1., (0, fall(i, .62), 1.), (0, boom(.9, .8, .16), .7), (.04, rubble(22 + 3 * i, .8, .8, 200, decay=.2), .4), (.03, splat(i + 3, .6), .25)), .7, .15)))
add("step_4", -6, 120, *many(3, lambda i: drive(space(mix(1.8, (0, boom(1.7, .55, .34, 900), 1.), (0, fall(i, .42), .75), (.05, rubble(23.5 + 4 * i, 1.6, .55, 90, 5000, .4), .6), (0, sub(1.2, 60, 31, .25), .5)), 1.5, .2), 1.3)))

# ---------------------------------------------------------------- his voice in each form

def strangled(seconds, *layers):
    """Form 2: pigs, slowed, through a throat full of blood."""
    v = norm(mix(seconds, *layers)); g = norm(follow(blood(.6 + rng.uniform(0, 4), seconds, .75, 140), v)); return drive(space(mix(seconds, (0, v, 1.), (0, g, .32)), .8, .14), 1.1)
add("cry_2", -5, 140,
    strangled(1.35, (0, cut("pig_snort", 2.6, 3.92, .98, 120, bend=((0, -3), (.4, 0), (1, -7)), b=.2), 1.), (.1, cut("pig_squeal", 2.6, 3.2, .52, 420, bend=((0, 0), (1, -5)), b=.3), .5)),
    strangled(1.2, (0, cut("pig_snort", .93, 1.9, .82, 120, bend=((0, 0), (1, -6)), b=.2), 1.), (.05, cut("pig_squeal", 0, .36, .42, 420, bend=((0, 0), (1, -4)), b=.25), .45)),
    strangled(1.1, (0, cut("pig_snort", 1.5, 2.4, .85, 120, bend=((0, -2), (.5, 1), (1, -6)), b=.2), 1.), (.1, cut("pig_squeal", 6.2, 6.75, .6, 420, bend=((0, 0), (1, -5)), b=.25), .5)))
add("wail_2", -3, 60, strangled(2.9, (0, cut("pig_snort", .62, 2.4, .64, 90, bend=((0, -4), (.35, 1), (1, -7)), b=.5), 1.), (.15, cut("pig_squeal", 2.2, 3.55, .5, 400, bend=((0, -3), (.4, 2), (1, -6)), b=.6), .6), (.3, cut("camel", 3.9, 5.6, .72, 80, 5000, ((0, 0), (1, -6)), .3, .8), .4)))
add("death_2", -3, 60, strangled(4.4, (0, cut("pig_squeal", 2.2, 3.55, .55, 400, bend=((0, 2), (1, -8)), b=.6), .7), (0, cut("pig_snort", .62, 2.4, .55, 90, bend=((0, 1), (1, -9)), b=.7), 1.), (2.6, cut("pig_snort", 4.3, 5.1, .46, 90, bend=((0, 0), (1, -6)), b=.7), .5)))

ELE = (2.24, 4.28)
def hoarse(seconds, *layers): return voice(seconds, 1.5, .16, 1.15, .8, *layers)
add("cry_3", -3, 120,
    hoarse(1.8, (0, cut("elephant", 2.24, 3.4, .74, 70, bend=((0, -3), (.3, 0), (1, -4)), b=.5), 1.), (.02, cut("bear", 3.3, 4.6, .78, 60, bend=((0, 0), (1, -4)), b=.5), .35)),
    hoarse(1.7, (0, cut("donkey", .05, 1.0, .6, 70, bend=((0, -2), (.4, 1), (1, -5)), b=.5), .45), (0, cut("bear", .3, 1.6, .85, 60, bend=((0, 0), (1, -5)), b=.5), 1.)),
    hoarse(1.6, (0, cut("elephant", .62, 1.95, .9, 70, bend=((0, 0), (1, -6)), b=.4), .3), (0, cut("bear", 6.95, 8.2, .85, 60, bend=((0, 1), (1, -4)), b=.4), 1.)))
add("roar_3", -2, 50, hoarse(3.6, (0, cut("elephant", *ELE, .62, 60, bend=((0, -4), (.35, 1), (1, -5)), a=.08, b=.8), 1.), (.1, cut("donkey", .05, 1.7, .52, 60, 6000, ((0, -3), (.4, 1), (1, -6)), .15, .9), .4), (0, cut("bear", 3.3, 5.7, .75, 50, bend=((0, -2), (.4, 0), (1, -5)), a=.1, b=.8), .35)))
add("death_3", -2, 50, hoarse(5., (0, cut("bear", 6.95, 9., .55, 45, bend=((0, 3), (1, -7)), b=1.2), 1.), (.05, cut("elephant", *ELE, .5, 55, bend=((0, 2), (.3, 0), (1, -9)), b=1.2), .45), (2.7, cut("donkey", 7., 7.85, .4, 60, 5000, ((0, 0), (1, -5)), .3, .8), .4)))

def bellow(seconds, *layers): return voice(seconds, 2.6, .2, 1.2, 2.2, *layers)
add("cry_4", -2, 90,
    bellow(2.7, (0, cut("elephant_slow", 24.75, 27.4, 1.05, 40, bend=((0, -2), (.3, 0), (1, -5)), a=.05, b=.8), 1.), (0, cut("elephant", *ELE, .72, 250, bend=((0, -2), (.3, 0), (1, -5)), a=.1, b=.8), .32), (.05, cut("gator_growl", 1.9, 3.7, .75, 30, bend=((0, 0), (1, -4)), a=.05, b=.8), .35)),
    bellow(2.6, (0, cut("elephant_slow", 18.8, 21.3, 1.05, 40, bend=((0, -1), (.4, 1), (1, -5)), a=.05, b=.8), 1.), (0, cut("bear", 3.3, 5.0, .62, 120, bend=((0, 0), (1, -5)), a=.1, b=.8), .32), (0, cut("bigcat_slow", 42.4, 44.4, .8, 40, bend=((0, 0), (1, -4)), a=.05, b=.8), .3)))
add("roar_4", -2, 40, bellow(5.6, (0, cut("elephant_slow", 24.7, 29.3, .92, 38, bend=((0, -4), (.3, 0), (.6, 0), (1, -6)), a=.15, b=1.2), 1.), (.15, cut("elephant", *ELE, .46, 180, bend=((0, -3), (.4, 2), (1, -5)), a=.4, b=1.3), .42),
    (.1, cut("camel", 3.8, 7., .66, 45, 4500, ((0, -4), (.35, 1), (1, -7)), .5, 1.4), .25), (.1, cut("gator_growl", 1.4, 3.85, .5, 28, bend=((0, 0), (1, -3)), a=.4, b=1.2), .4)))
add("death_4", 0, 40, bellow(6.9, (0, cut("elephant_slow", 30.8, 35.3, .78, 35, bend=((0, 2), (.4, 0), (1, -8)), a=.05, b=1.8), 1.), (.1, cut("elephant", *ELE, .4, 160, bend=((0, 2), (1, -8)), a=.2, b=2.), .35),
    (.1, cut("camel", 14., 17.6, .58, 40, 4000, ((0, 1), (1, -9)), .2, 2.), .3), (0, cut("gator_growl", 1.5, 3.85, .42, 26, bend=((0, 0), (1, -4)), a=.2, b=1.8), .35), (3.3, cut("gator_hiss", 14.2, 17.4, .9, 80, 5000, a=1., b=1.8), .22)))

# ---------------------------------------------------------------- attacks

add("bite", -1.5, 200, *many(3, lambda i: mix(.6, (0, air(i, 1.25)[:int(.14 * SR)], .3), (.09, snap(i, .9), 1.), (.1, splat(i + 1, .9), .75))))
add("chomp", -3, 120, *many(2, lambda i: space(mix(1.1, (0, air(i, 1.), .3), (.15, snap(3 + i, .62, 45), 1.), (.15, splat(4 * i, .7), .9), (.16, snap(i, .7), .8), (.15, boom(.7, .8, .1), .5)), .7, .15)))
add("hit", -4, 220, *many(3, lambda i: mix(.65, (0, splat((0, 4, 5)[i], .85), 1.), (0, fall(i, .8), .6), (.01, snap(i + 3, .8), .35))))
add("whoosh", -7, 220, *many(3, lambda i: cut("whip_whoosh", *((3.2, 3.62), (7.63, 8.05), (9.78, 10.2))[i], .6, 60, 5000, a=.05, b=.3)))
add("sweep", -7, 140, *many(3, lambda i: norm(mix(1.4, (0, air(i, .42), 1.), (.12, cut("swish", (12., 11., 13.1)[i], (12.55, 11.55, 13.65)[i], .45, 50, 2500, a=.2, b=.5), .4)))))
add("slam", -2, 140, *many(2, lambda i: drive(space(mix(1.8, (0, boom(1.6, .6, .26), 1.), (0, fall(i + 1, .5), .8), (.03, rubble(25 + 5 * i, 1.6, .6, 80, 7000, .35), .8), (0, sub(1., 80, 36, .18), .4)), 1.2, .2), 1.4)))
add("crash", -1, 90, *many(2, lambda i: drive(space(mix(3.2, (0, boom(3., .5, .5), 1.), (0, fall(i, .4), .7), (.05, rubble(27 + 6 * i, 3., .6, 70, 8000, .8), 1.), (.1, cut("rockslide", 8 + 9 * i, 9.6 + 9 * i, .55, 40, 1500, b=1.2), .4), (0, sub(1.8, 70, 28, .35), .45)), 1.8, .2), 1.4)))
add("crack", -4, 110, *many(2, lambda i: space(mix(1.6, (0, air(i + 1, 1.1)[:int(.12 * SR)], .4), (.08, landed(cut("whip_crack", 0, 1.1, (.8, .7)[i], 60, a=.001, b=.3)), 1.), (.085, boom(1.2, .7, .14), .7), (.1, rubble(30 + 4 * i, 1.1, .7, 150, decay=.25), .5)), 1.2, .2)))
add("stab", -1, 90, drive(space(mix(2.2, (0, snap(3, .55, 45), .9), (0, splat(0, .6), .7), (0, boom(2., .55, .32), 1.), (.03, rubble(36, 2., .6, 80, 8000, .45), .9), (0, sub(1.3, 80, 32, .25), .4)), 1.5, .2), 1.4))
add("gush", -4, 100, *many(2, lambda i: norm(mix(2.3, (0, shaped(blood(1. + 4.5 * i, 2.2, .85), (0, 0), (.06, 1), (1.3, .8), (2.2, 0)), 1.), (0, splat(4, .6), .8), (.35, splat(1, .55), .5), (.8, splat(5 - i, .5), .4), (1.3, splat(2, .5), .3)))))
add("slide", -4, 120, norm(mix(1.9, (0, shaped(cut("rocks", 31., 32.5, .8, 60, 3000), (0, 0), (.06, 1), (.9, .7), (1.8, 0)), .8), (0, shaped(blood(3., 1.8, .7), (0, 0), (.08, 1), (1.8, 0)), .6), (0, fall(1, .6), .8))))
add("steam", -4, 80, norm(mix(2.8, (0, hiss(2.7, (0, 0), (.08, 1), (1.5, .7), (2.7, 0)), 1.), (0, shaped(cut("gator_hiss", 2.2, 4.8, 1., 60, 6000), (0, 0), (.1, 1), (2.6, 0)), .6))))

# ---------------------------------------------------------------- his atomic breath and beams

def arcs(at, seconds, speed, low=60, high=12000, **k): return cut("lightning", at, at + seconds * speed, speed, low, high, **k)
# Slow: the light climbs his back (0 to 1.8 s), smoke pours out (1.8 to 3.1 s), and a whine rises until the beam cuts it off (5.4 s).
add("breath_gather", -1, 0, drive(norm(mix(5.8, (0, shaped(cut("fire", 5, 9.1, .7, 35, 700), (0, .05), (1.8, .5), (3.2, .8), (5.4, 1), (5.8, .7)), .7), (0, shaped(cut("tesla", 5, 10.8, 1., 50, 5000, ((0, -16), (.35, -10), (.9, 7), (1, 8))), (0, 0), (1.6, .3), (3.2, .35), (5.3, 1), (5.7, 0)), .5),
    (.2, shaped(cut("gator_growl", 1.4, 3.85, .5, 28, bend=((0, -4), (1, 2))), (0, 0), (1.4, .9), (3., 1), (4.8, 0)), .8), (1.7, shaped(cut("steam", 1, 5, 1., 120, 6000), (0, 0), (.35, 1), (1.5, .8), (2.4, .2), (4., 0)), .6))), 1.2))
# The smoke catches: a deep whoomp, then a furnace that tightens towards the end.
add("breath_fire", -1, 40, drive(space(mix(3.6, (0, boom(2.4, .42, .5, 700), 1.), (0, sub(1.6, 85, 27, .4), .5), (0, shaped(cut("flame", 60.5, 63.4, .8, 40, 8000, ((0, -5), (.6, -2), (1, 5))), (0, 0), (.15, 1), (2.6, .9), (3.5, 0)), 1.), (0, shaped(cut("rocket", 34, 36.4, .66, 30, 2500, ((0, -4), (1, 4))), (0, 0), (.4, .8), (2.8, 1), (3.5, 0)), .6), (.1, rubble(24, 2.4, .5, 60, 4000, .9), .35)), 1.8, .2), 1.4))
add("breath_open", 0, 40, drive(space(mix(2.4, (0, boom(2.2, .5, .4), 1.), (0, cut("flame", 17.7, 19.4, .75, 40, a=.004, b=.9), .9), (0, arcs(.03, 1.8, .7, a=.003, b=.8), .6), (0, sub(1.5, 110, 30, .3), .5)), 1.9, .2), 1.4))
def beam(seconds, at, *loud):
    """The breath itself: a flamethrower, a rocket and a lightning machine at once."""
    a = shaped(cut("flame", 60 + at, 60 + at + seconds * .8, .8, 40, 9000), *loud); b = shaped(cut("rocket", 32, 32 + seconds * .7, .7, 35, 5000), *loud); c = shaped(arcs(18.6, seconds, .9, 90, 9000), *loud); return norm(drive(bright(mix(seconds, (0, a, .7), (0, b, .4), (0, c, 1.)), 1.8, 600, 9000), 1.4))
add("breath_beam", 0, 0, beam(6.2, 0, (0, 0), (.12, 1), (5.6, 1), (6.2, 0)))
add("breath_end", -6, 40, norm(mix(1.9, (0, shaped(cut("rocket", 14.2, 15.8, .85, 40, 5000, ((0, 0), (1, -9))), (0, 1), (.3, .7), (1.8, 0)), .9), (.05, hiss(1.8, (0, 0), (.15, .8), (1.8, 0)), .6))))
def sputter():
    x = beam(1.4, 8, (0, 0), (.04, 1), (1.05, .9), (1.4, 0)); t = np.arange(len(x)) / SR; return norm(mix(1.4, (0, x * smooth(t, (0, 1), (.2, .9), (.27, .15), (.36, 1), (.5, .8), (.56, .1), (.7, .9), (.84, .7), (.9, .1), (1., .8), (1.4, .3)), 1.), (0, splat(5, .7), .4), (.55, splat(1, .6), .35)))
add("sputter", -1, 60, sputter())
def ray(at, seconds, speed, drop): return norm(space(mix(seconds, (0, arcs(at, seconds, speed, 110, bend=((0, 5), (.25, 0), (1, drop)), a=.002, b=seconds * .6), 1.), (0, cut("sparks", .15, .15 + seconds, 1., 300, a=.002, b=seconds * .7), .5), (0, landed(cut("whip_crack", 0, .8, 1.3, 200, a=.001, b=.3)), .5)), .8, .15, 5000))
add("dorsal", -2, 160, ray(.03, 1., 1., -9), ray(7.02, 1., 1.1, -9), ray(1.36, 1., .95, -10))
add("dorsal_charge", -4, 60, norm(mix(1.45, (0, shaped(cut("tesla", 12, 14.4, 1., 80, 8000, ((0, -8), (.85, 12), (1, 12))), (0, 0), (1.2, 1), (1.4, 0)), .8), (0, shaped(arcs(14., 1.4, 1., 200, bend=((0, -5), (1, 5))), (0, 0), (1.2, 1), (1.4, 0)), .7))))
add("ray", -4, 200, ray(.03, .6, 1.35, -7), ray(7.02, .6, 1.5, -7))
add("zap", -8, 200, *many(3, lambda i: norm(mix(.42, (0, cut("sparks", (.15, 2.9, 3.1)[i], (.55, 3.3, 3.5)[i], 1., 250, a=.001, b=.25), 1.), (0, arcs((.8, 2.05, 7.05)[i], .35, 1.4, 200, a=.001, b=.25), .7)))))
add("pulse", -4, 80, drive(space(mix(2., (0, boom(1.9, .5, .3), 1.), (0, hiss(1.8, (0, 1), (.2, .8), (1.8, 0)), .5), (0, cut("flame", 6.7, 8.2, .9, 50, a=.004, b=.9), .6)), 1.5, .2), 1.4))

# ---------------------------------------------------------------- growing

def beat(k): at = (4.08, 6.18, 9.5)[k]; return cut("heart", at, at + .5, .62, 32, 700, b=.2)
add("ready", -3, 0, space(mix(2.4, (0, beat(0), 1.), (1.05, beat(0), 1.), (0, sub(.4, 62, 40, .1), .4), (1.05, sub(.4, 62, 40, .1), .4), (.4, shaped(cut("gator_growl", 4.8, 6.3, .85, 40, bend=((0, 0), (1, 2))), (0, 0), (.9, 1), (1.75, 0)), .3)), .9, .15))
def rend(at, seconds, speed):
    """Skin giving way."""
    x = cut("crunch", at, at + seconds * speed, speed, 160); return shaped(x, (0, 0), (seconds * .4, 1), (seconds * .7, .9), (seconds, 0))
def bones(seconds, *when): return mix(seconds, *[(at, snap(k + n, .75), g) for n, (at, k, g) in enumerate(when)])
add("adapt", -5, 40, norm(space(mix(1.7, (0, splat(4, .55), .6), (.1, bones(1.4, (0, 0, 1.), (.35, 1, .8), (.6, 0, .7), (.95, 1, .5)), .9), (.05, cut("tesla", 20, 21.6, 1., 80, 4000, ((0, -12), (1, 0)), .8, .5), .3)), .9, .2)))
add("tear", -5, 60, drive(space(mix(2.4, (0, rend(3.6, 2.2, .72), 1.), (.15, splat(4, .5), .7), (.7, splat(0, .55), .8), (1.2, splat(5, .5), .7), (.4, bones(1.5, (0, 0, .8), (.5, 1, .9), (.9, 0, .8)), .7), (0, shaped(blood(5., 2.3, .7), (0, 0), (.8, 1), (2.3, 0)), .5)), 1.2, .15), 1.3))
add("heave", -4, 180, *many(3, lambda i: space(mix(1.3, (0, splat((2, 5, 4)[i], .5), 1.), (.08, bones(1.1, (0, i, .8), (.22, i + 1, .7), (.5, i, .5)), .8), (0, shaped(blood(1 + 3 * i, 1.1, .7), (0, 0), (.2, 1), (1.1, 0)), .6), (0, boom(.9, .55, .18, 500), .5)), .9, .15)))
add("sprout", 0, 80, norm(space(mix(1.7, (0, rend(.2, 1.2, .8), .6), (.1, bones(1.5, (0, 3, .8), (.18, 0, .9), (.4, 1, 1.), (.62, 4, .8), (.85, 0, .7), (1.05, 2, .5)), 1.), (.05, splat(1, .55), .6), (.6, splat(6, .6), .5)), 1., .15)))
add("emerge", -2, 60, drive(space(mix(2.9, (0, boom(2.4, .5, .4), .9), (0, splat(0, .5), 1.), (.3, splat(4, .45), .8), (.1, bones(1.8, (0, 3, 1.), (.3, 1, .8), (.7, 0, .8), (1.2, 1, .5)), .7), (.1, hiss(2.6, (0, 1), (.6, .7), (2.6, 0)), .35), (.2, shaped(blood(6., 2.5, .7), (0, 1), (2.5, 0)), .5), (0, sub(1.5, 80, 30, .3), .4)), 1.6, .2), 1.4))
add("burn", -7, 40, norm(mix(3.5, (0, shaped(cut("fire", 20, 23., .88, 45, 9000), (0, 0), (.5, 1), (2.4, .9), (3.4, 0)), 1.), (0, shaped(cut("steam", 2, 4.7, .8, 700), (0, 0), (.4, 1), (3.3, 0)), .3))))

# ---------------------------------------------------------------- the bank

def fnv(text):
    h = 2166136261
    for c in text.lower().encode(): h = (h * 16777619) & 0xFFFFFFFF; h ^= c
    return h
BUS, MIXER, FALLOFF, BANK = 436743010, fnv("shin_mixer"), fnv("shin_falloff"), fnv("shin_godzilla")  # the bus is the game's own "Character"
u32 = lambda v: struct.pack("<I", v); f32 = lambda *v: struct.pack(f"<{len(v)}f", *v)
def wem(x):
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2").tobytes(); fmt = struct.pack("<HHIIHHHHI", 0xFFFE, 1, SR, SR * 2, 2, 16, 6, 0, 0x4101)
    body = b"WAVE" + b"fmt " + u32(len(fmt)) + fmt + b"data" + u32(len(pcm)) + pcm; return b"RIFF" + u32(len(body)) + body
def node(parent, props=(), spread=(), bus=0, place=b"\0\0", limits=b"\0\0\0\0\0\0"):
    """What every Wwise sound object shares: effects, output, properties, positioning, voice limits, states and game-driven curves."""
    b = b"\0\0\0\0" + u32(bus) + u32(parent) + b"\0"
    b += bytes([len(props)]) + bytes(k for k, _ in props) + b"".join(f32(v) if isinstance(v, float) else u32(v) for _, v in props)
    b += bytes([len(spread)]) + bytes(k for k, _ in spread) + b"".join(f32(*v) for _, v in spread)
    return b + place + b"\0\0\0\0" + limits + b"\0\0" + b"\0\0"
def points(*p): return struct.pack("<BH", 0, len(p)) + b"".join(f32(a, b) + u32(4) for a, b in p)

objects, media, containers = [], [], []
def obj(kind, id_, body): objects.append(struct.pack("<BII", kind, len(body) + 4, id_) + body)
# He is enormous: full volume out to 25 m, then fading and dulling until 220 m.
curves = [struct.pack("<BH", 2, 4) + b"".join(f32(a, b) + u32(4) for a, b in ((0, 0), (25, 0), (90, -.55), (220, -1))),
          points((0, 0), (25, 0), (220, 45))]
obj(14, FALLOFF, b"\0\0" + bytes([0, 0xFF, 0xFF, 1, 0xFF, 0xFF, 0xFF] + [0xFE] * 12) + bytes([len(curves)]) + b"".join(curves) + b"\0\0")
for name, (db, spread, takes) in S.items():
    box = fnv("shin_box_" + name); containers.append(box); ids = []
    for k, x in enumerate(takes):
        sid, mid = fnv(f"shin_sound_{name}_{k}"), fnv(f"shin_media_{name}_{k}") & 0x3FFFFFFF; data = wem(x); media.append((mid, data)); ids.append(sid)
        obj(2, sid, u32(0x00010001) + b"\0" + u32(mid) + u32(len(data)) + b"\0" + node(box, limits=b"\0\1\0\0\0\0"))
    obj(5, box, node(MIXER, ((0, float(db)),), ((1, (-float(spread), float(spread))),) if spread else (), limits=b"\0\0\0\0\3\x0c")
        + struct.pack("<HHHfffHBBBB", 1, 0, 0, 1000., 0., 0., 1, 0, 0, 0, 0x12) + u32(len(ids)) + b"".join(map(u32, sorted(ids)))
        + struct.pack("<H", len(ids)) + b"".join(u32(i) + u32(50000) for i in ids))
obj(7, MIXER, node(0, ((0, 3.), (0x55, FALLOFF)), bus=BUS, place=b"\x07\x0a\0", limits=b"\0\0\0\0\3\x08") + u32(len(containers)) + b"".join(map(u32, sorted(containers))))
for name in S:
    act, event = fnv("shin_act_" + name), fnv("Play_shin_" + name)
    obj(3, act, struct.pack("<H", 0x0403) + u32(fnv("shin_box_" + name)) + b"\0\0\0\4" + u32(BANK) + u32(0)); obj(4, event, b"\1" + u32(act))

index, data = b"", b""
for mid, blob in sorted(media): data += b"\0" * (-len(data) % 16); index += u32(mid) + u32(len(data)) + u32(len(blob)); data += blob
def chunk(tag, body): return tag + u32(len(body)) + body
head = struct.pack("<IIIIII", 150, BANK, 0x17705D3E, 16, 6894, 0) + bytes(16)
head += b"\0" * (-(8 + len(head) + 8 + len(index) + 8) % 16)
bank = chunk(b"BKHD", head) + chunk(b"DIDX", index) + chunk(b"DATA", data) + chunk(b"HIRC", u32(len(objects)) + b"".join(objects))
with open(OUT, "wb") as f: f.write(gzip.compress(bank, 9, mtime=0))
print(len(S), "sounds,", len(media), "takes,", round(sum(len(d) for _, d in media) / SR / 2, 1), "seconds, bank", len(bank), "packed", os.path.getsize(OUT))
if len(sys.argv) > 2:
    os.makedirs(sys.argv[2], exist_ok=True)
    for name, (_, _, takes) in S.items():
        for k, x in enumerate(takes):
            with wave.open(os.path.join(sys.argv[2], f"{name}_{k}.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype("<i2").tobytes())
