import sys, os, time, numpy as np
from multiprocessing import Pool
import data
if __name__ == '__main__':
    S, N, out = sys.argv[1], int(sys.argv[2]), sys.argv[3]; B = S + '/lila/public/images/board'; F = S + '/allfree'; t = time.time()
    skip = {'letter', 'shapes', 'horsey', 'anarcandy'}; held = [d for d in sorted(os.listdir(S + '/pieces')) if d not in data.FREE and d not in skip and d not in ('chess7', 'companion')]; cc = sorted(os.listdir(S + '/pieces_chesscom'))
    sets = sorted(os.listdir(F)); sets += [s for s in ('p_freestaunton', 'p_freestaunton', 'p_metaltops', 'celtic', 'spatial', 'fantasy', 'g_fancy', 'merida', 'cburnett', 'companion') if s in sets]   # styles closest to what sites use
    seed = int(sys.argv[4]) if len(sys.argv) > 4 else 0
    with Pool(12) as pool:
        parts = pool.map(data.chunk, [(seed + i, N // 112, F, sets, B, True) for i in range(112)], chunksize=1)
        ev = {k: pool.map(data.chunk, [(9000 + i, 650, r, [s], B, False) for i, s in enumerate(ss)]) for k, r, ss in (('li', S + '/pieces', held), ('cc', S + '/pieces_chesscom', cc))}
    np.savez(out, X=np.concatenate([p[0] for p in parts]), Y=np.concatenate([p[1] for p in parts]), li=np.stack([e[0] for e in ev['li']]), liy=np.stack([e[1] for e in ev['li']]), lin=held, cc=np.stack([e[0] for e in ev['cc']]), ccy=np.stack([e[1] for e in ev['cc']]), ccn=cc)
    print('generated', N, 'in', round(time.time() - t), 's')
