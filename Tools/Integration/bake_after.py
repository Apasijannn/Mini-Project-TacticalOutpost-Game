"""Re-bake the eight approved After rigs, without modifying the source .blend files.

Blender 5.2 command from the Unity project root:
blender -b --factory-startup --disable-autoexec --python-exit-code 1 -P Tools/Integration/bake_after.py -- "path/to/Before After folder"

The optional second argument is an alternative output directory. Keep the markers,
bind rigs and vertex group order intact. AfterRigs.json contains the source Unity
hierarchy and bind bases in Blender coordinates, in vertex group order. Changing
skeleton topology or rest poses requires a new mapping.
"""
import io
import json
import struct
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix

HERE = Path(__file__).resolve().parent
DEFAULT = HERE.parents[1] / "Assets/TacticalOutpost/Gameplay/Resources/After"
C = np.array([[-1, 0, 0], [0, 0, -1], [0, 1, 0]], float)


def sample(name, spec, source):
    path, = source.glob(f"{spec['number']:02} - *Before After.blend")
    bpy.ops.wm.open_mainfile(filepath=str(path), load_ui=False, use_scripts=False)
    scene = bpy.context.scene
    arm, = [o for o in scene.objects if o.type == 'ARMATURE' and o.name.startswith('B  After')]
    frames = scene.frame_end
    operator = name in ("Player", "Viper")
    if frames != {"Player": 660, "Viper": 750}.get(name, 309) or scene.render.fps != 30:
        raise ValueError(f"{name}: unexpected timeline")
    mesh = next(o for o in arm.children if o.type == 'MESH' and o.vertex_groups)
    bones = [arm.pose.bones[g.name] for g in mesh.vertex_groups]
    if len(bones) != len(spec["names"]):
        raise ValueError(f"{name}: changed skeleton")
    inverse = [b.bone.matrix_local.to_quaternion().inverted() for b in bones]
    stone = None
    if name in ("Zombie_Female", "Zombie_Ghoul"):
        stone, = [o for o in arm.children if o.name.startswith("Rock")]
    poses, rock = [], []
    for frame in range(1, frames + 1):
        scene.frame_set(frame)
        poses.append(([b.head + arm.delta_location for b in bones],
                      [(b.matrix.to_quaternion() @ inv).normalized() for b, inv in zip(bones, inverse)]))
        if stone:
            rock.append(C.T @ np.array(stone.location))

    # Bake bone deltas in original Unity bind axes. Movement of the comparison
    # track belongs to the NavMeshAgent or player motor, never to the skeleton.
    basis = np.array(spec["basis"])
    delta = np.array([[np.array(q.to_matrix()) for q in rotations] for _, rotations in poses])
    world = np.zeros((frames, len(bones), 4, 4))
    if name == "Zombie_Bloater":
        # Companion to AfterRig.PrepareBloater: remove non-uniform ancestor scale.
        world[:, :, :3, :3] = C.T @ delta @ np.diag([.8, .8, 1/.97]) @ basis @ C
    else:
        world[:, :, :3, :3] = C.T @ delta @ basis @ C
    world[:, :, :3, 3] = np.array([np.array(p) for p, _ in poses]) @ C
    world[:, :, 3, 3] = 1
    local = world.copy()
    paths = []
    for i, parent in enumerate(spec["parents"]):
        if parent >= 0 and (operator or parent != 0):
            local[:, i] = np.linalg.inv(world[:, parent]) @ world[:, i]
        prefix = paths[parent] + "/" if parent >= 0 and paths[parent] else ""
        paths.append(prefix + spec["names"][i] if parent >= 0 else "")

    # Operator extras are rifle, magazine, frag holder, pin and ring. Skip
    # non-deforming mesh nodes, FX and procedural view-model helper tracks.
    ids = ([i for i in range(len(bones)) if i <= 82 or i in (89, 96, 105, 109, 110)]
           if operator else range(1, len(bones)))
    data = io.BytesIO()
    data.write(struct.pack("<iii", 1, frames, len(ids)))
    for i in ids:
        path = paths[i].encode()
        group = 0 if not operator or i < 89 else 1 if i < 105 else 2
        data.write(struct.pack("<iii", i, group, len(path)))
        data.write(path)
        q = np.array([list(Matrix(m[:3, :3].tolist()).to_quaternion()) for m in local[:, i]])
        keys = np.column_stack([local[:, i, :3, 3], q[:, [1, 2, 3, 0]]])
        constant = np.ptp(keys, axis=0).max() < 1e-6
        data.write(struct.pack("<?", constant))
        data.write(np.asarray(keys[:1] if constant else keys, dtype="<f").tobytes())
    data.write(np.asarray(rock, dtype="<f").tobytes())
    return data.getvalue()


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:]
    source = Path(args[0]).resolve()
    output = Path(args[1]).resolve() if len(args) > 1 else DEFAULT
    rigs = json.loads((HERE / "AfterRigs.json").read_text(encoding="utf8"))
    takes = {name: sample(name, spec, source) for name, spec in rigs.items()}
    output.mkdir(exist_ok=True, parents=True)
    for name, take in takes.items():
        (output / (name + ".bytes")).write_bytes(take)
        print(name, len(take))

