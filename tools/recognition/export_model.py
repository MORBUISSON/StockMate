# python export_model.py <trained.pt> <pieces.bin>   Writes the network for SquareClassifier.cs, batch normalisation folded into the weights.
import sys, torch
sd = torch.load(sys.argv[1])['sd']; out = []
for conv, norm in ((0, 1), (4, 5), (8, 9)):
    scale = sd[f'{norm}.weight'] / torch.sqrt(sd[f'{norm}.running_var'] + 1e-5)
    out += [(sd[f'{conv}.weight'] * scale[:, None, None, None]).permute(2, 3, 1, 0), (sd[f'{conv}.bias'] - sd[f'{norm}.running_mean']) * scale + sd[f'{norm}.bias']]
first = sd['14.weight']; channels = first.shape[1] // 16
out += [first.view(64, channels, 4, 4).permute(2, 3, 1, 0), sd['14.bias'], sd['17.weight'].T, sd['17.bias']]
with open(sys.argv[2], 'wb') as f:
    for t in out: f.write(t.contiguous().numpy().astype('<f4').tobytes())
