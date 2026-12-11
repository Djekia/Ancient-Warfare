"""Create editable light-infantry variants in the approved Republican Blender scene."""
import math

import bpy
from mathutils import Vector


LIGHT_UNITS = ("militia", "velites", "auxilia", "sagittarii")
TITLES = dict(zip(LIGHT_UNITS, ("Militia", "Velites", "Auxilia", "Sagittarii")))
TAKE = {
    "militia": ((0.34, 0.23, 0.12), (0.34, 0.14, 0.052), 0.29, "spear"),
    "velites": ((0.26, 0.20, 0.125), (0.30, 0.073, 0.035), 0.23, "javelin"),
    "auxilia": ((0.19, 0.052, 0.037), (0.29, 0.055, 0.029), 0.26, "javelin"),
    "sagittarii": ((0.15, 0.072, 0.048), None, 0, "bow"),
}
REMOVE = ("scutum", "short sword", "empty sword", "empty scabbard", "scabbard", "sword suspension",
          "pectoral", "chest harness", "rear harness", "helmet", "short madder", "greave")
LEFT = (0.272, -0.26, 1.135)
RIGHT = Vector((-0.333, -0.18, 1.278))


def material(name, rgb, metal=0.0, team=False):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*rgb, 1.0)
    mat.use_nodes = True
    p = mat.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*rgb, 1.0)
    p.inputs["Metallic"].default_value = metal
    p.inputs["Roughness"].default_value = 0.49 if metal else 0.72
    if team:
        nodes=mat.node_tree.nodes
        links=mat.node_tree.links
        grain=nodes.new("ShaderNodeTexNoise")
        grain.inputs["Scale"].default_value=27
        grain.inputs["Detail"].default_value=2
        shades=nodes.new("ShaderNodeValToRGB")
        shades.color_ramp.elements[0].color=(*(v*.72 for v in rgb),1)
        shades.color_ramp.elements[1].color=(*(v*1.17 for v in rgb),1)
        links.new(grain.outputs["Fac"],shades.inputs[0])
        links.new(shades.outputs[0],p.inputs["Base Color"])
    mat["Team tint"] = team
    return mat


def mesh(collection, name, vertices, faces, mat, smooth=False):
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    data.update()
    if mat:
        data.materials.append(mat)
    for face in data.polygons:
        face.use_smooth = smooth
    obj = bpy.data.objects.new(name, data)
    collection.objects.link(obj)
    return obj


def taper(collection, name, a, b, ra, rb, mat, n=8):
    a, b = Vector(a), Vector(b)
    axis = (b - a).normalized()
    u = axis.cross(Vector((0, 1, 0))).normalized()
    if u.length_squared < 0.01:
        u = axis.cross(Vector((1, 0, 0))).normalized()
    v = axis.cross(u)
    verts = [p + r * (u * math.cos(j * math.tau / n) + v * math.sin(j * math.tau / n))
             for p, r in ((a, ra), (b, rb)) for j in range(n)]
    faces = [(j, (j+1) % n, (j+1) % n+n, j+n) for j in range(n)]
    faces += [tuple(reversed(range(n))), tuple(range(n, 2*n))]
    return mesh(collection, name, verts, faces, mat, True)


def helmet(collection, unit, cloth, leather, metal):
    if unit == "velites":
        # Tapered pelt hood, with the ears and nose reading as a silhouette.
        mat = leather
        sections = ((1.586, .096, .096), (1.635, .111, .118), (1.695, .106, .111), (1.755, .070, .075))
    elif unit == "auxilia":
        mat = metal
        sections = ((1.618, .102, .102), (1.649, .112, .108), (1.719, .097, .093), (1.773, .045, .059))
    else:
        mat = cloth if unit == "sagittarii" else leather
        sections = ((1.610, .100, .100), (1.639, .103, .100), (1.700, .096, .088), (1.739, .067, .063))
    n = 16
    verts = [(wx*math.cos(k*math.tau/n), .011+wy*math.sin(k*math.tau/n), z)
             for z,wx,wy in sections for k in range(n)]
    if unit == "velites":
        # Open brow at the front and a drape at the rear.
        verts[:n] = [(x,y,z + (.044 if y < -.035 else -.033 if y > .040 else 0)) for x,y,z in verts[:n]]
    faces = [(j*n+k,j*n+(k+1)%n,(j+1)*n+(k+1)%n,(j+1)*n+k) for j in range(3) for k in range(n)]
    faces += [tuple(range(3*n,4*n))]
    mesh(collection, "Headgear · hood or cap", verts, faces, mat, True)
    if unit == "velites":
        for side in (-1, 1):
            x = side * .067
            v = [(x-.026,.031,1.715),(x+.029,.041,1.716),(x+side*.016,.058,1.825),
                 (x+.012,.073,1.733),(x-.022,.078,1.725)]
            mesh(collection, "Headgear · pelt ear", v, [(0,1,2),(1,3,2),(2,3,4),(0,2,4),(0,4,3,1)], leather)
        taper(collection, "Headgear · pelt muzzle", (0,-.067,1.697),(0,-.131,1.674),.044,.017,leather)
    else:
        for side in (-1, 1):
            v = [(side*.101,-.049,1.632),(side*.101,.048,1.621),(side*.085,.032,1.556),
                 (side*.079,-.033,1.566)]
            mesh(collection, "Headgear · side flap", v, [(0,1,2,3)], mat)
    if unit == "sagittarii":
        # Crimson head wrap with a knot and two short tails.
        taper(collection, "Headgear · red band", (0,.005,1.626),(0,.006,1.649),.104,.109,cloth,14)
        for j in (-1,1):
            taper(collection, "Headgear · tied ribbon", (.043*j,.099,1.645),(.034*j,.129,1.583),.013,.007,cloth,5)


def shield(collection, radius, oval, body, hide, iron, paint):
    c = Vector(LEFT) + Vector((.06,-.091,-.052))
    across = Vector((.89,.42,.12)).normalized()
    vertical = Vector((-.05,.02,1)).normalized()
    direction = across.cross(vertical).normalized()
    n = 20
    verts = [c + across*(radius*r*math.cos(k*math.tau/n))
             + vertical*(radius*oval*r*math.sin(k*math.tau/n)) + direction*d
             for r,d in ((1,-.020),(1,0),(.94,.009),(.42,.035)) for k in range(n)]
    verts += [c+direction*.049,c-direction*.026]
    faces = [(j*n+k,j*n+(k+1)%n,(j+1)*n+(k+1)%n,(j+1)*n+k) for j in range(3) for k in range(n)]
    for k in range(n):
        faces += [(4*n,3*n+k,3*n+(k+1)%n),(4*n+1,(k+1)%n,k)]
    obj = mesh(collection, "Shield · curved levy or skirmisher shield", verts, faces, body, True)
    for m in (hide, paint):
        obj.data.materials.append(m)
    for p in obj.data.polygons:
        if p.index<n*2 or (p.index>=n*3 and p.index%2):
            p.material_index = 1
    # Paint sits on the shield mesh rather than projecting out in front of it.
    for index in (2*n+1,2*n+11):
        obj.data.polygons[index].material_index=2
    taper(collection, "Shield · iron umbo", c+direction*.030,c+direction*.105,.070,.029,iron,12)
    p = Vector(LEFT)
    taper(collection, "Shield · hide grip", p-across*.057,p+across*.067,.018,.018,hide)


def add_gear(collection, unit, spec, light, dark, bronze, iron, wood, dye):
    if spec[1]:
        paint = material(TITLES[unit]+" · shield marking", (.53,.34,.122))
        shield(collection, spec[2],1.24 if unit=="auxilia" else 1.00,light,dark,iron,paint)
    if unit == "sagittarii":
        p = Vector(LEFT)
        # Curved composite bow: section positions are relative to the left palm.
        samples = ((-.55,-.012,.052),(-.46,.008,.019),(-.33,.004,-.003),(-.18,-.01,-.041),
                   (0,0,0),(.18,.012,-.042),(.33,.003,-.006),(.46,-.010,.021),(.55,-.017,.053))
        pts = [p + Vector((x,y,z)) for z,x,y in samples]
        for i,(a,b) in enumerate(zip(pts,pts[1:])):
            taper(collection, "Bow · laminated limb", a,b,.009+.007*min(i,7-i)/4,
                  .010+.006*min(i,7-i)/4,wood,6)
        taper(collection, "Bow · string",pts[0],pts[-1],.0024,.0024,dark,5)
        taper(collection, "Bow · leather grip",p-Vector((0,0,.056)),p+Vector((0,0,.056)),.024,.024,dark)
        bottom,top = Vector((.151,.134,.86)),Vector((-.194,.171,1.51))
        taper(collection,"Back quiver · leather",bottom,top,.061,.083,dark,10)
        taper(collection,"Back quiver · rim",top-Vector((0,0,.027)),top,.083,.084,bronze,10)
        for j in range(6):
            tail=top+Vector(((j%3-1)*.037,(j//3-.5)*.039,.14+.031*(j%3)))
            taper(collection,"Back quiver · arrow",tail-Vector((-.036,0,.24)),tail,.004,.004,wood,5)
            mesh(collection,"Back quiver · fletching",[tail+Vector(v) for v in ((-.014,0,-.04),(.016,0,-.042),(.003,0,.009))],[(0,1,2)],dye)
        nock=RIGHT+Vector((-.083,.026,.044))
        tip=RIGHT+Vector((.416,-.215,-.036))
        taper(collection,"Right weapon · held arrow",nock,tip,.004,.004,wood,5)
        taper(collection,"Right weapon · arrowhead",tip-Vector((.011,-.006,-.002)),
              tip+Vector((.037,-.018,-.004)),.010,.001,iron,4)
        mesh(collection,"Right weapon · red fletching",
             [nock,nock+Vector((.057,-.027,.015)),nock+Vector((.044,-.019,-.005))],
             [(0,1,2)],dye)
        return
    axis = Vector((-.33,-.19,.92) if unit=="militia" else (-.45,-.14,.88)).normalized()
    low = RIGHT-axis*(.80 if unit=="militia" else .56)
    high = RIGHT+axis*(.81 if unit=="militia" else .54)
    taper(collection,"Right weapon · ash shaft",low,high,.019 if unit=="militia" else .013,.011,wood)
    taper(collection,"Right weapon · hide grip",RIGHT-axis*.067,RIGHT+axis*.070,.025,.023,dark)
    taper(collection,"Right weapon · iron socket",high-axis*.035,high+axis*.06,.019,.013,iron)
    taper(collection,"Right weapon · point",high+axis*.036,high+axis*(.24 if unit=="militia" else .15),
          .032 if unit=="militia" else .019,.001,iron,4)
    if unit in ("velites","auxilia"):
        for i in range(2):
            a=Vector((.17+i*.032,.111,.779))
            b=a+Vector((-.28,.09,1.10))
            taper(collection,"Back javelin · ash",a,b,.010,.008,wood,6)
            taper(collection,"Back javelin · head",b,b+Vector((-.036,.012,.106)),.016,.001,iron,4)


def make_variants(scene, source):
    variants = {}
    for unit in LIGHT_UNITS:
        rgb, shield_color, _, _ = spec = TAKE[unit]
        c = bpy.data.collections.new(TITLES[unit])
        scene.collection.children.link(c)
        cloth = material(TITLES[unit]+" · tunic",rgb,team=True)
        dye = material(TITLES[unit]+" · dyed wool",(.30,.052,.026),team=True)
        hide = material(TITLES[unit]+" · leather",(.14,.079,.045))
        dark = material(TITLES[unit]+" · bridle leather",(.052,.034,.020))
        wood = material(TITLES[unit]+" · ash",(.27,.156,.070))
        iron = material(TITLES[unit]+" · iron",(.25,.27,.27),.7)
        bronze = material(TITLES[unit]+" · bronze",(.37,.211,.061),.55)
        light = material(TITLES[unit]+" · shield hide",shield_color or rgb)
        for ob in source.objects:
            label=ob.name.lower()
            if ob.type!="MESH" or label.startswith(REMOVE):
                continue
            clone=ob.copy()
            clone.data=ob.data.copy()
            clone.parent=None
            clone.location=(0,0,0)
            c.objects.link(clone)
            if label.startswith(("worked wool tunic","short sleeve")):
                clone.data.materials.clear()
                clone.data.materials.append(cloth)
            if label.startswith("head · sculpted"):
                # Change cheek and jaw width subtly across the four silhouettes.
                scale={"militia":1.08,"velites":.96,"auxilia":1.03,"sagittarii":.99}[unit]
                for v in clone.data.vertices:
                    if v.co.z < 1.56:
                        v.co.x *= scale
        if unit=="militia":
            # Thin leather panels and diagonal wrapping on a levy's open tunic.
            profile=[(-.176,1.323),(-.114,1.368),(-.076,1.305),(.077,1.305),
                     (.117,1.366),(.182,1.306),(.129,1.102),(0,1.084),(-.134,1.113)]
            front=[(x,-.125+.11*abs(x),z) for x,z in profile]
            front.append((0,-.137,1.227))
            mesh(c,"Chest armour · sleeveless leather vest",front,
                 [(i,(i+1)%9,9) for i in range(9)],hide,True)
            for j in (-1,1):
                v=[(j*.122,-.132,1.332),(j*.093,-.138,1.349),
                   (-j*.070,-.142,1.123),(-j*.106,-.137,1.110)]
                mesh(c,"Chest armour · crossed leather strap",v,[(0,1,2,3)],dark)
        elif unit=="auxilia":
            mat=material("Auxilia · scale vest",(.16,.133,.095),.49)
            for j in range(6):
                z=1.109+j*.037
                for i in range(9):
                    x=(i-4)*.030+(.008 if j%2 else 0)
                    y=-.137+.25*abs(x)
                    v=[(x-.016,y+.003,z+.046),(x+.016,y+.003,z+.046),
                       (x+.014,y-.006,z+.010),(x,y-.010,z),(x-.014,y-.006,z+.010)]
                    mesh(c,"Chest armour · overlapping scale",v,[(0,1,2,3,4)],mat)
                v=[(-.150,.114,z),(-.095,.133,z),(.091,.133,z),(.150,.115,z),
                   (-.156,.119,z+.045),(-.102,.138,z+.045),(.102,.141,z+.045),(.153,.121,z+.045)]
                mesh(c,"Chest armour · back lining",v,[(4,5,1,0),(5,6,2,1),(6,7,3,2)],mat)
        helmet(c,unit,dye,hide,bronze)
        add_gear(c,unit,spec,light,dark,bronze,iron,wood,dye)
        variants[unit]=c
    return variants

