"""Packs one evolution (both bodies' movement and size, the edge where the skin gives way, and its timed events) into the file the mod embeds.
blender -b --factory-startup --python tools/export_shin_evolution.py -- 23|34 path/to/transition.py
transition.py animates both skeletons together at film pace; here the waiting between beats is tightened for play, but falls and landings keep their weight.
Unity space as in export_shin.py. Read by Shin/ShinEvolution.cs."""
import sys, os, struct, gzip, numpy as np
from mathutils import noise, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); REPO = os.path.dirname(HERE); KEY, SCENE = sys.argv[sys.argv.index("--") + 1:][:2]
code = open(SCENE, encoding="utf-8").read(); __file__ = SCENE; exec(compile(code[:code.index("\nif CHECK: print")], SCENE, "exec")); import shin_model
M = np.diag([-1., 1, 1]); OUTFPS = 30

# (time in the game, time in the scene)
WARP = {"23": ((0, .25), (1.25, 2.6), (2.0, 3.4), (4.75, 7.5), (6.35, 9.7), (6.75, 10.15), (7.9, 11.5), (9.4, 13.2)),
        "34": ((0, .25), (1.8, 3.0), (2.85, 4.6), (5.7, 8.8), (8.4, 12.7), (9.4, 13.8), (10.7, 15.2))}[KEY]
CUES = {"23": (("cry", .40), ("fall", 3.35), ("split", 4.4), ("heave", 4.5), ("heave", 5.6), ("heave", 6.65), ("arms", 7.1), ("gone", 7.5), ("right", 8.05), ("left", 8.75), ("roar", 9.75), ("free", 11.3)),
        "34": (("cry", .55), ("fall", 3.0), ("heave", 4.8), ("split", 4.9), ("heave", 6.05), ("heave", 7.3), ("gone", 8.8), ("left", 9.75), ("right", 11.4), ("roar", 12.75), ("free", 13.7))}[KEY]
BLOOD = {"23": ((0, .50, 1.15, 2.4, 1.1, .3), (0, 3.35, 3.7, 3.0, 1.4, .2), (0, 4.45, 5.0, 3.2, 1.5, .2), (0, 5.55, 6.1, 3.4, 1.6, .2), (0, 6.6, 7.4, 3.6, 1.7, .2)),       # mouth, from, to, amount, outward, forward
         "34": ((1, .6, 1.2, 1.6, .2, .6), (0, 2.9, 3.4, 2.2, 1.2, .2), (1, 4.7, 5.3, 2.6, .3, .8), (0, 5.95, 6.5, 2.6, 1.3, .2), (1, 7.2, 7.8, 2.8, .3, .8))}[KEY]
gx, sx = np.array(WARP).T; h = np.diff(gx); d = np.diff(sx) / h; m = np.empty(len(gx)); m[0], m[-1] = d[0], d[-1]; m[1:-1] = 2 / (1 / d[1:] + 1 / d[:-1])       # smooth and never backwards
def scene_time(t): i = min(max(int(np.searchsorted(gx, t, "right")) - 1, 0), len(h) - 1); u = (t - gx[i]) / h[i]; return ((1 + 2*u) * sx[i] * (1-u)**2 + u*(1-u)**2 * h[i] * m[i] + u*u*(3 - 2*u) * sx[i+1] - u*u*(1-u) * h[i] * m[i+1])
fine = np.linspace(0, gx[-1], 6000); back = np.array([scene_time(t) for t in fine]); game = lambda s: float(np.interp(s, back, fine))
length = float(gx[-1]); N = round(length * OUTFPS) + 1; S_ = [scene_time(k * length / (N - 1)) for k in range(N)]
buf = bytearray()
def w(fmt, *v): buf.extend(struct.pack("<" + fmt, *v))
def text(s): w("B", len(s)); buf.extend(s.encode())
def arr(a, kind): buf.extend(np.ascontiguousarray(a).astype("<" + kind).tobytes())
w("4siifi", b"EVOL", OLD, NEW, length, N)
for fn in (morph, front, tint): arr([fn(s) for s in S_], "f4")
w("B", len(CUES)); [(text(k), w("f", game(s))) for k, s in CUES]
w("B", len(BLOOD)); [w("B5f", b[0], game(b[1]), game(b[2]), *b[3:]) for b in BLOOD]

def quats(m):
    q = np.stack([1 + m[..., 0, 0] - m[..., 1, 1] - m[..., 2, 2], 1 - m[..., 0, 0] + m[..., 1, 1] - m[..., 2, 2], 1 - m[..., 0, 0] - m[..., 1, 1] + m[..., 2, 2], 1 + m[..., 0, 0] + m[..., 1, 1] + m[..., 2, 2]], -1); k = q.argmax(-1)
    x, y, z = m[..., 2, 1], m[..., 0, 2], m[..., 1, 0]; a, b, c = m[..., 1, 2], m[..., 2, 0], m[..., 0, 1]
    T = np.stack([np.stack([q[..., 0], c + z, y + b, x - a], -1), np.stack([c + z, q[..., 1], a + x, y - b], -1), np.stack([y + b, a + x, q[..., 2], z - c], -1), np.stack([x - a, y - b, z - c, q[..., 3]], -1)], -2)
    o = np.take_along_axis(T, k[..., None, None], -2)[..., 0, :]; return o / np.linalg.norm(o, axis=-1, keepdims=True)
gone, split = game(dict(CUES)["gone"]), game(dict(CUES)["split"])
for f, seq, a, b in ((FA, outA, 0, int(np.ceil(gone * OUTFPS)) + 1), (FB, outB, max(0, int(split * OUTFPS) - 4), N - 1)):
    mod = shin_model.load(REPO, f.n); names, par = mod["names"], mod["parents"]; assert sorted(names) == sorted(f.ORDER), set(names) ^ set(f.ORDER)
    K = b - a + 1; R = np.empty((K, len(names), 3, 3)); P = np.empty((K, len(names), 3)); Z = np.empty((K, len(names)))
    for k in range(K):
        x = min(S_[a + k] * FPS, len(seq) - 1.001); i = int(x); u = x - i; (R0, P0, S0), (R1, P1, S1) = seq[i], seq[i + 1]
        for j, n_ in enumerate(names): r = R0[n_] * (1 - u) + R1[n_] * u; q_, _, v_ = np.linalg.svd(r); R[k, j] = M @ (q_ @ v_) @ M; P[k, j] = M @ (P0[n_] * (1 - u) + P1[n_] * u); Z[k, j] = S0[n_] * (1 - u) + S1[n_] * u
    p = np.array(par); q = np.where(p < 0, 0, p); top = p < 0; RL = np.where(top[None, :, None, None], R, np.swapaxes(R[:, q], -1, -2) @ R); PL = np.where(top[None, :, None], P, (np.swapaxes(R[:, q], -1, -2) @ (P - P[:, q])[..., None])[..., 0] / Z[:, q][..., None]); ZL = np.where(top[None], Z, Z / Z[:, q])
    Q = quats(RL); Q[1:] *= np.cumprod(np.where((Q[1:] * Q[:-1]).sum(-1) < 0, -1, 1), 0)[..., None]; assert np.abs(PL).max() < 8 and ZL.max() < 7.9, (np.abs(PL).max(), ZL.max())
    w("ii", a, K)
    for j in range(len(names)):
        turn = np.abs(Q[:, j] - Q[0, j]).max() > 2e-4; size = np.abs(ZL[:, j] - 1).max() > 1e-3; w("B", turn | size << 1)
        arr(np.round((Q[:, j] if turn else Q[:1, j]) * 32767), "i2"); arr(np.round(PL[:, j] * 4000), "i2")
        if size: arr(np.round(ZL[:, j] * 8192), "u2")
    # Where each point of the skin sits on the way from the chest outward, roughened so the edge tears instead of sliding. Stored per vertex of FormN.bytes.
    key = lambda X: [tuple(r) for r in np.round(X * 5000).astype(int)]; place = dict(zip(key(f.V @ M), range(len(f.V)))); near = [place.get(r, -1) for r in key(mod["v"])]; near = np.array(near); miss = np.nonzero(near < 0)[0]
    for i in miss: near[i] = ((f.V @ M - mod["v"][i]) ** 2).sum(1).argmin()
    span = np.ptp(f.V, axis=0).max(); flow = np.array([f.flow[i] + 1.1 * (.5 * noise.fractal(Vector(f.V[i]) * (11. / span), 1., 2., 5)) for i in near]); arr(np.round(np.clip(flow + 1.5, 0, 6.5) * 10000), "u2")
    print(f"E form {f.n}: frames {a}..{b} bones {len(names)} unmatched {len(miss)} flow {flow.min():.2f}..{flow.max():.2f} local scale {ZL.min():.2f}-{ZL.max():.2f}")
out = os.path.join(REPO, "Shin", f"Evolve{KEY}.bytes"); data = gzip.compress(bytes(buf), 9, mtime=0); open(out, "wb").write(data)
print(f"E {KEY}: {length}s raw {len(buf)} packed {len(data)} cues", [(k, round(game(s), 2)) for k, s in CUES]); print("E fastest", max((scene_time(t + .01) - scene_time(t)) / .01 for t in np.arange(0, length - .02, .05)))
sys.stdout.flush(); os._exit(0)
