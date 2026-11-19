"""Fixed numerical specification and inner-OOF model selection."""
import math
from time import perf_counter
import numpy as np
from scipy.signal import butter, sosfiltfilt, periodogram
from sklearn.linear_model import LogisticRegression
import torch
from torch import nn
from torch.nn import functional as F
from fear_model import BANDS

MODELS = ("M0", "A", "A-P", "B", "C11", "C10", "C01", "C00", "C-U", "C-W3",
          "C-F", "C-T0", "C-delta", "C-theta", "C-alpha", "C-beta", "C-gamma")
SINGLE_BANDS = dict(zip(MODELS[-5:], range(5)))
METRICS = ("accuracy", "recall", "precision", "balanced_accuracy", "f1")
GRID = np.arange(-80, 81) / 20
SOS = butter(4, [1, 45], btype="bandpass", fs=200, output="sos")
FREQUENCIES = np.fft.rfftfreq(800, 1 / 200)
BAND_MASK = np.array([(FREQUENCIES >= lo) & (FREQUENCIES < hi)
                      for lo, hi in BANDS]).T.astype(np.float64) * 0.25


def features(signal, unit):
    data = np.asarray(signal, dtype=np.float64)
    if (data.ndim != 2 or data.shape[0] != 62 or data.shape[1] < 800
            or not np.isfinite(data).all() or (np.ptp(data, axis=1) == 0).any()):
        raise ValueError("Invalid signal: expected 62 finite nonflat channels and >=800 samples")
    filtered = sosfiltfilt(SOS, data * {"uV": 1e-6, "V": 1}[unit], axis=-1)
    windows = filtered[:, :data.shape[-1] // 800 * 800].reshape(62, -1, 800)
    _, psd = periodogram(windows, fs=200, window="hamming", detrend="constant", axis=-1)
    power = psd @ BAND_MASK
    de = (0.5 * np.log(2 * np.pi * np.e * np.maximum(power, 1e-30))).mean(axis=1)
    ap = np.log10(np.maximum(power.mean(axis=1), 1e-30))
    result = np.stack([de, ap]).astype(np.float32)
    if not np.isfinite(result).all():
        raise ValueError("Nonfinite spectral features")
    return result


class Encoder(nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model
        self.dropout = nn.Dropout(0.2)
        if model == "B":
            self.hidden = nn.Linear(310, 32)
            self.out = nn.Linear(32, 1)
        else:
            self.shared = nn.Linear(62, 8)
            self.hidden = nn.Linear(40, 16)
            self.out = nn.Linear(16, 1)
            self.gates = nn.Parameter(torch.zeros(5), requires_grad=model not in
                                      {"C00", "C01", *SINGLE_BANDS})
            mask = torch.ones(5)
            if model in SINGLE_BANDS:
                mask.zero_()
                mask[SINGLE_BANDS[model]] = 1
            self.register_buffer("mask", mask)
        for module in self.modules():
            if isinstance(module, nn.Linear):
                nn.init.xavier_uniform_(module.weight)
                nn.init.zeros_(module.bias)

    def alpha(self):
        return 0.5 + 2.5 * self.gates.softmax(dim=0)

    def forward(self, x):
        if self.model == "B":
            h = self.hidden(x.flatten(1)).relu()
        else:
            u = self.shared(x.transpose(1, 2)).relu()
            h = self.hidden((u * (self.alpha() * self.mask)[None, :, None]).flatten(1)).tanh()
        return self.out(self.dropout(h)).squeeze(-1), h


def centroid_inputs(source):
    _, per_subject, counts = np.unique(source, axis=0, return_inverse=True, return_counts=True)
    group_ids = np.unique(source, axis=0)[:, 1:]
    _, strata, n_subjects = np.unique(group_ids, axis=0, return_inverse=True, return_counts=True)
    eligible = n_subjects >= 2
    if not eligible.any():
        raise ValueError("No alignment stratum has two source subjects")
    return tuple(torch.as_tensor(a) for a in (per_subject, counts.astype("float32"), strata,
                 n_subjects.astype("float32"),
                 (eligible[strata] / n_subjects[strata] / eligible.sum()).astype("float32")))


def alignment(h, groups):
    per_subject, counts, strata, n_subjects, weights = groups
    means = h.new_zeros((len(counts), h.shape[1])).index_add(0, per_subject, h) / counts[:, None]
    centers = h.new_zeros((len(n_subjects), h.shape[1])).index_add(0, strata, means)
    centers /= n_subjects[:, None]
    return ((means - centers[strata]).square().mean(dim=1) * weights).sum()


def weighted_loss(z, y, weights, focal=False):
    bce = F.binary_cross_entropy_with_logits(z, y, reduction="none")
    factor = (-torch.expm1(-bce)).square() if focal else 1
    return (weights * bce * factor).sum() / weights.sum()


def scaled(x, center, scale):
    return ((x - center) / scale).astype(np.float32)


def logits(bundle, x, single=False):
    kind = bundle["model"]
    x = scaled(x, bundle["center"], bundle["scale"])
    if kind in ("A", "A-P"):
        return x.reshape(len(x), -1).astype(np.float64) @ bundle["weight"] + bundle["bias"]
    net = Encoder(kind)
    net.load_state_dict({key: torch.from_numpy(value) for key, value in bundle["state"].items()})
    net.eval()
    with torch.inference_mode():
        tensor = torch.from_numpy(x)
        if single:
            return np.array([net(row[None])[0].item() for row in tensor])
        return net(tensor)[0].numpy()


def fit(model, x, y, source, eval_x, seed, candidates):
    start = perf_counter()
    center = x.mean(axis=0, dtype=np.float64)
    scale = np.maximum(x.std(axis=0, dtype=np.float64), 1e-6)
    train = scaled(x, center, scale)
    fear_weight = {"C-U": 1, "C-W3": 3}.get(model, 2)
    weights = np.where(y, fear_weight, 1)
    bundles, scores, diagnostics = {}, {}, {}
    common = dict(model=model, center=center, scale=scale)
    if model in ("A", "A-P"):
        for c in candidates:
            lr = LogisticRegression(C=c, solver="lbfgs", max_iter=3000, tol=1e-9)
            lr.fit(train.reshape(len(train), -1).astype(np.float64), y, sample_weight=weights)
            if lr.n_iter_[0] >= 3000:
                raise RuntimeError("Logistic regression did not converge")
            bundles[c] = dict(common, weight=lr.coef_[0], bias=float(lr.intercept_[0]))
            if eval_x is not None:
                scores[c] = logits(bundles[c], eval_x)
    else:
        torch.manual_seed(seed)
        net = Encoder(model)
        decay = [p for p in net.parameters() if p.requires_grad and p.ndim == 2]
        no_decay = [p for p in net.parameters() if p.requires_grad and p.ndim != 2]
        optimizer = torch.optim.AdamW([dict(params=decay, weight_decay=1e-3),
                                       dict(params=no_decay, weight_decay=0)], lr=0.003)
        groups = centroid_inputs(source) if model not in {"B", "C10", "C00"} else None
        tx, ty, tw = [torch.as_tensor(a, dtype=torch.float32) for a in (train, y, weights)]
        for j in range(max(candidates)):
            rate = 1e-4 + (3e-3 - 1e-4) * (1 + math.cos(math.pi * j / 99)) / 2
            for group in optimizer.param_groups:
                group["lr"] = rate
            optimizer.zero_grad(set_to_none=True)
            z, h = net(tx)
            bce = weighted_loss(z, ty, tw, focal=model == "C-F")
            src = alignment(h, groups) if groups is not None else h.new_zeros(())
            reg = ((net.alpha() - 1).square().mean()
                   if model != "B" and net.gates.requires_grad else h.new_zeros(()))
            (bce + 0.10 * src + 0.01 * reg).backward()
            nn.utils.clip_grad_norm_(net.parameters(), 5, error_if_nonfinite=True)
            optimizer.step()
            step = j + 1
            if step in candidates:
                bundles[step] = dict(common, state={k: v.detach().numpy().copy()
                                                   for k, v in net.state_dict().items()})
                net.eval()
                with torch.inference_mode():
                    clean = net(tx)[1]
                    diagnostics[step] = dict(classification_loss=bce.item(), source_loss=src.item(),
                                             band_regularizer=reg.item(),
                                             embedding_variance=clean.var(dim=0, unbiased=False).mean().item(),
                                             band_weights=None if model == "B" else net.alpha().tolist())
                    if eval_x is not None:
                        scores[step] = net(torch.from_numpy(scaled(eval_x, center, scale)))[0].numpy()
                net.train()
    return bundles, scores, diagnostics, perf_counter() - start


def divide(a, b):
    return np.divide(a, b, out=np.zeros(np.broadcast_shapes(np.shape(a), np.shape(b))),
                     where=np.asarray(b) != 0)


def metrics(tp, fp, tn, fn):
    recall = divide(tp, tp + fn)
    return np.array([divide(tp + tn, tp + fp + tn + fn), recall, divide(tp, tp + fp),
                     (recall + divide(tn, tn + fp)) / 2, divide(2 * tp, 2 * tp + fp + fn)])


def confusion(y, prediction):
    tp = (prediction & y).sum(axis=0)
    fp = (prediction & ~y).sum(axis=0)
    return tp, fp, (~y).sum(axis=0) - fp, y.sum(axis=0) - tp


def select(oof, y, subjects):
    if not all(np.isfinite(z).all() for z in oof.values()):
        raise ValueError("Nonfinite OOF logits")
    evidence = []
    for candidate, z in oof.items():
        stats = []
        for subject in np.unique(subjects):
            mask = subjects == subject
            stats.append(metrics(*confusion(y[mask, None].astype(bool), z[mask, None] >= GRID)))
        macro = np.mean(stats, axis=0)
        for j, tau in enumerate(GRID):
            values = macro[:, j]
            rank = (*np.round([values.min(), values[3], values[4]], 12),
                    -abs(tau), -tau, -candidate)
            evidence.append((rank, candidate, float(tau), dict(zip(METRICS, values.tolist()))))
    _, candidate, tau, values = max(evidence, key=lambda row: row[0])
    return candidate, tau, values


def numeric_smoke():
    data = np.tile(20 * np.sin(2 * np.pi * 10 * np.arange(2000) / 200), (62, 1))
    x = features(data, "uV")
    assert np.all(x.argmax(axis=-1) == 2)
    np.testing.assert_allclose(x, features(data * 1e-6, "V"))
    net = Encoder("C11")
    assert sum(p.numel() for p in net.parameters() if p.requires_grad) == 1182
    assert sum(p.numel() for p in Encoder("B").parameters()) == 9985
    assert net(torch.zeros(2, 62, 5))[1].shape == (2, 16)
    torch.testing.assert_close(net.alpha(), torch.ones(5))
    groups = centroid_inputs(np.array([[1, 1, 0], [1, 1, 0], [2, 1, 0]]))
    assert alignment(torch.ones(3, 16), groups).item() == 0
    h = torch.tensor([[0.0], [2.0], [5.0]], requires_grad=True).expand(-1, 16)
    torch.testing.assert_close(alignment(h, groups), torch.tensor(4.0))
    alignment(h, groups).backward()
    z, y, w = torch.tensor([0., math.log(3)]), torch.tensor([0., 1.]), torch.tensor([1., 2.])
    np.testing.assert_allclose(weighted_loss(z, y, w), (math.log(2) + 2 * math.log(4 / 3)) / 3)
    assert metrics(0, 0, 3, 1)[2] == 0 and (np.array([0.0]) >= 0.0)[0]
    assert select({1: np.array([-0.1, 0.1])}, np.array([0, 1]), np.ones(2))[1] == 0


def model_worker(model, folds, x, rows, out, config):
    from .__main__ import run_models
    torch.set_num_threads(1)
    torch.use_deterministic_algorithms(True)
    run_models((model,), folds, x, rows, out, config, False)
