"""Packs one Shin Godzilla form (mesh, skeleton, colour map, clips, hit and blood timing) into the file the mod embeds.
blender -b formN_animated.blend --python export_shin.py -- N clips.json out.bytes
Unity space: x = -blender x, y = blender z, z = -blender y. Every bone is axis-aligned at rest, so offsets from a joint are plain metres."""
import bpy, sys, os, json, struct, gzip, tempfile
import numpy as np
N, META, OUT = sys.argv[sys.argv.index("--") + 1:][:3]; FPS = 30
C = np.array([[-1, 0, 0], [0, 0, 1], [0, -1, 0]], float); sc = bpy.context.scene
rig = bpy.data.objects["ShinForm" + N]; body = bpy.data.objects[f"ShinForm{N} body"]; me = body.data; meta = json.load(open(META)); buf = bytearray()
def w(fmt, *v): buf.extend(struct.pack("<" + fmt, *v))
def text(s): b = s.encode(); w("B", len(b)); buf.extend(b)
def arr(a, kind): buf.extend(np.ascontiguousarray(a).astype("<" + kind).tobytes())
order = []
def walk(b): order.append(b); [walk(c) for c in b.children]
[walk(b) for b in rig.data.bones if not b.parent]; index = {b.name: i for i, b in enumerate(order)}
head = np.array([C @ np.array(b.head_local) for b in order]); parent = np.array([index[b.parent.name] if b.parent else -1 for b in order])
w("4sii", b"SHIN", int(N), len(order))
for b, h, p in zip(order, head, parent): text(b.name); w("i3f", int(p), *h)

# ---- mesh: one vertex per distinct (position, uv, normal)
me.calc_loop_triangles(); L = len(me.loops); vi = np.empty(L, np.int32); me.loops.foreach_get("vertex_index", vi); uv = np.empty(L * 2, np.float32); next(u for u in me.uv_layers if u.active_render).data.foreach_get("uv", uv); uv = uv.reshape(-1, 2)
nor = np.empty(L * 3, np.float32); me.corner_normals.foreach_get("vector", nor); nor = nor.reshape(-1, 3) @ C.T; co = np.empty(len(me.vertices) * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3) @ C.T
key = np.concatenate([vi[:, None], np.round(uv * 8192).astype(np.int64), np.round(nor * 60).astype(np.int64)], 1); _, first, back = np.unique(key, axis=0, return_index=True, return_inverse=True); back = back.ravel()
tri = np.empty(len(me.loop_triangles) * 3, np.int32); me.loop_triangles.foreach_get("loops", tri); tri = back[tri].reshape(-1, 3)[:, ::-1]
names = {g.index: index.get(g.name, -1) for g in body.vertex_groups}; bi = np.zeros((len(me.vertices), 4), np.uint8); bw = np.zeros((len(me.vertices), 4))
for v in me.vertices:
    top = sorted(((g.weight, names[g.group]) for g in v.groups if names[g.group] >= 0 and g.weight > 1e-4), reverse=True)[:4]
    for k, (x, b) in enumerate(top): bi[v.index, k] = b; bw[v.index, k] = x
bw /= np.maximum(bw.sum(1, keepdims=True), 1e-9); own = vi[first]
w("ii", len(first), tri.size); arr(co[own], "f4"); arr(np.clip(np.round(nor[first] * 127), -127, 127), "i1"); arr(uv[first], "f4"); arr(bi[own], "u1"); arr(np.round(bw[own] * 65535), "u2"); arr(tri, "i4")

# ---- colour (and, for Form 4, the purple glow) as JPEG
def image(node): return next((l.from_node.image for m in me.materials for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED' for l in n.inputs[node].links if l.from_node.type == 'TEX_IMAGE'), None)
def jpeg(im, size=2048):
    if im is None: w("i", 0); return
    im = im.copy(); im.scale(min(size, im.size[0]), min(size, im.size[1])) if im.size[0] > size else None; p = os.path.join(tempfile.gettempdir(), f"shin{N}_{im.name}.jpg"); im.filepath_raw = p; s = sc.render.image_settings; s.file_format = 'JPEG'; s.quality = 90; sc.view_settings.view_transform = 'Standard'; im.save_render(p, scene=sc); d = open(p, "rb").read(); os.remove(p); w("i", len(d)); buf.extend(d); print("X", N, "image", im.name, tuple(im.size), len(d))
jpeg(image("Base Color")); jpeg(image("Emission Color"))

# ---- where blood leaves him: points down each gill slit, and the lip
own_ = np.array([max(((g.weight, body.vertex_groups[g.group].name) for g in v.groups), default=(0, ""))[1] for v in me.vertices]); B = np.empty(len(me.vertices) * 3); me.vertices.foreach_get("co", B); B = B.reshape(-1, 3); slits = []
rows = {"2": (("spine1", -.72), ("neck0", -1.14), ("neck0", -1.30), ("neck0", -1.46), ("neck1", -1.62), ("neck1", -1.78), ("neck1", -1.94), ("neck1", -2.08)), "3": (("gills", -1.24), ("gills", -1.34), ("gills", -1.44), ("gills", -1.54), ("neck0", -1.0), ("neck0", -1.12))}.get(N, ())
for part, y in rows:
    for s, sd in ((1, "L"), (-1, "R")):
        b = f"gills.{sd}" if part == "gills" else part; P = B[(own_ == b) & (np.abs(B[:, 1] - y) < .06) & (B[:, 0] * s > 0)]
        if len(P) < 4: continue
        lo, hi = P[:, 2].min(), P[:, 2].max()
        for h in (.25, .42, .58):
            q = P[np.abs(P[:, 2] - lo - h * (hi - lo)) < .12 * (hi - lo) + .02]
            if len(q): q = q[np.argmax(q[:, 0] * s)]; slits.append((index[b], C @ q - head[index[b]], C @ np.array((s, 0, -.15))))
w("i", len(slits)); [w("i6f", b, *o, *d) for b, o, d in slits]
def tip(kind): k = [i for i, o in enumerate(own_) if o.replace("bip_", "").startswith(kind)]; k = min(k, key=lambda i: B[i, 1]); return own_[k], B[k] * np.array((0, 1, 1))
hb, hp = tip("head"); jb, jp = tip("jaw"); jaw = index[jb]; w("i3f", index[hb], *(C @ hp - head[index[hb]])); w("i3f", jaw, *(C @ (jp + np.array((0, .10, .05))) - head[jaw]))

# ---- clips
for o in bpy.data.objects:
    if o.type == 'MESH': o.hide_viewport = True
rest = [np.array(b.matrix_local.to_3x3()) for b in order]; pose = [rig.pose.bones[b.name] for b in order]
def quats(M):                       # batch of rotation matrices -> x y z w
    m = M; q = np.stack([1 + m[..., 0, 0] - m[..., 1, 1] - m[..., 2, 2], 1 - m[..., 0, 0] + m[..., 1, 1] - m[..., 2, 2], 1 - m[..., 0, 0] - m[..., 1, 1] + m[..., 2, 2], 1 + m[..., 0, 0] + m[..., 1, 1] + m[..., 2, 2]], -1); k = q.argmax(-1)
    x, y, z = m[..., 2, 1], m[..., 0, 2], m[..., 1, 0]; a, b, c = m[..., 1, 2], m[..., 2, 0], m[..., 0, 1]
    T = np.stack([np.stack([q[..., 0], c + z, y + b, x - a], -1), np.stack([c + z, q[..., 1], a + x, y - b], -1), np.stack([y + b, a + x, q[..., 2], z - c], -1), np.stack([x - a, y - b, z - c, q[..., 3]], -1)], -2)
    o = np.take_along_axis(T, k[..., None, None], -2)[..., 0, :]; return o / np.linalg.norm(o, axis=-1, keepdims=True)
clips = [c for c in meta["clips"] if "viewing" not in c["events"]]; w("i", len(clips)); worst = 0
for c in clips:
    act = bpy.data.actions[c["name"]]; rig.animation_data.action = act; rig.animation_data.action_slot = act.slots[0]; dur = c["seconds"]; K = max(2, round(dur * FPS) + 1); R = np.empty((K, len(order), 3, 3)); P = np.empty((K, len(order), 3))
    for k in range(K):
        f = (len(c["travel"]) - 1) * k / (K - 1); sc.frame_set(int(f), subframe=f - int(f))
        for i, pb in enumerate(pose): m = np.array(pb.matrix); R[k, i] = C @ m[:3, :3] @ rest[i].T @ C.T; P[k, i] = C @ m[:3, 3]
    pr = np.where(parent < 0, 0, parent); RL = np.where((parent < 0)[None, :, None, None], R, np.swapaxes(R[:, pr], -1, -2) @ R); PL = np.where((parent < 0)[None, :, None], P, (np.swapaxes(R[:, pr], -1, -2) @ (P - P[:, pr])[..., None])[..., 0])
    q = quats(RL); flip = np.cumprod(np.where((q[1:] * q[:-1]).sum(-1) < 0, -1, 1), 0); q[1:] *= flip[..., None]; base = np.where((parent < 0)[:, None], head, head - head[pr])
    worst = max(worst, np.abs(np.linalg.norm(RL, axis=-1) - 1).max())
    text(c["name"]); w("fBi", dur, int(c["loops"]), K); t = np.linspace(0, len(c["travel"]) - 1, K); arr(np.interp(t, range(len(c["travel"])), c["travel"]), "f4")
    for i in range(len(order)):
        turn = np.abs(q[:, i] - q[0, i]).max() > 2e-4; move = np.abs(PL[:, i] - base[i]).max() > 5e-4; w("B", turn | move << 1); arr(np.round((q[:, i] if turn else q[:1, i]) * 32767), "i2")
        if move: arr(PL[:, i], "f4")
    e = c["events"]; steps = []
    for k, side in (("left_step", 0), ("left_steps", 0), ("right_step", 1), ("right_steps", 1)): v = e.get(k, []); steps += [(x, side) for x in (v if isinstance(v, list) else [v])]
    w("B", len(steps)); [w("fB", *s) for s in steps]; hits = e.get("hits", []); w("B", len(hits)); [w("ffBff", h[0], h[1], ("cone", "line", "circle", "seek").index(h[2]), h[3], h[4]) for h in hits]
    w("f", e.get("next", dur)); w("B", int(e.get("layer") == "upper")); b = e.get("blood", []); w("B", len(b)); [w("B5f", int(x[0] == "mouth"), *x[1:]) for x in b]; d = e.get("drip", []); w("B", len(d)); [w("Bf", int(x[0] == "mouth"), x[1]) for x in d]
    marks = {k: v for k, v in e.items() if isinstance(v, (int, float)) and k not in ("next",)}; w("B", len(marks)); [(text(k), w("f", v)) for k, v in marks.items()]
data = gzip.compress(bytes(buf), 9, mtime=0); open(OUT, "wb").write(data)
print(f"X {N} bones {len(order)} verts {len(first)} tris {tri.size // 3} slits {len(slits)} clips {len(clips)} raw {len(buf)} packed {len(data)} scale error {worst:.4f} height {co[:, 1].max():.2f} length {co[:, 2].min():.2f}..{co[:, 2].max():.2f} half width {co[:, 0].max():.2f}")
