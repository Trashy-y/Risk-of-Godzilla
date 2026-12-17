"""Run from the project root with Blender --background --factory-startup --python tools/walk.py.
Bake a distance-driven walk for the game. The .blend is a control and leg
study in model units. The game still places each sole on the actual terrain.
"""
import math
import struct
import sys
from pathlib import Path

import bpy
from mathutils import Vector, Quaternion

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.frame_start, scene.frame_end = 1, 24
scene.render.fps = 33
scene.unit_settings.system = 'METRIC'

with open("RiftmawModel.rfm","rb") as f:
    magic, count, _, _, _, floor = struct.unpack("<5If", f.read(24))
    assert magic == 0x324D4652
    joints = []
    for _ in range(count):
        x, y, z, parent = struct.unpack("<fffi", f.read(16))
        joints.append(Vector((x-.3, y-8.2, z-floor)) * (2.65/73.47))

def control(name, radius=.05):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.empty_display_type = 'SPHERE'
    obj.empty_display_size = radius
    return obj

def place(obj, frame, position):
    obj.location = position
    obj.keyframe_insert(data_path="location", frame=frame)

# Two mirrored steps. The hips rise through passing, the sternum settles
# three frames after contact and the neck follows two frames later.
mass = control("Mass - sink, sternum pitch, neck pitch")
turn = control("Turn - pelvis, chest, lateral transfer")
keys = [
    # frame, sink/leg, pitch, neck, hip yaw, shoulder yaw, shift
    (0,  .143,  .9, -.4,  20,  -7,   .12),
    (2,  .157, 3.4, -.5,  16, -10,   .61),
    (4,  .104, 3.8, 1.1,   8,  -9,   .94),
    (6,  .058, 1.7, 1.8,  -1,  -6,  1.0),
    (8,  .066,-.3,   .9, -11,  -2,   .86),
    (10, .107,-.6,  -.1, -18,   3,   .43),
]
for step in range(-1, 4):
    sign = (-1)**step
    for t, sink, pitch, neck, yaw, chest, shift in keys:
        frame = 1 + t + step*12
        place(mass, frame, (sink, pitch, neck))
        place(turn, frame, (sign*yaw, sign*chest, sign*shift))
for obj in [mass, turn]:
    obj.hide_set(True)

lengths = [(joints[i]-joints[i+6]).length+(joints[i+6]-joints[i+8]).length for i in (6,7)]
leg = min(lengths)
markers = [control(n) for n in ("Pelvis","Chest","Head","Left socket","Left knee","Left ankle","Right socket","Right knee","Right ankle")]
for i in (0,1,3,4,6,7):
    a, b = markers[i:i+2]
    shape = bpy.data.curves.new(a.name+" link", "CURVE")
    shape.dimensions = "3D"
    shape.bevel_depth = .022
    line = bpy.data.objects.new(shape.name, shape)
    scene.collection.objects.link(line)
    span = shape.splines.new("POLY")
    span.points.add(1)
    for k, target in enumerate((a,b)):
        span.points[k].co = (0,0,0,1)
        hook = line.modifiers.new(target.name, 'HOOK')
        hook.object = target
        hook.vertex_indices_set([k])

samples = []
reach = []
for frame in range(1,26):
    scene.frame_set(frame)
    sink, pitch, neck = mass.location
    yaw, chest, shift = turn.location
    if frame <= 12:
        samples.append((sink, pitch, neck, yaw, chest, shift))
    pelvis = joints[0]+Vector((-.09*shift,-.03,-leg*sink))
    def rotation(axis, angle):
        return Quaternion(axis, math.radians(angle))
    twist = rotation((0,0,1), yaw)
    upper = rotation((0,0,1), chest) @ rotation((1,0,0), -4-pitch)
    # Check the two ankle targets together before placing the pelvis.
    targets = []
    raise_by = 0.0
    for side, i in enumerate([6,7]):
        phase = ((frame-1)/24+side*.5)%1
        hip = pelvis+twist @ (joints[i]-joints[0])
        ankle = joints[i+8].copy()
        u = max(0,(phase-.53)/.47)
        sweep = u*u*(3-2*u)
        ankle.y = joints[i].y-.03+leg*1.30/.53*(phase-.46*.53-sweep)
        ankle.z += lengths[side]*.082*math.sin(math.pi*u)
        lead = (hip.y-ankle.y)/lengths[side]
        if lead > .40:
            lead = .40+.08*(lead-.40)/(.08+lead-.40)
            ankle.y = hip.y-lead*lengths[side]
        t = min(1,max(0,(lead-.04)/.4))
        minimum = .89 if u > 0 else .91
        radius = lengths[side]*(minimum+(.963-minimum)*t*t*(3-2*t))
        offset = ankle-hip
        rise = math.sqrt(max(0,radius**2-offset.x**2-offset.y**2))+offset.z
        raise_by = max(raise_by, rise)
        targets.append(ankle)
    pelvis.z += min(raise_by, .24*leg)
    spine = pelvis+twist @ (joints[18]-joints[0])
    head = spine+upper @ (joints[1]-joints[18])
    for obj, pos in zip(markers,(pelvis,spine,head)):
        place(obj,frame,pos)
    for side, i in enumerate([6,7]):
        hip = pelvis+twist @ (joints[i]-joints[0])
        ankle = targets[side]
        axis = ankle-hip
        # Match the runtime two-bone limit on the trailing foot.
        if axis.length > lengths[side]-.004:
            axis.length = lengths[side]-.004
            ankle = hip+axis
        reach.append(axis.length/lengths[side])
        a = (joints[i+6]-joints[i]).length
        b = lengths[side]-a
        d = min(axis.length,a+b-.004)
        along = (a*a-b*b+d*d)/(2*d)
        pole = axis.cross(Vector((1,0,0))).normalized()
        knee = hip + axis.normalized()*along + pole*math.sqrt(max(0,a*a-along*along))
        for obj, pos in zip(markers[3+side*3:],(hip,knee,ankle)):
            place(obj,frame,pos)
print("Preview reach range",min(reach),max(reach))
for frame, name in [(1,"Left contact"),(7,"Right passing"),(13,"Right contact"),(19,"Left passing")]:
    scene.timeline_markers.new(name,frame=frame)
scene.frame_set(1)
if "--" in sys.argv:
    bpy.ops.wm.save_as_mainfile(filepath=str(Path(sys.argv[sys.argv.index("--")+1]).resolve()))
rows = ["        new WalkPose("+", ".join(f"{v:.4f}f" for v in sample)+")," for sample in samples]
Path("WalkSamples.cs").write_text("""// Generated by tools/walk.py in Blender. Frames 13–24 mirror the first step.
namespace Riftmaw;

internal readonly struct WalkPose
{
    internal readonly float Sink, Pitch, Neck, Yaw, Chest, Shift;

    private WalkPose(float sink, float pitch, float neck, float yaw, float chest, float shift)
    {
        (Sink, Pitch, Neck, Yaw, Chest, Shift) = (sink, pitch, neck, yaw, chest, shift);
    }

    private static readonly WalkPose[] Step =
    {
"""+"\n".join(rows)+"""
    };

    internal static WalkPose Sample(float gait)
    {
        float frame = gait * (2 * Step.Length);
        int i = (int)frame;
        float t = frame - i;
        float side = i < Step.Length ? 1f : -1f;
        int next = (i + 1) % Step.Length;
        var a = Step[i % Step.Length];
        var b = Step[next];
        float u = 1f - t;
        float mirrored = next == 0 ? -t : t;
        return new WalkPose(a.Sink*u + b.Sink*t, a.Pitch*u + b.Pitch*t, a.Neck*u + b.Neck*t,
            side*(a.Yaw*u + b.Yaw*mirrored), side*(a.Chest*u + b.Chest*mirrored),
            side*(a.Shift*u + b.Shift*mirrored));
    }
}
""", encoding="utf-8", newline="\n")
