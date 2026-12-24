"""Welds the vertices of finished .bytes models: corners that share place and normal and differ only a little in colour become one vertex
(their colours are averaged). Halves the size of dense, softly shaded figures.   python3 Tools/blender/weld.py model.bytes …"""
import sys, struct
import numpy as np


def weld(path, tol=46, nstep=0.02):
    b = open(path, 'rb').read()
    n = struct.unpack_from('<H', b, 6)[0]
    out, o, before, after = [b[:8]], 8, 0, 0
    for _ in range(n):
        s = o
        o += 1 + b[o] + 3 + 12
        out.append(b[s:o])
        vc, ic = struct.unpack_from('<II', b, o)
        o += 8
        v = np.frombuffer(b, np.dtype([('p', '<f4', 3), ('n', '<f4', 3), ('c', 'u1', 4)]), vc, o)
        o += 28 * vc
        wide = vc >= 65536
        idx = np.frombuffer(b, '<u4' if wide else '<u2', ic, o).astype(np.int64)
        o += ic * (4 if wide else 2)
        # group by place and normal; inside a group, by colour (a hard edge between two colours stays)
        key = np.concatenate([np.round(v['p'] * 1e5).astype(np.int64), np.round(v['n'] / nstep).astype(np.int64)], 1)
        _, g = np.unique(key, axis=0, return_inverse=True)
        g = g.ravel()
        order = np.argsort(g, kind='stable')
        new = np.empty(vc, np.int64)
        P, N, C = [], [], []
        i = 0
        gs = g[order]
        cuts = np.flatnonzero(np.diff(gs)) + 1
        cols = v['c'].astype(np.int32)
        for run in np.split(order, cuts):
            left = list(run)
            while left:
                c0 = cols[left[0]]
                same = [k for k in left if np.abs(cols[k] - c0).max() <= tol]
                left = [k for k in left if np.abs(cols[k] - c0).max() > tol] if len(same) < len(left) else []
                new[same] = i
                P.append(v['p'][same[0]])
                m = v['n'][same].mean(0)
                N.append(m / max(1e-6, np.linalg.norm(m)))
                C.append(np.round(cols[same].mean(0)))
                i += 1
        w = np.empty(i, v.dtype)
        w['p'], w['n'], w['c'] = np.array(P), np.array(N), np.array(C).astype(np.uint8)
        ni = new[idx].reshape(-1, 3)
        ni = ni[(ni[:, 0] != ni[:, 1]) & (ni[:, 1] != ni[:, 2]) & (ni[:, 0] != ni[:, 2])].ravel()
        out += [struct.pack('<II', i, len(ni)), w.tobytes(), ni.astype('<u4' if i >= 65536 else '<u2').tobytes()]
        before, after = before + vc, after + i
    out.append(b[o:])
    open(path, 'wb').write(b''.join(out))
    print('[weld] %s vertices %d → %d, %d → %d KB' % (path.split('/')[-1], before, after, len(b) // 1024, sum(len(x) for x in out) // 1024))


if __name__ == '__main__':
    for f in sys.argv[1:]:
        weld(f)
