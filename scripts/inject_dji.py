import sys, struct, os, json, hashlib

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

CONTAINERS = {b'moov', b'trak', b'mdia', b'minf', b'stbl', b'dinf', b'udta', b'edts', b'meta', b'ilst'}
META_PREFIX = {b'meta'}

class Box:
    def __init__(self, typ, payload=b'', children=None, prefix=b''):
        self.typ = typ
        self.payload = payload
        self.children = children
        self.prefix = prefix
    def serialize(self):
        if self.children is None:
            content = self.prefix + self.payload
        else:
            content = self.prefix + b''.join(c.serialize() for c in self.children)
        size = 8 + len(content)
        if size > 0xFFFFFFFF:
            return struct.pack('>I4sQ', 1, self.typ, 16 + len(content)) + content
        return struct.pack('>I4s', size, self.typ) + content
    def find(self, typ):
        if self.children is None: return None
        for c in self.children:
            if c.typ == typ: return c
        return None
    def findall(self, typ):
        if self.children is None: return []
        return [c for c in self.children if c.typ == typ]

def parse_boxes(data, start=0, end=None):
    if end is None: end = len(data)
    out = []
    o = start
    while o + 8 <= end:
        sz, typ = struct.unpack('>I4s', data[o:o+8])
        hdr = 8
        if sz == 1:
            if o + 16 > end: break
            sz = struct.unpack('>Q', data[o+8:o+16])[0]
            hdr = 16
        if sz < hdr or o + sz > end:
            break
        body_start = o + hdr
        body_end = o + sz
        if typ in CONTAINERS:
            prefix = b''
            cs = body_start
            if typ in META_PREFIX:
                prefix = data[body_start:body_start+4]
                cs += 4
            children = parse_boxes(data, cs, body_end)
            out.append(Box(typ, children=children, prefix=prefix))
        else:
            out.append(Box(typ, payload=data[body_start:body_end]))
        o += sz
    return out

def parse_one(data, typ):
    for b in parse_boxes(data):
        if b.typ == typ: return b
    return None

def fullbox_payload(version_flags, payload):
    return version_flags + payload

def get_stbl(trak):
    mdia = trak.find(b'mdia'); minf = mdia.find(b'minf') if mdia else None
    return minf.find(b'stbl') if minf else None

def stsd_tag(stbl):
    stsd = stbl.find(b'stsd')
    if not stsd: return None
    p = stsd.payload
    # version/flags 4, entry_count 4, first entry size/type
    if len(p) < 16: return None
    return p[12:16]

def extract_samples(full, trak):
    stbl = get_stbl(trak)
    stsz = stbl.find(b'stsz'); stsc = stbl.find(b'stsc'); stco = stbl.find(b'stco'); co64 = stbl.find(b'co64')
    p = stsz.payload
    sample_size = struct.unpack('>I', p[4:8])[0]
    count = struct.unpack('>I', p[8:12])[0]
    sizes = []
    if sample_size == 0:
        for i in range(count):
            sizes.append(struct.unpack('>I', p[12+i*4:16+i*4])[0])
    else:
        sizes = [sample_size] * count
    p = stsc.payload
    n = struct.unpack('>I', p[4:8])[0]
    stsc_entries = []
    for i in range(n):
        a,b,c = struct.unpack('>III', p[8+i*12:20+i*12])
        stsc_entries.append((a,b,c))
    p = stco.payload
    n = struct.unpack('>I', p[4:8])[0]
    offsets = [struct.unpack('>I', p[8+i*4:12+i*4])[0] for i in range(n)]
    samples = []
    si = 0
    for ci, off in enumerate(offsets, start=1):
        # find applicable stsc entry
        chosen = None
        for e in stsc_entries:
            if e[0] <= ci: chosen = e
            else: break
        spc = chosen[1] if chosen else 0
        pos = off
        for j in range(spc):
            if si >= count: break
            sz = sizes[si]
            samples.append(full[pos:pos+sz])
            pos += sz
            si += 1
    return samples, sizes, stsc_entries

def make_stco(offsets):
    return Box(b'stco', payload=struct.pack('>II', 0, len(offsets)) + b''.join(struct.pack('>I', x) for x in offsets))

def make_stsc_one_per_chunk():
    return Box(b'stsc', payload=struct.pack('>IIIII', 0, 1, 1, 1, 1))

def make_stsz(sizes):
    return Box(b'stsz', payload=struct.pack('>III', 0, 0, len(sizes)) + b''.join(struct.pack('>I', x) for x in sizes))

def clone_box(b):
    return parse_boxes(b.serialize())[0]

def make_udta(template_udta, uid, fsid):
    udta = clone_box(template_udta)
    for c in udta.children:
        if c.typ == b'\xa9uid':
            c.payload = uid
        elif c.typ == b'fsid':
            c.payload = fsid.encode('utf-8')
    return udta

def find_trak_by_tag(moov, tag):
    for t in moov.findall(b'trak'):
        stbl = get_stbl(t)
        if stbl and stsd_tag(stbl) == tag:
            return t
    return None

def inject(base_path, template_path, out_path, suffix, uid_hex=None):
    base = open(base_path, 'rb').read()
    tpl = open(template_path, 'rb').read()

    # top-level of base
    boxes = parse_boxes(base)
    ftyp = boxes[0]
    mdat = None
    moov = None
    prefix_boxes = []
    for b in boxes:
        if b.typ == b'mdat' and mdat is None:
            mdat = b
        elif b.typ == b'moov':
            moov = b
        elif mdat is None and moov is None:
            prefix_boxes.append(b)
    if mdat is None or moov is None:
        raise RuntimeError('base missing mdat/moov')
    old_mdat_offset = base.find(b'mdat') - 4  # works for our files, header 8
    old_mdat_payload = mdat.payload
    # recompute exact offset via serialization of prefix
    prefix_bytes = b''.join(b.serialize() for b in prefix_boxes)
    old_mdat_offset = len(prefix_bytes)

    tpl_moov = parse_one(tpl, b'moov')
    tpl_udta = tpl_moov.find(b'udta')
    tpl_djmd = find_trak_by_tag(tpl_moov, b'djmd')
    if not (tpl_udta and tpl_djmd):
        raise RuntimeError('template missing udta/djmd')
    # The trailing top-level 'meta' (64 bytes) is a sibling of udta.
    # Our recursive parser can lose it, so take the exact raw bytes from the end.
    tpl_tail_meta = None
    if len(tpl) >= 64:
        sz, typ = struct.unpack('>I4s', tpl[-64:-56])
        if sz == 64 and typ == b'meta':
            tpl_tail_meta = Box(b'meta', payload=tpl[-56:])

    # extract djmd samples from template's mdat
    tpl_mdat = parse_one(tpl, b'mdat')
    tpl_mdat_offset = len(b''.join(b.serialize() for b in parse_boxes(tpl)[:1]))  # wrong if free
    # compute exact template mdat payload start
    acc = 0
    for b in parse_boxes(tpl):
        if b.typ == b'mdat':
            tpl_mdat_offset = acc
            break
        acc += len(b.serialize())
    tpl_samples, tpl_sizes, tpl_stsc = extract_samples(tpl, tpl_djmd)
    if not tpl_samples:
        raise RuntimeError('no djmd samples')

    # new mdat payload: old + djmd data
    djmd_data = b''.join(tpl_samples)
    new_mdat_payload = old_mdat_payload + djmd_data
    new_mdat = Box(b'mdat', payload=new_mdat_payload)
    mdat_data_start = len(prefix_bytes) + 8 + len(old_mdat_payload)

    # clone djmd trak and rebuild its stbl tables
    trak = clone_box(tpl_djmd)
    stbl = get_stbl(trak)
    for c in list(stbl.children):
        if c.typ in (b'stsc', b'stsz', b'stco', b'co64'):
            stbl.children.remove(c)
    # keep stsd/stts order; append after stts
    offsets = []
    pos = mdat_data_start
    for s in tpl_samples:
        offsets.append(pos)
        pos += len(s)
    insert_at = 0
    for i, c in enumerate(stbl.children):
        if c.typ == b'stts': insert_at = i + 1
    stbl.children.insert(insert_at, make_stsc_one_per_chunk())
    stbl.children.insert(insert_at + 1, make_stsz([len(s) for s in tpl_samples]))
    stbl.children.insert(insert_at + 2, make_stco(offsets))

    # udta with matching uid + fsid path
    uid = bytes.fromhex(uid_hex) if uid_hex else hashlib.md5((suffix + out_path).encode('utf-8')).digest()[:4]
    fsid = '/mnt/media_rw/emulated/DCIM/DJI_001/' + os.path.basename(out_path)
    udta = make_udta(tpl_udta, uid, fsid)

    # add track/udta to moov; drop any existing udta/meta from the base
    moov_children = moov.children
    moov_children[:] = [c for c in moov_children if c.typ not in (b'udta', b'meta')]
    moov_children.append(trak)
    moov_children.append(udta)
    if tpl_tail_meta is not None:
        moov_children.append(tpl_tail_meta)

    # update mvhd next_track_ID to 4 (last 4 bytes of payload for v0)
    mvhd = moov.find(b'mvhd')
    if mvhd and len(mvhd.payload) >= 4:
        p = bytearray(mvhd.payload)
        p[-4:] = struct.pack('>I', 4)
        mvhd.payload = bytes(p)

    new_moov = Box(b'moov', children=moov.children)
    out = prefix_bytes + new_mdat.serialize() + new_moov.serialize()
    open(out_path, 'wb').write(out)
    print('wrote', out_path, len(out), 'uid', uid.hex(), 'samples', len(tpl_samples), 'video_offset', old_mdat_offset)
    return out_path

if __name__ == '__main__':
    base, tpl, outp, suffix = sys.argv[1:5]
    uid = sys.argv[5] if len(sys.argv) > 5 else None
    inject(base, tpl, outp, suffix, uid)
