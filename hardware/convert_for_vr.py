"""Turns the CAD assembly into the models the VR app uses.

Run again whenever the CAD changes, and in Unity use DroneVR > Rebuild Flight Scene
if the propellers moved:

    pip install cascadio trimesh fast-simplification
    python hardware/convert_for_vr.py

CAD axes: Z up, nose toward -Y, millimeters. OBJ axes: Y up, meters. Unity mirrors X when it
imports an OBJ, which leaves the nose pointing along Unity's +Z.
"""
import argparse
import tempfile
from pathlib import Path

import cascadio
import numpy as np
import trimesh

ROOT = Path(__file__).resolve().parent.parent
CAD_TO_OBJ = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], dtype=float)
PROPELLER_FACES = 2500  # the CAD propellers are far too detailed for a headset


def load_parts(step):
    with tempfile.TemporaryDirectory() as folder:
        glb = Path(folder) / "drone.glb"
        cascadio.step_to_glb(str(step), str(glb), 0.1, 0.5)
        scene = trimesh.load(glb)
    for node in scene.graph.nodes_geometry:
        transform, name = scene.graph[node]
        mesh = scene.geometry[name].copy()
        mesh.apply_transform(transform)
        color = tuple(mesh.visual.material.baseColorFactor[:3])
        yield node, color, trimesh.Trimesh(mesh.vertices, mesh.faces)


def write_obj(path, meshes_by_color):
    """No normals are written, so Unity computes them with its smoothing angle.

    Colors stay linear, as cascadio gives them, because Unity reads OBJ colors as linear."""
    obj, mtl, offset = [f"mtllib {path.stem}.mtl"], [], 1
    for i, (color, mesh) in enumerate(meshes_by_color.items()):
        name = f"{path.stem}{i}"
        mtl += [f"newmtl {name}", "Kd " + " ".join(f"{c / 255:.4f}" for c in color), ""]
        obj += [f"o {name}", f"usemtl {name}"]
        obj += ["v " + " ".join(f"{c:.6f}" for c in v) for v in mesh.vertices @ CAD_TO_OBJ.T]
        obj += ["f " + " ".join(str(k + offset) for k in face) for face in mesh.faces]
        offset += len(mesh.vertices)
    path.write_text("\n".join(obj) + "\n")
    path.with_suffix(".mtl").write_text("\n".join(mtl))
    print(path.name, sum(len(m.faces) for m in meshes_by_color.values()), "triangles")


def turns_clockwise(propeller):
    """Seen from above. A blade's higher edge is its leading edge."""
    x, y, z = propeller.triangles_center.T
    radius, angle = np.hypot(x, y), np.arctan2(y, x)
    slopes = []
    for start in np.arange(-np.pi, np.pi, np.pi / 36):
        # Compare heights either side of each 5 degree step, within one ring of the blades.
        ring = (radius > 0.4 * radius.max()) & (radius < 0.7 * radius.max())
        near = ring & (np.abs((angle - start + np.pi) % (2 * np.pi) - np.pi) < 0.12)
        if near.sum() > 20:
            offset = (angle[near] - start + np.pi) % (2 * np.pi) - np.pi
            slopes.append(np.polyfit(offset, z[near], 1)[0])
    return np.median(slopes) < 0


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", type=Path, default=ROOT / "vr/DroneVR/Assets/Models")
    out = parser.parse_args().out
    out.mkdir(parents=True, exist_ok=True)

    body, nuts, propellers = {}, [], []
    for name, color, mesh in load_parts(ROOT / "hardware/cad/drone_frame_assembly.step"):
        if name.startswith("Propeller"):
            propellers.append((color, mesh))
            continue
        if name.startswith("Prop nut"):
            nuts.append(mesh.bounds.mean(axis=0))
        body.setdefault(color, []).append(mesh)
    if len(propellers) != 4 or len(nuts) != 4:
        raise SystemExit(f"Expected 4 propellers and 4 prop nuts, found {len(propellers)} and {len(nuts)}.")
    write_obj(out / "DroneFrame.obj", {c: trimesh.util.concatenate(m) for c, m in body.items()})

    # One model per direction, centered on its shaft so it can spin.
    written, lines = set(), []
    for color, mesh in propellers:
        center = mesh.bounds.mean(axis=0)
        hub = min(nuts, key=lambda n: np.hypot(*(n - center)[:2])).copy()
        hub[2] = 0
        mesh.apply_translation(-hub)
        name = "PropellerCW" if turns_clockwise(mesh) else "PropellerCCW"
        if name not in written:
            written.add(name)
            mesh.merge_vertices()
            write_obj(out / f"{name}.obj", {color: mesh.simplify_quadric_decimation(face_count=PROPELLER_FACES)})
        lines.append(f"{name} {-hub[0]:.5f} {-hub[1]:.5f}")  # Unity right, forward
    if written != {"PropellerCW", "PropellerCCW"}:
        raise SystemExit(f"Expected both propeller directions, found {written}.")
    (out / "Propellers.txt").write_text("\n".join(sorted(lines)) + "\n")
    print("\n".join(sorted(lines)))


if __name__ == "__main__":
    main()
