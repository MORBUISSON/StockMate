import sys, time, numpy as np, torch, torch.nn as nn, torch.nn.functional as F
S, dat, w, epochs, name, threads = sys.argv[1], sys.argv[2].split(','), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5], int(sys.argv[6])
torch.set_num_threads(threads); torch.manual_seed(1); t = time.time()
zs = [np.load(d) for d in dat]; X = np.concatenate([z['X'] for z in zs]); Y = np.concatenate([z['Y'] for z in zs]); z = zs[0]
def block(a, b): return [nn.Conv2d(a, b, 3, padding=1), nn.BatchNorm2d(b), nn.ReLU()]
net = nn.Sequential(*block(3, w), nn.MaxPool2d(2), *block(w, 2 * w), nn.MaxPool2d(2), *block(2 * w, 4 * w), nn.MaxPool2d(2), nn.Flatten(), nn.Dropout(.3), nn.Linear(64 * w, 64), nn.ReLU(), nn.Dropout(.2), nn.Linear(64, 13)).to(memory_format=torch.channels_last)
prep = lambda a: (torch.from_numpy(a).permute(0, 3, 1, 2).float() / 255 - .5).contiguous(memory_format=torch.channels_last)
def ev():
    net.eval(); o = {}
    with torch.no_grad():
        for k in ('li', 'cc'): o[k] = {str(n): float((net(prep(x)).argmax(1).numpy() == y).mean()) for n, x, y in zip(z[k + 'n'], z[k], z[k + 'y'])}
    net.train(); return o
B = 384; steps = epochs * (len(X) // B) + 1; opt = torch.optim.AdamW(net.parameters(), 3e-3, weight_decay=5e-4); sch = torch.optim.lr_scheduler.OneCycleLR(opt, 6e-3, total_steps=steps)
for e in range(epochs):
    order = np.random.default_rng(e).permutation(len(X)); tot = 0; hit = 0
    for i in range(0, len(X) - B + 1, B):
        b = order[i:i + B]; y = torch.from_numpy(Y[b]); q = net(prep(X[b])); loss = F.cross_entropy(q, y, label_smoothing=.03); opt.zero_grad(); loss.backward(); opt.step(); sch.step(); hit += (q.argmax(1) == y).sum().item()
    torch.save({"w": w, "sd": net.state_dict()}, f"{S}/train/{name}.pt"); r = ev(); print(f"{name} ep{e+1} train={hit/len(X):.4f} lichess-held={np.mean(list(r['li'].values())):.4f} chess.com={np.mean(list(r['cc'].values())):.4f} t={time.time()-t:.0f}s", flush=True)
for k in ('cc', 'li'): print(name, k, ' '.join(f"{n}={a:.3f}" for n, a in sorted(r[k].items(), key=lambda q: q[1])))
torch.save({'w': w, 'sd': net.state_dict()}, f"{S}/train/{name}.pt")
