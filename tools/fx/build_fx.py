#!/usr/bin/env python3
"""Builds PocketHedron's filter effects (port/FezShims/Fx/*.psasm) into Direct3D 9 effect files (.fxb) for FNA.

Why this exists: FNA loads shaders only as Direct3D 9 effect binaries, and the usual compilers (fxc, or the
one FEZFX bundles) run only on Windows or under Wine. This script has no dependencies beyond Python 3, so the
effects build the same way on any machine. It assembles ps_2_0 pixel shaders written in D3D9 shader assembly,
adds the constant table (CTAB) that names each register, and wraps each shader in a one-technique,
one-pass effect. The pass sets only a pixel shader, so SpriteBatch's own vertex shader stays in use.

Usage: python3 tools/fx/build_fx.py            (writes port/FezShims/Fx/*.fxb)
       python3 tools/fx/build_fx.py --check    (fails if a .fxb is missing or out of date)

Source format, one instruction per line, ';' starts a comment:
    ; param <name> c<n>        a float4 effect parameter in constant register n
    ; param <name> s<n>        a sampler effect parameter in sampler register n
    ps_2_0
    def c3, 0.299, 0.587, 0.114, 0.5
    dcl t0.xy
    dcl_2d s0
    texld r0, t0, s0
    mad_sat r0.xyz, r1, c0, -c1.x
    mov oC0, r0
"""
import struct, sys, pathlib, re

ROOT = pathlib.Path(__file__).resolve().parents[2]
SRC = ROOT / "port/FezShims/Fx"

OPS = {"mov": (1, 2), "add": (2, 3), "sub": (3, 3), "mad": (4, 4), "mul": (5, 3), "rcp": (6, 2), "rsq": (7, 2),
       "dp3": (8, 3), "dp4": (9, 3), "min": (10, 3), "max": (11, 3), "lrp": (18, 4), "frc": (19, 2),
       "pow": (32, 3), "abs": (35, 2), "cmp": (88, 4), "dp2add": (90, 4), "texld": (66, 3)}
REG = {"r": 0, "v": 1, "c": 2, "t": 3, "oC": 8, "s": 10}
MOD = {"": 0, "-": 1}

def regbits(kind, num):
    t = REG[kind]
    return 0x80000000 | ((t & 7) << 28) | (((t >> 3) & 3) << 11) | num

def parse_reg(text):
    m = re.fullmatch(r"(oC|[rvcts])(\d+)(?:\.([xyzw]{1,4}))?", text)
    if not m: raise ValueError("bad register " + text)
    return m.group(1), int(m.group(2)), m.group(3) or ""

def dst(text, sat):
    kind, num, mask = parse_reg(text)
    wm = 0xF if not mask else sum(1 << "xyzw".index(ch) for ch in mask)
    return regbits(kind, num) | (wm << 16) | ((1 if sat else 0) << 20)

def src(text):
    mod = "-" if text.startswith("-") else ""
    kind, num, sw = parse_reg(text.lstrip("-"))
    sw = (sw or "xyzw")
    sw = (sw + sw[-1] * 4)[:4]  # .x means .xxxx, .xy means .xyyy, as in HLSL assembly
    code = sum("xyzw".index(ch) << (2 * i) for i, ch in enumerate(sw))
    return regbits(kind, num) | (code << 16) | (MOD[mod] << 24)

def op(code, args):
    return [code | (len(args) << 24)] + args

def ctab(params):
    """Constant table: tells MojoShader (and FNA) which effect parameter lives in which register."""
    n = len(params)
    head = 28; info = head; types = info + 20 * n
    body = bytearray()
    strings = bytearray(); string_at = {}
    def s(x):
        if x not in string_at:
            string_at[x] = len(strings); strings.extend(x.encode() + b"\0")
        return string_at[x]
    infos = bytearray(); tinfos = bytearray()
    for i, (name, kind, reg) in enumerate(params):
        cls, typ, rows, cols = (1, 3, 1, 4) if kind == "c" else (4, 12, 1, 1)
        tinfos += struct.pack("<6HI", cls, typ, rows, cols, 1, 0, 0)
    strbase = types + len(tinfos)
    for i, (name, kind, reg) in enumerate(params):
        infos += struct.pack("<I4HII", strbase + s(name), 2 if kind == "c" else 3, reg, 1, 0, types + 16 * i, 0)
    creator = strbase + s("PocketHedron build_fx.py"); target = strbase + s("ps_2_0")
    body += struct.pack("<7I", 28, creator, 0xFFFF0200, n, info, 0, target) + infos + tinfos + strings
    while len(body) % 4: body += b"\0"
    data = b"CTAB" + bytes(body)
    words = list(struct.unpack("<%dI" % (len(data) // 4), data))
    return [0xFFFE | (len(words) << 16)] + words

def assemble(text):
    params, toks = [], []
    for raw in text.splitlines():
        m = re.match(r"\s*;\s*param\s+(\w+)\s+([cs])(\d+)", raw)
        if m: params.append((m.group(1), m.group(2), int(m.group(3)))); continue
        line = raw.split(";")[0].strip()
        if not line: continue
        if line == "ps_2_0": continue
        name, _, rest = line.partition(" ")
        args = [a.strip() for a in rest.split(",")] if rest else []
        if name == "def":
            toks += op(81, [dst(args[0], False)] + [struct.unpack("<I", struct.pack("<f", float(v)))[0] for v in args[1:5]])
        elif name == "dcl":
            toks += op(31, [0x80000000, dst(args[0], False)])
        elif name == "dcl_2d":
            toks += op(31, [0x80000000 | (2 << 27), dst(args[0], False)])
        else:
            sat = name.endswith("_sat"); base = name[:-4] if sat else name
            code, count = OPS[base]
            if len(args) != count: raise ValueError(f"{line}: wants {count} operands")
            toks += op(code, [dst(args[0], sat)] + [src(a) for a in args[1:]])
    if not params: raise ValueError("no ; param lines")
    words = [0xFFFF0200] + ctab(params) + toks + [0x0000FFFF]
    return params, struct.pack("<%dI" % len(words), *words)

def effect(params, shader):
    """A Direct3D 9 effect (fx_2_0) with one technique, one pass and the pass's pixel shader."""
    base = bytearray(b"\0\0\0\0")  # offset 0 reads as "no string"
    def put(b):
        while len(base) % 4: base.append(0)
        at = len(base); base.extend(b); return at
    def string(x): b = x.encode() + b"\0"; return put(struct.pack("<I", len(b)) + b)
    entries = bytearray()
    for name, kind, reg in params:
        if kind == "c":
            t = put(struct.pack("<7I", 3, 1, string(name), 0, 0, 4, 1)); v = put(bytes(16))
        else:
            t = put(struct.pack("<5I", 12, 4, string(name), 0, 0)); v = put(struct.pack("<I", 0))  # no sampler states
        entries += struct.pack("<4I", t, v, 0, 0)
    tech, pass_ = string("Main"), string("P0")
    ps_type = put(struct.pack("<5I", 15, 4, 0, 0, 0)); ps_val = put(struct.pack("<I", 1))  # object 1
    while len(base) % 4: base.append(0)
    body = struct.pack("<4I", len(params), 1, 0, 2) + bytes(entries)
    body += struct.pack("<3I", tech, 0, 1) + struct.pack("<3I", pass_, 0, 1) + struct.pack("<4I", 147, 0, ps_type, ps_val)
    blob = shader + b"\0" * (-len(shader) % 4)
    body += struct.pack("<2I", 0, 1) + struct.pack("<6I", 0, 0, 0, 0, 0, len(shader)) + blob
    return struct.pack("<2I", 0xFEFF0901, len(base)) + bytes(base) + body

def main():
    check = "--check" in sys.argv; bad = 0
    for path in sorted(SRC.glob("*.psasm")):
        params, shader = assemble(path.read_text())
        out = path.with_suffix(".fxb"); data = effect(params, shader)
        if check:
            if not out.exists() or out.read_bytes() != data: print("out of date:", out.name); bad = 1
        else:
            out.write_bytes(data); print(f"{out.name}: {len(data)} bytes, {len(params)} parameters")
    return bad

if __name__ == "__main__":
    sys.exit(main())
