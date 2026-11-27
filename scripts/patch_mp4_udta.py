import sys, struct, os

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

def parse_boxes(data, start=0, end=None):
    if end is None:
        end = len(data)
    out = []
    o = start
    while o + 8 <= end:
        sz, typ = struct.unpack('>I4s', data[o:o+8])
        hdr = 8
        if sz == 1:
            if o + 16 > end:
                break
            sz = struct.unpack('>Q', data[o+8:o+16])[0]
            hdr = 16
        if sz < hdr or o + sz > end:
            break
        out.append((typ, o, sz, hdr))
        o += sz
    return out

def make_box(typ, payload):
    return struct.pack('>I4s', 8 + len(payload), typ) + payload

def find_box(data, start, end, typ):
    for t, o, sz, hdr in parse_boxes(data, start, end):
        if t == typ:
            return o, sz, hdr
    return None

def main():
    if len(sys.argv) != 4:
        print('usage: patch_mp4_udta.py <mp4> <new_basename> <uid_hex>')
        return 2
    path, newbase, uid_hex = sys.argv[1], sys.argv[2], sys.argv[3]
    uid = bytes.fromhex(uid_hex)
    if len(uid) != 4:
        raise ValueError('uid must be 4 bytes')
    data = bytearray(open(path, 'rb').read())

    tops = parse_boxes(data)
    moov = None
    mdat_seen = False
    for i, (t, o, sz, hdr) in enumerate(tops):
        if t == b'mdat':
            mdat_seen = True
        if t == b'moov':
            moov = (i, o, sz, hdr)
    if moov is None:
        raise RuntimeError('no moov')
    mi, mo, msz, mhdr = moov
    if mi != len(tops) - 1:
        raise RuntimeError('moov is not the last top-level box; this template is not supported')
    if not mdat_seen:
        raise RuntimeError('no mdat')

    # moov children
    children = parse_boxes(data, mo + mhdr, mo + msz)
    udta = None
    for t, o, sz, hdr in children:
        if t == b'udta':
            udta = (t, o, sz, hdr)
            break
    if udta is None:
        raise RuntimeError('no udta in moov')
    ut, uo, usz, uhdr = udta

    # udta children
    uchildren = parse_boxes(data, uo + uhdr, uo + usz)
    uid_box = None
    fsid_box = None
    for t, o, sz, hdr in uchildren:
        if t == b'\xa9uid':
            uid_box = (t, o, sz, hdr)
        elif t == b'fsid':
            fsid_box = (t, o, sz, hdr)
    if uid_box is None or fsid_box is None:
        raise RuntimeError('no uid/fsid in udta')

    old_fsid = bytes(data[fsid_box[1] + fsid_box[3]: fsid_box[1] + fsid_box[2]])
    d = old_fsid.rfind(b'/')
    dirpart = old_fsid[:d+1] if d >= 0 else b''
    new_fsid = dirpart + newbase.encode('utf-8') + b'.MP4'

    new_uid = make_box(b'\xa9uid', uid)
    new_fsid_box = make_box(b'fsid', new_fsid)

    new_uchildren = bytearray()
    for t, o, sz, hdr in uchildren:
        if t == b'\xa9uid':
            new_uchildren += new_uid
        elif t == b'fsid':
            new_uchildren += new_fsid_box
        else:
            new_uchildren += data[o:o+sz]
    new_udta = make_box(b'udta', bytes(new_uchildren))

    new_mchildren = bytearray()
    for t, o, sz, hdr in children:
        if t == b'udta':
            new_mchildren += new_udta
        else:
            new_mchildren += data[o:o+sz]
    new_moov = make_box(b'moov', bytes(new_mchildren))

    out = bytes(data[:mo]) + new_moov
    open(path, 'wb').write(out)
    print('patched', path, 'fsid=' + new_fsid.decode('utf-8'), 'uid=' + uid_hex)

if __name__ == '__main__':
    sys.exit(main())
