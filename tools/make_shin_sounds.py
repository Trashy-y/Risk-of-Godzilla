"""Synthesizes every Shin Godzilla sound from scratch and packs them into a Wwise sound bank the game can load.
path/to/Blender/5.x/python/bin/python.exe tools/make_shin_sounds.py [folder for .wav copies]
(any Python with numpy will do; Blender's own has it.) Writes Shin/Sounds.bytes, a gzipped .bnk for Wwise 2023.1 (bank version 150).
Nothing is sampled: the voices are noisy buzzing throats pushed through moving mouths, the rest is shaped noise and falling tones."""
import sys, os, gzip, struct, wave, numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); OUT = os.path.join(HERE, "..", "Shin", "Sounds.bytes")
SR = 24000
rng = np.random.default_rng(1954)

# ---------------------------------------------------------------- building blocks

def T(seconds): return np.arange(int(seconds * SR)) / SR
def curve(t, *points): x, y = zip(*points); return np.interp(t, x, y)
def smooth(t, *points):
    c = curve(t, *points); k = np.hanning(max(3, int(0.03 * SR))); return np.convolve(np.pad(c, len(k) // 2, "edge"), k / k.sum(), "valid")[:len(t)]
def wander(n, rate, amount=1.):
    """Slow random drift, about `rate` changes a second."""
    m = max(4, int(n / SR * rate) + 4); return amount * np.interp(np.linspace(0, m - 1, n), np.arange(m), rng.uniform(-1, 1, m))
def band(x, low, high, soft=.35):
    """Zero-phase band filter with soft shoulders (in octaves)."""
    # Padded, or the filter's ringing would wrap round to the other end of the sound.
    pad = int(.08 * SR); size = len(x); x = np.pad(x, pad); n = len(x); f = np.fft.rfftfreq(n, 1 / SR); f[0] = 1e-3
    g = 1 / (1 + np.exp(-np.log2(f / max(low, 1e-2)) / soft * 3)) * (1 / (1 + np.exp(np.log2(f / high) / soft * 3)))
    return np.fft.irfft(np.fft.rfft(x) * g, n)[pad:pad + size]
def noise(n): return rng.standard_normal(n)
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
    t = T(seconds); h = band(noise(len(t)) * np.exp(-t * 6.2 / seconds), 90, dark); h /= np.sqrt((h ** 2).sum())
    return x + wet * fft_convolve(x, h)[:len(x)]

def mouth(x, *frames, block=1024):
    """Filters x through a mouth whose resonances move. frames: (time, ((frequency, width, gain), ...))."""
    hop = block // 4; win = np.hanning(block + 1)[:-1]; f = np.fft.rfftfreq(block, 1 / SR); x_ = np.pad(x, block); out = np.zeros(len(x_))
    times = [k for k, _ in frames]; shapes = np.array([s for _, s in frames])
    for i in range(0, len(x_) - block, hop):
        now = (i - block / 2) / SR; g = np.full(len(f), .02)
        for r in range(shapes.shape[1]):
            c, w, a = (np.interp(now, times, shapes[:, r, k]) for k in range(3)); g = g + a / (1 + ((f - c) / w) ** 2)
        out[i:i + block] += np.fft.irfft(np.fft.rfft(x_[i:i + block] * win) * g, block) * win
    return out[block:block + len(x)] / 1.5

def throat(t, pitch, rough=.5, rattle=28., breath=.35, strain=1.):
    """A big wet throat: a buzzing source that jitters, drops an octave under strain and is chopped by loose flesh."""
    n = len(t); f = pitch * 2 ** (wander(n, 9, .05 * strain) + wander(n, 38, .016 * strain)); p = np.cumsum(f) / SR
    def buzz(p, bright): return sum(np.sin(2 * np.pi * k * p + k * k * .37) / k ** bright for k in range(1, 26))
    x = buzz(p, .95) + .8 * buzz(p * .5 + .13, 1.05) + .5 * buzz(p * 1.013 + .4, 1.) + .25 * buzz(p * 1.498, 1.2)
    flutter = np.cumsum(rattle * 2 ** wander(n, 6, .5)) / SR
    x *= 1 - rough * (.5 + .5 * np.sin(2 * np.pi * flutter)) ** 2
    x *= 1 + .5 * strain * band(noise(n), 5, 60) * 5
    return x / 3 + breath * band(noise(n), 250, 6500) * (1 - .6 * rough * (.5 + .5 * np.sin(2 * np.pi * flutter)))

def bubbles(seconds, count, low, high, long=.05):
    """Wet flesh and blood: many short tones that each slide up as a bubble closes."""
    out = np.zeros(int(seconds * SR))
    for _ in range(count):
        d = long * rng.uniform(.4, 1.6); t = T(d); f = np.exp(rng.uniform(np.log(low), np.log(high))); at = int(rng.uniform(0, max(.01, seconds - d)) * SR)
        x = np.sin(2 * np.pi * (f * t + f * rng.uniform(.4, 1.5) * t * t / d / 2)) * np.sin(np.pi * t / d) ** 1.5 * rng.uniform(.2, 1) ** 2
        out[at:at + len(x)] += x[:len(out) - at]
    return out
def crackle(seconds, rate, low, high, ring=.004, shape=None):
    """Sparse snaps, `rate` a second, as rubble, bone or fire."""
    n = int(seconds * SR); x = np.zeros(n); p = np.full(n, rate / SR) if shape is None else rate / SR * shape
    hit = rng.random(n) < p; x[hit] = rng.uniform(.15, 1, hit.sum()) ** 2 * rng.choice([-1, 1], hit.sum())
    t = T(ring * 8); return band(fft_convolve(x, noise(len(t)) * np.exp(-t / ring))[:n], low, high)
def thump(seconds, start, end, decay, bend=.06):
    t = T(seconds); f = end + (start - end) * np.exp(-t / bend); return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / decay) * np.clip((seconds - t) / (.3 * seconds), 0, 1)
def burst(seconds, low, high, decay, attack=.002):
    t = T(seconds); return norm(band(noise(len(t)), low, high)) * np.exp(-t / decay) * np.clip(t / attack, 0, 1)
def swish(seconds, low, high, peak=.55, sharp=3.):
    """Something heavy moving through air."""
    t = T(seconds); u = t / seconds; e = np.exp(-((u - peak) * sharp * 1.6) ** 2 * np.where(u > peak, 2.2, 1)); x = noise(len(t)); out = np.zeros(len(t))
    for k in range(5):
        c = low * (high / low) ** (k / 4); out += band(x, c * .75, c * 1.35) * np.exp(-((u - peak) * 5 + (2 - k) * .55) ** 2 * .5) / np.sqrt(c)
    return norm(out) * e

# ---------------------------------------------------------------- his voice in each form

A2 = ((420, 130, 1.), (1150, 240, .8), (2700, 500, .4)); O2 = ((760, 190, 1.), (1650, 330, .9), (3300, 700, .5))
A3 = ((280, 90, 1.), (820, 190, .7), (2100, 420, .28)); O3 = ((560, 150, 1.), (1250, 280, .8), (2600, 600, .4))
A4 = ((170, 60, 1.), (520, 130, .7), (1500, 350, .2)); O4 = ((360, 110, 1.), (880, 210, .8), (2100, 500, .3))

def gurgle(length, *pitch, loud, open_=(.1, .5), wet=1.):
    """Form 2: a strangled, bubbling squeal out of a throat full of blood."""
    t = T(length); p = smooth(t, *pitch); x = throat(t, p, .75, 19, .3, 1.5)
    x = mouth(x, (0, A2), (open_[0] * length, O2), (open_[1] * length, O2), (length, A2)) * smooth(t, *loud)
    b = norm(bubbles(length, int(70 * length), 180, 900, .06)) * smooth(t, *loud)
    return drive(space(norm(x) + .4 * wet * b, .9, .3), 1.4) * smooth(t, *loud) ** .5
def howl(length, *pitch, loud, open_=(.15, .7)):
    """Form 3: hoarse and cracking, a voice still being grown."""
    t = T(length); p = smooth(t, *pitch) * (1 + .22 * (wander(len(t), 7) > .62)); x = throat(t, p, .55, 25, .4, 1.25)
    x = mouth(x, (0, A3), (open_[0] * length, O3), (open_[1] * length, O3), (length, A3)) * smooth(t, *loud)
    low = np.sin(2 * np.pi * np.cumsum(p * .5) / SR) * smooth(t, *loud)
    return drive(space(norm(x) + .3 * low, 1.6, .4), 1.4) * (.12 + .88 * smooth(t, *loud) ** .7)
def roar(length, *pitch, loud, open_=(.12, .7)):
    """Form 4: a slow, enormous bellow with a metallic scream riding on top of it."""
    t = T(length); p = smooth(t, *pitch); e = smooth(t, *loud); x = throat(t, p, .45, 17, .3, 1.) + .55 * throat(t, p * 1.335, .6, 23, .1, 1.2)
    x = mouth(x, (0, A4), (open_[0] * length, O4), (open_[1] * length, O4), (length, A4))
    q = np.cumsum(p * 5.03) / SR; scream = np.sin(2 * np.pi * q + 2.2 * np.sin(2 * np.pi * q * .503)) * (.6 + .4 * band(noise(len(t)), 10, 70) * 8)
    scream = band(scream, 250, 3200) * np.clip(e * 1.5 - .5, 0, 1); sub = np.sin(2 * np.pi * np.cumsum(p * .5) / SR)
    return drive(space(norm(x) * e + .3 * scream + .34 * sub * e, 2.6, .5, 1900), 1.4) * (.15 + .85 * e ** .7)

# ---------------------------------------------------------------- the list: name -> (loudness in dB, pitch spread in cents, takes)

S = {}
def add(name, db, spread, *takes): S[name] = (db, spread, [fade(norm(x, .92), .003, min(.25, len(x) / SR * .25)) for x in takes])
def many(n, f): return [f(i) for i in range(n)]

add("step_2", -9, 200, *many(3, lambda i: mix(.5, (0, thump(.3, 130, 62, .07), .8), (0, burst(.3, 200, 1800, .045), .5), (.02, bubbles(.3, 26, 260, 1500, .035), .5))))
add("step_3", -8, 160, *many(3, lambda i: space(mix(.9, (0, thump(.6, 95, 44, .14), 1.), (0, burst(.5, 90, 1100, .07), .55), (.05, crackle(.6, 60, 400, 3500), .5), (.02, bubbles(.3, 12, 200, 900), .2)), .7, .25)))
add("step_4", -8, 120, *many(3, lambda i: drive(space(mix(1.7, (0, thump(1.3, 78, 29, .32, .08), 1.2), (0, burst(.9, 45, 700, .13), .7), (.03, crackle(1.3, 90, 250, 2800, .006, np.exp(-T(1.3) / .4)), .7), (.11, thump(.8, 50, 31, .2), .4)), 1.6, .4, 1200), 1.6)))

add("cry_2", -5, 140, gurgle(1.25, (0, 210), (.18, 430), (.6, 330), (1.25, 150), loud=((0, 0), (.08, 1), (.7, .75), (1.25, 0))), gurgle(1.1, (0, 280), (.25, 370), (.5, 460), (1.1, 170), loud=((0, 0), (.1, .9), (.55, 1), (1.1, 0))))
add("wail_2", -3, 60, gurgle(2.8, (0, 190), (.4, 460), (1.1, 390), (1.7, 520), (2.8, 120), loud=((0, 0), (.2, .8), (1.2, .7), (1.7, 1), (2.8, 0)), open_=(.08, .75)))
add("death_2", -3, 60, gurgle(4.2, (0, 360), (.5, 480), (1.4, 290), (2.4, 200), (4.2, 80), loud=((0, 0), (.1, 1), (1.2, .7), (2.4, .45), (3.3, .3), (4.2, 0)), open_=(.05, .4), wet=1.8))
add("cry_3", -4, 120, howl(1.7, (0, 95), (.25, 190), (.8, 170), (1.7, 85), loud=((0, 0), (.15, 1), (.9, .8), (1.7, 0))), howl(1.5, (0, 130), (.3, 160), (.7, 215), (1.5, 90), loud=((0, 0), (.2, .8), (.7, 1), (1.5, 0))))
add("roar_3", -2, 50, howl(3.4, (0, 85), (.5, 175), (1.4, 215), (2.2, 180), (3.4, 75), loud=((0, 0), (.35, .8), (1.3, 1), (2.3, .8), (3.4, 0)), open_=(.12, .75)))
add("death_3", -2, 50, howl(4.8, (0, 190), (.6, 225), (1.6, 150), (3., 110), (4.8, 48), loud=((0, 0), (.15, 1), (1.6, .75), (3., .45), (4.8, 0)), open_=(.05, .4)))
add("cry_4", -2, 90, roar(2.5, (0, 52), (.4, 88), (1.3, 80), (2.5, 44), loud=((0, 0), (.25, 1), (1.4, .8), (2.5, 0))), roar(2.3, (0, 60), (.5, 74), (1., 96), (2.3, 46), loud=((0, 0), (.3, .8), (1., 1), (2.3, 0))))
add("roar_4", -2, 40, roar(5.2, (0, 44), (.8, 82), (2., 104), (3.4, 86), (5.2, 38), loud=((0, 0), (.6, .75), (1.9, 1), (3.5, .8), (5.2, 0)), open_=(.14, .75)))
add("death_4", 0, 40, roar(6.6, (0, 92), (.8, 104), (2.4, 74), (4.2, 56), (6.6, 26), loud=((0, 0), (.25, 1), (2.3, .75), (4.2, .5), (6.6, 0)), open_=(.05, .5)))

add("bite", -7, 200, *many(3, lambda i: mix(.5, (0, swish(.16, 500, 2200, .7), .35), (.1, burst(.12, 900, 6000, .012), 1.), (.105, thump(.2, 210, 90, .04), .8), (.1, crackle(.2, 220, 900, 5000, .002), .8), (.12, bubbles(.3, 26, 300, 1700, .03), .5))))
add("chomp", -4, 120, *many(2, lambda i: space(mix(.9, (0, swish(.22, 300, 1500, .7), .4), (.15, burst(.2, 500, 4500, .025), 1.), (.15, thump(.5, 150, 52, .1), 1.2), (.16, crackle(.35, 200, 500, 4000, .003), 1.), (.2, bubbles(.5, 50, 200, 1200, .05), .6)), .8, .2)))
add("hit", -6, 220, *many(3, lambda i: mix(.55, (0, thump(.4, 170, 58, .08), 1.), (0, burst(.25, 300, 3200, .03), .8), (.01, bubbles(.35, 22, 200, 1100, .04), .5), (.01, crackle(.25, 120, 600, 4000, .002), .6))))
add("whoosh", -9, 220, *many(3, lambda i: swish(.65, 180, 1300, .28)))
add("sweep", -5, 140, *many(3, lambda i: drive(mix(1.3, (0, swish(1.2, 70, 620, .28, 2.4), 1.), (.03, swish(1.1, 240, 1500, .28, 3.4), .3)), 1.4)))
add("slam", -4, 140, *many(2, lambda i: drive(space(mix(1.6, (0, thump(1.1, 110, 36, .22), 1.2), (0, burst(.7, 70, 1500, .1), .9), (.02, crackle(1.2, 160, 300, 4200, .005, np.exp(-T(1.2) / .35)), .8), (.04, bubbles(.5, 30, 160, 800), .3)), 1.3, .35), 1.7)))
add("crash", -3, 90, *many(2, lambda i: drive(space(mix(2.7, (0, thump(2., 90, 26, .42, .1), 1.4), (0, burst(1.2, 45, 1200, .19), 1.), (.03, crackle(2.2, 230, 200, 3600, .007, np.exp(-T(2.2) / .55)), 1.), (.16, thump(1.2, 60, 30, .3), .6)), 2.2, .45, 1500), 2.1)))
add("crack", -2, 110, *many(2, lambda i: space(mix(1.5, (0, swish(.12, 300, 2600, .8), .5), (.08, burst(.3, 1200, 11000, .012, .0005), 1.6), (.082, thump(1., 160, 38, .2), 1.), (.09, crackle(1., 170, 400, 5000, .004, np.exp(-T(1.) / .25)), .8)), 1.5, .4, 4000)))
add("stab", -1, 90, drive(space(mix(2., (0, burst(.25, 700, 7000, .02), 1.), (0, thump(1.4, 120, 32, .3), 1.3), (.02, crackle(1.6, 260, 250, 4200, .006, np.exp(-T(1.6) / .4)), 1.1)), 1.8, .4), 1.8))

def gush():
    t = T(2.1); e = smooth(t, (0, 0), (.08, 1), (1.3, .8), (2.1, 0)); return norm(band(noise(len(t)) * (1 + .7 * wander(len(t), 30)), 160, 2600)) * e * .8 + norm(bubbles(2.1, 330, 170, 1400, .06)) * e
add("gush", -4, 100, gush(), gush())
def slide():
    t = T(1.7); e = smooth(t, (0, 0), (.06, 1), (.9, .7), (1.7, 0)); return norm(band(noise(len(t)) * (1 + 1.2 * wander(len(t), 45)), 70, 900)) * e + .5 * norm(crackle(1.7, 260, 300, 3500)) * e + .5 * norm(bubbles(1.7, 130, 160, 800)) * e
add("slide", -4, 120, slide())
def steam(length, *loud):
    t = T(length); e = smooth(t, *loud); return norm(band(noise(len(t)), 1300, 11000) * (1 + .35 * wander(len(t), 14))) * e + .7 * norm(band(noise(len(t)) * (1 + .6 * wander(len(t), 9)), 90, 520)) * e
add("steam", -5, 80, steam(2.6, (0, 0), (.1, 1), (1.5, .75), (2.6, 0)))

def beam(length, base, *loud, shake=0.):
    """The breath itself: a torn chord, a whine that never settles and a wall of heat."""
    t = T(length); n = len(t); e = smooth(t, *loud); f = base * 2 ** wander(n, 11, .03 + shake * .2); p = np.cumsum(f) / SR
    saw = lambda p: 2 * ((p % 1) - .5)
    x = saw(p) + .8 * saw(p * 1.506) + .7 * saw(p * 2.01 + .3) + .5 * saw(p * 4.03) * (.6 + .4 * np.sin(2 * np.pi * 31 * t))
    whine = np.sin(2 * np.pi * p * 13.02 + 3 * np.sin(2 * np.pi * p * 1.5)) + .6 * np.sin(2 * np.pi * p * 17.4 + 2 * np.sin(2 * np.pi * 7.3 * t))
    heat = band(noise(n), 60, 420) * 3 + .8 * band(noise(n), 1500, 9000)
    x = norm(band(x, 50, 3800)) * .8 + .13 * whine + .5 * norm(heat); return drive(x * (1 - shake * (.5 + .5 * wander(n, 26))), 1.9) * e
t_ = T(3.4); swell = smooth(t_, (0, .02), (1.3, .25), (2.1, .55), (3.05, 1), (3.4, .8))
rise = np.sin(2 * np.pi * np.cumsum(curve(t_, (0, 38), (2., 60), (3.1, 180), (3.4, 190))) / SR) * swell + .5 * norm(band(noise(len(t_)), 90, 900)) * swell + .35 * norm(crackle(3.4, 210, 500, 6000, .003, swell)) * swell
add("breath_gather", -4, 0, mix(3.4, (0, drive(rise, 1.6), .8), (0, mouth(throat(t_, curve(t_, (0, 40), (3.4, 66)), .85, 13, .5), (0, A4), (3.4, O4)) * swell, .35)))
add("breath_open", -2, 40, drive(space(mix(2.2, (0, thump(1.6, 170, 30, .35, .09), 1.3), (0, burst(1.3, 120, 6500, .22), .9), (0, beam(1.6, 92, (0, 1), (.3, .8), (1.6, 0)), .7)), 1.9, .4, 3500), 1.8))
add("breath_beam", -3, 0, beam(6.2, 82, (0, 0), (.15, 1), (5.6, 1), (6.2, 0)))
t_ = T(1.7); down = smooth(t_, (0, 1), (.25, .7), (1.7, 0))
add("breath_end", -6, 40, mix(1.7, (0, np.sin(2 * np.pi * np.cumsum(curve(t_, (0, 170), (.5, 70), (1.7, 34))) / SR) * down, .7), (0, steam(1.7, (0, .8), (.4, .7), (1.7, 0)), .5)))
add("sputter", -3, 60, beam(1.35, 118, (0, 0), (.05, 1), (1., .9), (1.35, 0), shake=.8))
def ray(length, start, end):
    t = T(length); p = np.cumsum(end + (start - end) * np.exp(-t / .07)) / SR; x = np.sin(2 * np.pi * p + 2.6 * np.sin(2 * np.pi * p * 1.51)) * np.exp(-t / (length * .3))
    return drive(space(x + .5 * burst(length, 900, 9000, .05) + .7 * thump(length, 180, 60, .09), .8, .3, 5000), 1.6)
add("dorsal", -6, 160, ray(.95, 1500, 210), ray(.95, 1800, 240), ray(.95, 1350, 190))
t_ = T(1.4); up = smooth(t_, (0, 0), (1.2, 1), (1.4, 0)); p_ = np.cumsum(curve(t_, (0, 70), (1.4, 520))) / SR
add("dorsal_charge", -8, 60, np.sin(2 * np.pi * p_ + 1.8 * np.sin(2 * np.pi * p_ * 2.01)) * up + .4 * norm(crackle(1.4, 240, 1200, 9000, .002, up)) * up)
add("ray", -8, 200, ray(.55, 2100, 320), ray(.55, 1700, 280))
def zap():
    t = T(.4); return (norm(crackle(.4, 900, 1200, 11000, .0015)) + .6 * np.sign(np.sin(2 * np.pi * 118 * t)) * band(noise(len(t)), 800, 7000) * 2) * np.exp(-t / .09)
add("zap", -4, 200, zap(), zap(), zap())
add("pulse", -5, 80, drive(space(mix(1.8, (0, thump(1.3, 120, 34, .28, .12), 1.3), (0, steam(1.5, (0, 1), (.2, .8), (1.5, 0)), .7), (0, swish(.7, 100, 900, .2), .6)), 1.5, .35), 1.6))

def beats(length, at): return mix(length, *[(a + b, thump(.45, 74, 38, .12), g) for a in at for b, g in ((0, 1.), (.21, .7))])
t_ = T(2.2); add("ready", -5, 0, space(beats(2.2, (0, .95)) + .25 * norm(mouth(throat(t_, curve(t_, (0, 70), (2.2, 96)), .8, 14, .3), (0, A3), (2.2, O3))) * smooth(t_, (0, 0), (1.3, 1), (2.2, 0)), 1.2, .3))
add("adapt", -5, 40, space(mix(1.6, (0, bubbles(1.2, 120, 150, 900, .08), .35), (.02, crackle(1.2, 26, 300, 3000, .008), 1.2), (0, thump(1.2, 60, 110, .4, .5), .8)), 1., .3))

def rend(length, wetness):
    """Skin giving way: fibres popping faster and faster, then the whole sheet."""
    t = T(length); u = t / length; open_ = np.clip(u * 2.2, 0, 1) * np.clip((1 - u) * 2.5, 0, 1)
    cloth = band(noise(len(t)) * (1 + 1.6 * np.maximum(0, wander(len(t), 60))), 350, 4500)
    return norm(crackle(length, 420, 500, 6000, .002, open_)) + .7 * norm(cloth) * open_ + wetness * norm(bubbles(length, int(110 * length), 160, 1100, .06)) * open_
def bones(length, count): return mix(length, *[(rng.uniform(0, length * .75), mix(.15, (0, burst(.12, 700, 5200, .008, .0005), 1.), (0, thump(.14, rng.uniform(260, 520), 150, .025), .7)), rng.uniform(.4, 1)) for _ in range(count)])
add("tear", -2, 60, drive(space(rend(2.2, .7) + .5 * thump(2.2, 90, 36, .5), 1.2, .25), 1.5))
add("heave", -4, 180, *many(3, lambda i: space(mix(1.1, (0, bubbles(.9, 90, 130, 800, .08), .45), (.05, bones(.9, 6), .9), (0, thump(.9, 70, 34, .22), .9), (0, rend(.8, .4), .3)), .9, .25)))
add("sprout", -3, 80, drive(space(mix(1.5, (0, rend(1.1, .8), .7), (.1, bones(1.1, 9), 1.), (.05, bubbles(1.2, 160, 170, 1300, .06), .5)), 1., .25), 1.4))
add("emerge", -2, 60, drive(space(mix(2.6, (0, rend(1.3, 1.), .8), (0, thump(1.8, 100, 28, .4), 1.2), (.1, bones(1.5, 10), .7), (.1, steam(2.3, (0, 1), (.6, .7), (2.3, 0)), .5), (0, bubbles(1.6, 200, 130, 900, .08), .4)), 1.8, .35), 1.7))
t_ = T(3.4); bed = smooth(t_, (0, 0), (.5, 1), (2.4, .9), (3.4, 0))
add("burn", -7, 40, norm(band(noise(len(t_)) * (1 + .8 * wander(len(t_), 11)), 80, 700)) * bed + .8 * norm(crackle(3.4, 75, 600, 8000, .003)) * bed)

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
if len(sys.argv) > 1:
    os.makedirs(sys.argv[1], exist_ok=True)
    for name, (_, _, takes) in S.items():
        for k, x in enumerate(takes):
            with wave.open(os.path.join(sys.argv[1], f"{name}_{k}.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype("<i2").tobytes())
