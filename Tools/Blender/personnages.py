"""
Jeu du Chat : génère les pièces des personnages (corps, motifs, oreilles, chapeaux, bouche, accessoires)
et les écrit en .obj dans Assets/Resources/Personnages.

Lancer dans Blender (onglet Scripting > Run Script), ou en ligne de commande :
    blender --background --python Tools/Blender/personnages.py
La forme du corps (SHAPES, F) doit rester identique à RunnerFactory.Parts.cs.
"""
import bpy, bmesh, math, random, os
from mathutils import Matrix, Vector

OUT = "C:/Users/Asus/Documents/JeuDuChat/Assets/Resources/Personnages/"
SHAPES = {"feve": (2.0, 0.46, 0.41, 2.5), "boule": (1.78, 0.57, 0.53, 2.2),
          "grand": (2.2, 0.38, 0.35, 2.8), "poire": (1.95, 0.56, 0.36, 2.3)}
F = 0.92  # aplati devant-derrière


def smooth01(t):
    t = max(0.0, min(1.0, t)); return t * t * (3 - 2 * t)


def rmax(shape, u):
    h, rb, rt, n = SHAPES[shape]
    return rb + (rt - rb) * smooth01((u + 1) / 2)


def radius_at(shape, z):
    h, rb, rt, n = SHAPES[shape]
    u = (z - h / 2) / (h / 2)
    if abs(u) >= 1: return 0.0
    return rmax(shape, u) * (1 - abs(u) ** n) ** (1 / n)


def body_profile(shape, off=0.0, rings=44):
    h, rb, rt, n = SHAPES[shape]
    pts = []
    for j in range(1, rings):
        th = -math.pi / 2 + math.pi * j / rings
        s, c = math.sin(th), math.cos(th)
        u = math.copysign(abs(s) ** (2 / n), s)
        r = abs(c) ** (2 / n) * rmax(shape, u)
        pts.append((r + off, h / 2 + u * h / 2))
    return pts, (0.0 - off * 0.5), (h + off * 0.5)


def lathe_solid(bm, pts, zbot, ztop, seg=48, fy=1.0, flip=False):
    rings = []
    for r, z in pts:
        ring = []
        for k in range(seg):
            a = 2 * math.pi * k / seg
            ring.append(bm.verts.new((r * math.sin(a), -r * math.cos(a) * fy, z)))
        rings.append(ring)
    bot = bm.verts.new((0, 0, zbot)); top = bm.verts.new((0, 0, ztop))

    def face(vs):
        bm.faces.new(list(reversed(vs)) if flip else vs)
    for k in range(seg):
        k2 = (k + 1) % seg
        face([bot, rings[0][k2], rings[0][k]])
        face([top, rings[-1][k], rings[-1][k2]])
        for i in range(len(rings) - 1):
            face([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])


def lathe_loop(bm, loop, seg=48, fy=1.0, center=(0, 0, 0)):
    cx, cy, cz = center
    rings = []
    for r, z in loop:
        rings.append([bm.verts.new((cx + r * math.sin(2 * math.pi * k / seg), cy - r * math.cos(2 * math.pi * k / seg) * fy, cz + z)) for k in range(seg)])
    m = len(rings)
    for k in range(seg):
        k2 = (k + 1) % seg
        for i in range(m):
            i2 = (i + 1) % m
            bm.faces.new([rings[i][k], rings[i][k2], rings[i2][k2], rings[i2][k]])


def torus(bm, R, r, seg=40, rseg=12, arc=None, mat=Matrix()):
    a0, a1 = (0, 360) if arc is None else arc
    closed = arc is None
    n = seg if closed else seg + 1
    rings = []
    for k in range(n):
        a = math.radians(a0 + (a1 - a0) * k / seg)
        ring = []
        for j in range(rseg):
            b = 2 * math.pi * j / rseg
            p = Vector(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
            ring.append(bm.verts.new(mat @ p))
        rings.append(ring)
    for k in range(n if closed else n - 1):
        k2 = (k + 1) % n
        for j in range(rseg):
            j2 = (j + 1) % rseg
            bm.faces.new([rings[k][j], rings[k2][j], rings[k2][j2], rings[k][j2]])
    if not closed:
        for idx, ring in ((0, rings[0]), (1, rings[-1])):
            c = bm.verts.new(sum((v.co for v in ring), Vector()) / len(ring))
            for j in range(rseg):
                vs = [c, ring[j], ring[(j + 1) % rseg]]
                if idx == 1: vs.reverse()
                try: bm.faces.new(vs)
                except ValueError: pass


def T(x=0, y=0, z=0, s=(1, 1, 1), rx=0, ry=0, rz=0):
    R = Matrix.Rotation(math.radians(rz), 4, 'Z') @ Matrix.Rotation(math.radians(ry), 4, 'Y') @ Matrix.Rotation(math.radians(rx), 4, 'X')
    return Matrix.Translation((x, y, z)) @ R @ Matrix.Diagonal((s[0], s[1], s[2], 1))


def sphere(bm, r, mat, u=24, v=16):
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=r, matrix=mat)


def half_sphere(bm, r, mat, u=32, v=20):
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=u, v_segments=v, radius=r)
    bmesh.ops.delete(tmp, geom=[x for x in tmp.verts if x.co.z < -1e-4], context='VERTS')
    bmesh.ops.transform(tmp, matrix=mat, verts=tmp.verts)
    m = bpy.data.meshes.new("tmp"); tmp.to_mesh(m); tmp.free(); bm.from_mesh(m); bpy.data.meshes.remove(m)


def cone(bm, r1, r2, depth, mat, seg=24, caps=True):
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r1, radius2=r2, depth=depth, matrix=mat)


def to_mesh(bm, name, sharp=None):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    me.shade_smooth()
    if sharp: me.set_sharp_from_angle(angle=math.radians(sharp))
    return me


exported = {}


def write_obj(me, name):
    me.calc_loop_triangles()
    cn = me.corner_normals
    L = ["# Jeu du Chat - " + name, "o " + name]
    for v in me.vertices: L.append("v %.5f %.5f %.5f" % (v.co.x, v.co.z, -v.co.y))
    for i in range(len(me.loops)):
        n = cn[i].vector; L.append("vn %.4f %.4f %.4f" % (n.x, n.z, -n.y))
    for t in me.loop_triangles:
        L.append("f " + " ".join("%d//%d" % (me.loops[l].vertex_index + 1, l + 1) for l in t.loops))
    with open(OUT + name + ".obj", "w", newline="\n") as f: f.write("\n".join(L) + "\n")
    exported[name] = len(me.loop_triangles)


def build(name, fn, sharp=None, show=None):
    bm = bmesh.new(); fn(bm); me = to_mesh(bm, name, sharp); write_obj(me, name)
    if show is not None: place(me, name, show)
    return me


# ---------------- Vitrine dans Blender (pour vérifier à l'oeil)
def vitrine():
    col = bpy.data.collections.get("Personnages")
    if col is None:
        col = bpy.data.collections.new("Personnages"); bpy.context.scene.collection.children.link(col)
    return col


def place(me, name, loc):
    col = vitrine()
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old, do_unlink=True)
    ob = bpy.data.objects.new(name, me); ob.location = loc; col.objects.link(ob)
    return ob


# ---------------- Booléens (motifs)
def mesh_obj(name, fn):
    bm = bmesh.new(); fn(bm)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    return ob


def boolean(target, cutter, op):
    mod = target.modifiers.new("b", 'BOOLEAN'); mod.operation = op; mod.solver = 'EXACT'; mod.object = cutter
    mod.use_self = True; mod.use_hole_tolerant = True
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(target.evaluated_get(dg))
    target.modifiers.remove(mod)
    old = target.data; target.data = me; bpy.data.meshes.remove(old)
    return target


def drop(*obs):
    for o in obs:
        me = o.data; bpy.data.objects.remove(o, do_unlink=True)
        if me and me.users == 0: bpy.data.meshes.remove(me)


# ================================================================ Construction

def shell(sh):
    def fn(bm):
        p1, b1, t1 = body_profile(sh, 0.016); lathe_solid(bm, p1, b1 - 0.01, t1 + 0.01, 64, F)
        p2, b2, t2 = body_profile(sh, 0.005); lathe_solid(bm, p2, b2, t2, 64, F, flip=True)
    return mesh_obj("coque_" + sh, fn)

def finish(ob, name, loc):
    me = ob.data.copy(); me.name = name; me.shade_smooth(); write_obj(me, name); place(me, name, loc); drop(ob)

times = {}
import time
for i, sh in enumerate(SHAPES):
    h, rb, rt, n = SHAPES[sh]
    t0 = time.time()
    # Ventre clair : ovale devant
    zc = h * 0.40; R = radius_at(sh, zc)
    s = shell(sh)
    cut = mesh_obj("c", lambda bm: sphere(bm, 1.0, T(0, -R * F, zc, s=(R * 0.66, R * 0.75, h * 0.25)), 48, 32))
    boolean(s, cut, 'INTERSECT'); drop(cut); finish(s, "motif_ventre_" + sh, (i * 1.6, 2, 0))
    # Rayures de tigre : bandes inclinées, sauf sur le ventre et le visage
    s = shell(sh)
    def bands(bm):
        for k, f in enumerate([0.2, 0.33, 0.46, 0.59, 0.72, 0.85]):
            w = 0.055 if k % 2 == 0 else 0.045
            bmesh.ops.create_cube(bm, size=1.0, matrix=T(0, 0, h * f, s=(3, 3, w), rx=12 if k % 2 else -12))
    cut = mesh_obj("c", bands)
    boolean(s, cut, 'INTERSECT'); drop(cut)
    front = mesh_obj("c", lambda bm: sphere(bm, 1.0, T(0, -rb * 1.05, h * 0.5, s=(rb * 0.55, rb * 0.7, h * 0.42)), 48, 32))
    boolean(s, front, 'DIFFERENCE'); drop(front); finish(s, "motif_rayures_" + sh, (i * 1.6, 4, 0))
    # Taches : ronds sur les côtés et le dos
    s = shell(sh)
    rnd = random.Random(11)
    def spots(bm):
        placed = []
        tries = 0
        while len(placed) < 11 and tries < 400:
            tries += 1
            z = h * rnd.uniform(0.15, 0.88); a = math.radians(rnd.uniform(55, 305))
            rr = rnd.uniform(0.07, 0.13)
            r0 = radius_at(sh, z)
            c = Vector((r0 * math.sin(a), -r0 * math.cos(a) * F, z))
            if any((c - p).length < rr + q + 0.05 for p, q in placed): continue
            placed.append((c, rr)); sphere(bm, rr, T(c.x, c.y, c.z), 20, 14)
    cut = mesh_obj("c", spots)
    boolean(s, cut, 'INTERSECT'); drop(cut); finish(s, "motif_taches_" + sh, (i * 1.6, 6, 0))
    times[sh] = round(time.time() - t0, 1)



# ----------------------------------------------------------------

# Corps dans la vitrine
for i, sh in enumerate(SHAPES):
    pts, zb, zt = body_profile(sh)
    build("corps_" + sh, lambda bm, pts=pts, zb=zb, zt=zt: lathe_solid(bm, pts, zb, zt, 48, F), show=(i * 1.6, 0, 0))

X = 8.0  # colonne des accessoires
# ---------------- Oreilles (origine à la base, vers le haut, devant = -Y)
build("oreille_chat", lambda bm: cone(bm, 0.13, 0.012, 0.28, T(0, 0, 0.14, s=(1, 0.42, 1)), 20), show=(X, 0, 0))
build("oreille_chat_int", lambda bm: cone(bm, 0.08, 0.008, 0.18, T(0, -0.04, 0.1, s=(1, 0.2, 1)), 20), show=(X, 0, 0))
build("oreille_ours", lambda bm: sphere(bm, 0.12, T(0, 0, 0.07, s=(1, 0.45, 1))), show=(X + 0.5, 0, 0))
build("oreille_ours_int", lambda bm: sphere(bm, 0.072, T(0, -0.038, 0.075, s=(1, 0.25, 1))), show=(X + 0.5, 0, 0))
build("oreille_lapin", lambda bm: sphere(bm, 1.0, T(0, 0, 0.23, s=(0.075, 0.04, 0.25))), show=(X + 1.0, 0, 0))
build("oreille_lapin_int", lambda bm: sphere(bm, 1.0, T(0, -0.026, 0.23, s=(0.045, 0.02, 0.19))), show=(X + 1.0, 0, 0))
def antenne(bm):
    tmp = bmesh.new()
    cone(tmp, 0.018, 0.014, 0.3, T(0, 0, 0.15), 10)
    for v in tmp.verts:
        t = max(0.0, v.co.z) / 0.3; v.co.x += 0.09 * t * t; v.co.y += 0.03 * t * t
    m = bpy.data.meshes.new("t"); tmp.to_mesh(m); tmp.free(); bm.from_mesh(m); bpy.data.meshes.remove(m)
build("antenne_tige", antenne, show=(X + 1.5, 0, 0))
build("antenne_boule", lambda bm: sphere(bm, 0.055, T(0.09, 0.03, 0.31)), show=(X + 1.5, 0, 0))
def corne(bm):
    tmp = bmesh.new()
    bmesh.ops.create_cone(tmp, cap_ends=True, cap_tris=False, segments=16, radius1=0.07, radius2=0.004, depth=0.27, matrix=T(0, 0, 0.135))
    bmesh.ops.subdivide_edges(tmp, edges=[e for e in tmp.edges if abs(e.verts[0].co.z - e.verts[1].co.z) > 0.01], cuts=6)
    for v in tmp.verts:
        t = max(0.0, v.co.z) / 0.27; v.co.x += 0.12 * t * t; v.co.z -= 0.03 * t * t
    m = bpy.data.meshes.new("t"); tmp.to_mesh(m); tmp.free(); bm.from_mesh(m); bpy.data.meshes.remove(m)
build("corne", corne, show=(X + 2.0, 0, 0))

# ---------------- Chapeaux (origine au centre de la base, rayon de base 0.3)
Y = 2.0
def casquette(bm):
    half_sphere(bm, 0.31, T(0, 0, 0, s=(1, 1, 0.62)))
    lathe_loop(bm, [(0.235, -0.008), (0.24, 0.0), (0.235, 0.008), (0.0, 0.006), (0.0, -0.006)], 32, 1.0, (0, -0.27, 0.02))
    sphere(bm, 0.03, T(0, 0, 0.19, s=(1, 1, 0.6)), 12, 8)
build("chapeau_casquette", casquette, show=(X, Y, 0))
build("chapeau_haut", lambda bm: (
    lathe_loop(bm, [(0.43, 0.0), (0.44, 0.012), (0.43, 0.025), (0.29, 0.03), (0.0, 0.03), (0.0, 0.0)], 48),
    lathe_solid(bm, [(0.265, 0.03), (0.27, 0.2), (0.285, 0.45), (0.28, 0.465)], 0.03, 0.468, 48)), sharp=40, show=(X + 1, Y, 0))
build("chapeau_haut_b", lambda bm: lathe_loop(bm, [(0.274, 0.035), (0.279, 0.035), (0.281, 0.11), (0.276, 0.11)], 48), sharp=40, show=(X + 1, Y, 0))
def bonnet(bm):
    half_sphere(bm, 0.305, T(0, 0, 0, s=(1, 1, 0.92)))
    torus(bm, 0.3, 0.055, 48, 14, mat=T(0, 0, 0.035))
build("chapeau_bonnet", bonnet, show=(X + 2, Y, 0))
build("chapeau_bonnet_b", lambda bm: bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.09, matrix=T(0, 0, 0.33)), show=(X + 2, Y, 0))
def couronne(bm):
    lathe_loop(bm, [(0.27, 0.0), (0.295, 0.0), (0.3, 0.06), (0.295, 0.12), (0.27, 0.12)], 48)
    for k in range(6):
        a = math.radians(k * 60)
        p = (0.282 * math.sin(a), -0.282 * math.cos(a))
        cone(bm, 0.055, 0.008, 0.14, T(p[0], p[1], 0.19, s=(1, 0.45, 1), rz=-k * 60 + 0), 12)
        sphere(bm, 0.026, T(p[0], p[1], 0.265), 12, 8)
build("chapeau_couronne", couronne, sharp=50, show=(X + 3, Y, 0))
def joyaux(bm):
    for k in range(6):
        a = math.radians(k * 60 + 30)
        sphere(bm, 0.028, T(0.298 * math.sin(a), -0.298 * math.cos(a), 0.06, s=(1, 1, 1.2)), 12, 8)
build("chapeau_couronne_b", joyaux, show=(X + 3, Y, 0))
def helice(bm):
    half_sphere(bm, 0.31, T(0, 0, 0, s=(1, 1, 0.62)))
    cone(bm, 0.018, 0.018, 0.1, T(0, 0, 0.22), 10)
build("chapeau_helice", helice, show=(X + 4, Y, 0))
def pales(bm):  # origine sur l'axe de rotation
    sphere(bm, 0.032, T(), 12, 8)
    for side in (-1, 1):
        sphere(bm, 1.0, T(0.17 * side, 0, 0, s=(0.16, 0.045, 0.012), rx=18 * side), 20, 10)
build("chapeau_helice_pales", pales, show=(X + 4, Y, 0.27))
build("chapeau_paille", lambda bm: lathe_solid(bm, [(0.52, -0.01), (0.53, 0.0), (0.45, 0.02), (0.31, 0.035), (0.295, 0.08), (0.28, 0.17), (0.2, 0.2)], -0.015, 0.205, 56), sharp=50, show=(X + 5, Y, 0))
build("chapeau_paille_b", lambda bm: lathe_loop(bm, [(0.302, 0.038), (0.31, 0.04), (0.298, 0.095), (0.29, 0.095)], 56), sharp=50, show=(X + 5, Y, 0))
build("chapeau_aureole", lambda bm: torus(bm, 0.22, 0.028, 48, 12), show=(X + 6, Y, 0.3))

# ---------------- Bouche (origine au centre de l'arc, face vers -Y)
build("bouche_sourire", lambda bm: torus(bm, 0.075, 0.016, 24, 10, arc=(200, 340), mat=T(rx=90)), show=(X, 4, 0))

# ---------------- Accessoires
def echarpe(bm):  # origine au centre de l'anneau, rayon 0.45
    torus(bm, 0.45, 0.075, 56, 14, mat=T(s=(1, 1, 0.85)))
    for k, (x, ang) in enumerate(((0.16, 8), (0.28, -6))):
        bmesh.ops.create_cube(bm, size=1.0, matrix=T(x, -0.47 + k * 0.03, -0.2 - k * 0.03, s=(0.13, 0.035, 0.34), ry=ang, rx=-8))
build("echarpe", echarpe, sharp=60, show=(X, 6, 1))
def lunettes(bm):  # origine entre les yeux, face vers -Y
    for side in (-1, 1):
        torus(bm, 0.085, 0.014, 32, 10, mat=T(0.15 * side, 0, 0, rx=90))
        cone(bm, 0.011, 0.011, 0.26, T(0.235 * side, 0.13, 0.02, rx=90), 8)
    torus(bm, 0.04, 0.011, 16, 8, arc=(20, 160), mat=T(0, 0, -0.005, rx=90))
build("lunettes", lunettes, show=(X + 1.2, 6, 1))
def noeud(bm):  # origine au noeud central, face vers -Y
    sphere(bm, 0.04, T(s=(1, 0.8, 1)), 16, 10)
    for side in (-1, 1):
        cone(bm, 0.075, 0.03, 0.13, T(0.07 * side, 0.005, 0, s=(1, 0.45, 1), ry=-90 * side), 20)
build("noeud", noeud, show=(X + 2.2, 6, 1))


print('Pièces exportées :', len(exported))
