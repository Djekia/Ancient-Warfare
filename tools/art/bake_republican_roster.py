"""Build the six Republican infantry assets in the existing AWM1 pose format.

blender -b -t 4 --python tools/art/bake_republican_roster.py -- APPROVED.blend Assets/Resources/Units REVIEW_FOLDER
"""
from pathlib import Path
from math import cos, sin, tau
import struct
import sys

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).parent))
from bake_roman_units import POSES, pose_mesh
from generate_units import HUMAN_PARENTS, attack_pose, set_pose
from republican_kits import LIGHT_UNITS, TITLES, make_variants

CLIPS = dict(POSES)
WEAPONS = dict(hastati="gladius", triarii="spear", militia="spear",
               velites="javelin", auxilia="javelin", sagittarii="bow")


def joints(unit):
    veteran = unit == "triarii"
    xy = ((-.113, -.071), (.108, .079)) if veteran else ((-.122, .065), (.131, -.087))
    data = {"hips":(0,0,.944), "spine":(0,0,1.06), "chest":(0,0,1.26), "head":(0,0,1.487)}
    for i,(side,sign) in enumerate((("R",-1),("L",1))):
        x,y=xy[i]
        foot=x+(i-.5)*.023
        data[f"thigh.{side}"]=(x*.63,y*.15,.891)
        data[f"shin.{side}"]=(x*.95,y-.017,.525)
        data[f"foot.{side}"]=(foot,y,.113)
        data[f"upper_arm.{side}"]=(sign*.180,.008,1.322)
        data[f"forearm.{side}"]=((.325,-.010,1.198) if i else (-.318,.010,1.133 if veteran else 1.140))
        data[f"hand.{side}"]=((.272,-.26,1.087 if veteran else 1.135) if i
                              else ((-.31,-.23,1.11) if veteran else (-.347,-.178,1.278)))
    return data


def rel(p,a,b):
    p,a,b=Vector(p),Vector(a),Vector(b)
    d=b-a
    return (p-a).dot(d)/d.length_squared


def mix(a,b,t):
    t=max(0,min(1,t))
    if t<=.001:return ((a,1.0),)
    if t>=.999:return ((b,1.0),)
    return ((a,1-t),(b,t))


def weights(label,center,p,j):
    side="L" if center.x>=0 else "R"
    if label.startswith(("scutum","shield","bow")):
        return (("hand.L",1.0),)
    if label.startswith(("hasta","short sword","weapon grip","right weapon")):
        return (("hand.R",1.0),)
    if label.startswith(("hand","wrist")):
        return ((f"hand.{side}",1.0),)
    if label.startswith(("short sleeve","arm ·")):
        upper,fore,hand=(f"{k}.{side}" for k in ("upper_arm","forearm","hand"))
        t=rel(p,j[upper],j[fore])
        if t<1:
            return mix(upper,fore,(t-.71)*2)
        vol=rel(p,j[fore],j[hand])
        return mix(fore,hand,(vol-.72)*2.5+.42)
    if label.startswith(("sandal","foot ·")):
        return ((f"foot.{side}",1.0),)
    if label.startswith("greave"):
        return ((f"shin.{side}",1.0),)
    if label.startswith("leg ·"):
        thigh,shin,foot=(f"{k}.{side}" for k in ("thigh","shin","foot"))
        if p.z<.18:return mix(foot,shin,(p.z-.09)/.085)
        return mix(shin,thigh,(p.z-.43)/.19)
    if label.startswith(("scabbard","empty scabbard","empty sword","gladius","sheathed","sword suspension")):
        return (("hips",1.0),)
    if center.z>=1.478 or label.startswith(("helmet","headgear","feather","veteran","eye ")):
        return (("head",1.0),)
    if label.startswith("collar and neck"):
        return mix("chest","head",(p.z-1.42)/.10)
    if label.startswith(("worked wool","hamata")):
        return mix("hips","chest",(p.z-1.016)/.253)
    return ((("chest" if center.z>=1.13 else "hips"),1.0),)


def create_rig(unit, collection):
    source=[o for o in collection.objects if o.type=="MESH"]
    j=joints(unit)
    work=bpy.data.collections.new(unit+" bake")
    bpy.context.scene.collection.children.link(work)
    objects=[]
    bpy.ops.object.select_all(action="DESELECT")
    for o in source:
        dup=o.copy()
        dup.data=o.data.copy()
        dup.parent=None
        dup.location=(0,0,0)
        work.objects.link(dup)
        label=o.name.lower()
        center=sum((v.co for v in dup.data.vertices),Vector((0,0,0)))/len(dup.data.vertices)
        groups={}
        for v in dup.data.vertices:
            for bone,value in weights(label,center,v.co,j):
                if bone not in groups:groups[bone]=dup.vertex_groups.new(name=bone)
                groups[bone].add([v.index],value,"REPLACE")
        dup.select_set(True)
        objects.append(dup)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.object.join()
    body=bpy.context.object
    body.name=unit+" mesh"
    skeleton=bpy.data.armatures.new(unit+" rig")
    rig=bpy.data.objects.new(unit+" rig",skeleton)
    work.objects.link(rig)
    bpy.context.view_layer.objects.active=rig
    bpy.ops.object.mode_set(mode="EDIT")
    for name,pos in j.items():
        b=skeleton.edit_bones.new(name)
        b.head=pos
        b.tail=b.head+Vector((0,0,.1))
    for name,parent in HUMAN_PARENTS.items():
        skeleton.edit_bones[name].parent=skeleton.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    body.parent=rig
    arm=body.modifiers.new("Pose baking rig","ARMATURE")
    arm.object=rig
    return body,rig,work


def sample_pose(kind,t,weapon):
    s,c=sin(t*tau),cos(t*tau)
    if kind=="idle":
        return {"chest":(1.5*s,0,.9*s),"head":(-1.0*s,0,1.3*s),"hips_loc":(0,0,0.005*s)}
    if kind=="walk":
        return {"thigh.L":(-25*s,0,0),"thigh.R":(25*s,0,0),
                "shin.L":(37*max(0,-s),0,0),"shin.R":(37*max(0,s),0,0),
                "foot.L":(-8*c,0,0),"foot.R":(8*c,0,0),
                "upper_arm.L":(9*s,-1,0),"upper_arm.R":(-11*s,1,0),
                "forearm.L":(-4+2*c,0,0),"forearm.R":(-4-2*c,0,0),
                "chest":(4,0,-5*s),"hips":(0,0,3*s),"head":(-3,0,3*s),
                "hips_loc":(0,0,.014*(1-cos(2*t*tau)))}
    # Existing archetype motion works from a standing bind; soften it for the
    # posed Republican arms. The projectile simulation still owns release timing.
    attack=attack_pose(t,{"weapon":weapon})
    scale=sin(t*3.141592653589793)
    for key in ("forearm.L","forearm.R","upper_arm.L","upper_arm.R"):
        attack[key]=tuple(v*(.70 if weapon=="bow" else .80)*scale for v in attack[key])
    return attack


def animate(rig,weapon):
    rig.animation_data_create()
    for kind,frames in (("idle",48),("walk",32),("attack",20)):
        action=bpy.data.actions.new(kind)
        rig.animation_data.action=action
        for frame in range(1,frames+1):
            t=(frame-1)/(frames-1)
            pose={b.name:(0,0,0) for b in rig.pose.bones}
            pose["hips_loc"]=(0,0,0)
            pose.update(sample_pose(kind,t,weapon))
            set_pose(rig,frame,pose)
        track=rig.animation_data.nla_tracks.new()
        track.name=kind
        track.strips.new(kind,1,action)
    rig.animation_data.action=None


def color(mat):
    principled=mat.node_tree.nodes.get("Principled BSDF") if mat and mat.use_nodes else None
    rgb=tuple(principled.inputs["Base Color"].default_value[:3]) if principled else tuple(mat.diffuse_color[:3])
    n=mat.name.lower()
    if "mail" in n: rgb=(.21,.21,.19)
    tint=mat.get("Team tint",False) or "wool" in n or "scutum ·" in n
    return rgb, 255 if tint else 0, "stubble" in n


def write(unit,collection,output):
    body,rig,work=create_rig(unit,collection)
    animate(rig,WEAPONS[unit])
    colors=[color(m.material) for m in body.material_slots]
    foot_groups={body.vertex_groups[name].index for name in ("foot.L","foot.R")}
    feet=[v.index for v in body.data.vertices if any(g.group in foot_groups and g.weight>.99 for g in v.groups)]
    assert feet
    with output.open("wb") as out:
        out.write(struct.pack("<4s3B",b"AWM1",*CLIPS.values()))
        for kind,count in POSES:
            for i in range(count):
                progress=i/(count-1 if kind=="attack" else count)
                evaluated,data=pose_mesh(body,rig,kind,progress)
                pos=data.vertices
                foot_z=min(pos[v].co.z for v in feet)
                stubble=data.attributes.get("Stubble")
                encoded={}
                vertices=bytearray()
                indices=[]
                for tr in data.loop_triangles:
                    rgb,tint,beard=colors[data.polygons[tr.polygon_index].material_index]
                    for loop in tr.loops:
                        vid=data.loops[loop].vertex_index
                        n=data.corner_normals[loop].vector
                        key=(vid,tr.polygon_index if not data.polygons[tr.polygon_index].use_smooth else
                             data.polygons[tr.polygon_index].material_index, tuple(round(a,4) for a in n))
                        index=encoded.get(key)
                        if index is None:
                            v=pos[vid].co
                            mask=stubble.data[vid].value*.79 if beard and stubble else 0
                            rgba=tuple(round(max(0,min(1,p*(1-mask)+q*mask))*255)
                                       for p,q in zip(rgb,(.047,.042,.033)))
                            index=len(encoded)
                            encoded[key]=index
                            vertices.extend(struct.pack("<6f4B",v.x,v.z-foot_z,-v.y,n.x,n.z,-n.y,*rgba,tint))
                        indices.append(index)
                assert indices and len(indices)%3==0 and len(indices)//3<=5500
                assert len(encoded)<65536
                out.write(struct.pack("<HI",len(encoded),len(indices)))
                out.write(vertices)
                out.write(struct.pack(f"<{len(indices)}H",*indices))
                evaluated.to_mesh_clear()
    print(f"{unit}: {len(indices)//3} triangles per pose ({output.stat().st_size:,} bytes)",flush=True)
    bpy.data.objects.remove(body,do_unlink=True)
    bpy.data.objects.remove(rig,do_unlink=True)
    bpy.data.collections.remove(work)


def preview(scene,variants,review):
    # Store a studio file with separate, locally editable parts for all four units.
    for collection in list(scene.collection.children):
        if collection.name.startswith(("01","02")):
            scene.collection.children.unlink(collection)
    studio=next(c for c in scene.collection.children if "Studio" in c.name)
    for o in studio.objects:
        if o.name.startswith("Low limestone base"):
            o.hide_render=True
            o.hide_set(True)
        elif o.name=="Ground":
            o.location.z=.061
    for index,unit in enumerate(LIGHT_UNITS):
        c=variants[unit]
        root=bpy.data.objects.new(TITLES[unit]+" · approval root",None)
        c.objects.link(root)
        root.location.x=(index-1.5)*1.20
        for o in list(c.objects):
            if o.type=="MESH":
                o.parent=root
    cam=scene.camera
    cam.location=(0.15,-9,2.85)
    cam.rotation_euler=(Vector((0,0,1.00))-cam.location).to_track_quat("-Z","Y").to_euler()
    cam.data.ortho_scale=5.15
    scene.cycles.samples=18
    scene.render.resolution_x=1792
    scene.render.resolution_y=850
    scene.render.filepath=str(review / "Roman Militia and Ranged - Front.png")
    for scr in bpy.data.screens:
        for ar in scr.areas:
            if ar.type=="VIEW_3D":
                view=ar.spaces.active.region_3d
                view.view_rotation=cam.rotation_euler.to_quaternion()
                view.view_location=(0,0,1)
                view.view_distance=5.4
    review.mkdir(parents=True,exist_ok=True)
    bpy.ops.file.pack_all()
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(review / "Roman Militia and Ranged.blend"),compress=True)
    bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    args=sys.argv[sys.argv.index("--")+1:]
    source,output,review=(Path(x).resolve() for x in args)
    bpy.ops.wm.open_mainfile(filepath=str(source))
    scene=bpy.context.scene
    hastatus=next(c for c in scene.collection.children if c.name.startswith("01"))
    triarius=next(c for c in scene.collection.children if c.name.startswith("02"))
    variants=make_variants(scene,hastatus)
    output.mkdir(parents=True,exist_ok=True)
    for unit,collection in {"hastati":hastatus,"triarii":triarius,**variants}.items():
        write(unit,collection,output/f"{unit}.bytes")
    preview(scene,variants,review)

