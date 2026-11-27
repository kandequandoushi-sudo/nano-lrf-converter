import sys, struct, os

sys.stdout.reconfigure(encoding='utf-8', errors='replace')

def boxes(data, start=0, end=None):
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

def find(data, start, end, typ):
    for t, o, sz, hdr in boxes(data, start, end):
        if t == typ:
            return o, sz, hdr
    return None

def read_ids(path):
    d = open(path, 'rb').read()
    moov = find(d, 0, len(d), b'moov')
    if not moov:
        return None, None
    mo, msz, mh = moov
    udta = find(d, mo + mh, mo + msz, b'udta')
    if not udta:
        return None, None
    uo, usz, uh = udta
    uid = None
    fsid = None
    for t, o, sz, hdr in boxes(d, uo + uh, uo + usz):
        payload = d[o+hdr:o+sz]
        if t == b'\xa9uid':
            uid = payload[:4].hex()
        elif t == b'fsid':
            fsid = payload.decode('utf-8', 'replace')
    return uid, fsid

def main():
    if len(sys.argv) < 2:
        print('usage: check_output.py <file.LRF|file.MP4> [more files...]')
        return 2
    rows = []
    for p in sys.argv[1:]:
        uid, fsid = read_ids(p)
        print(os.path.basename(p))
        print('  uid :', uid)
        print('  fsid:', fsid)
        rows.append((p, uid, fsid))
    if len(rows) == 2:
        a, b = rows
        print()
        print('pair check:')
        print('  uid match :', a[1] == b[1])
        ba = os.path.splitext(os.path.basename(a[0]))[0]
        bb = os.path.splitext(os.path.basename(b[0]))[0]
        print('  base match:', ba == bb)
        print('  ext LRF/MP4:', a[0].lower().endswith('.lrf') and b[0].lower().endswith('.mp4') or
                                b[0].lower().endswith('.lrf') and a[0].lower().endswith('.mp4'))
    return 0

if __name__ == '__main__':
    sys.exit(main())
