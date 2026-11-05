"""SEED-IV trial-level baseline; MNE signal processing + logistic regression."""
from pathlib import Path
import argparse
import csv
import json
import re

import joblib
import mne
import numpy as np
from scipy.io import loadmat, whosmat
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import (balanced_accuracy_score, classification_report,
                             confusion_matrix, roc_auc_score)
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler

DEFAULT_ROOT = Path(r"D:\zzx_university\CST-AI\SJTU eeg seed4\SEED_IV")
HERE = Path(__file__).resolve().parent
BANDS = [(1, 4), (4, 8), (8, 14), (14, 31), (31, 45)]
SFREQ = 200.0


def read_labels(root):
    """Use this dataset's own session labels, never alphabetical MAT-key order."""
    text = (root / "ReadMe.txt").read_text(encoding="utf-8-sig")
    labels = {}
    for session in (1, 2, 3):
        match = re.search(rf"session{session}_label\s*=\s*\[([^\]]+)\]", text)
        if not match:
            raise ValueError(f"Missing session {session} labels in ReadMe.txt")
        values = [int(x) for x in re.findall(r"\d+", match[1])]
        if len(values) != 24 or any(values.count(i) != 6 for i in range(4)):
            raise ValueError(f"Invalid session {session} labels: {values}")
        labels[session] = values
    return labels


def channel_names(root):
    names = [line.split()[-1] for line in
             (root / "channel_62_pos.locs").read_text().splitlines() if line.strip()]
    if len(names) != 62 or len(set(names)) != 62:
        raise ValueError("Expected 62 unique channels in dataset order")
    return names


def inventory(root):
    labels = read_labels(root)
    rows = []
    for session in (1, 2, 3):
        paths = sorted((root / "eeg_raw_data" / str(session)).glob("*.mat"),
                       key=lambda p: int(p.stem.split("_")[0]))
        subjects = [int(p.stem.split("_")[0]) for p in paths]
        if sorted(subjects) != list(range(1, 16)):
            raise ValueError(f"Session {session}: expected subjects 1..15, got {subjects}")
        for path, subject in zip(paths, subjects):
            trials = {}
            for key, shape, _ in whosmat(path):
                match = re.fullmatch(r".+_eeg(\d+)", key)
                if match:
                    trial = int(match[1])
                    if trial in trials:
                        raise ValueError(f"Duplicate trial {path}: {trial}")
                    if len(shape) != 2 or shape[0] != 62 or shape[1] < 800:
                        raise ValueError(f"Unexpected EEG shape {path}: {key} {shape}")
                    trials[trial] = (key, shape)
            if sorted(trials) != list(range(1, 25)):
                raise ValueError(f"Expected trials 1..24 in {path}")
            for trial in range(1, 25):
                key, shape = trials[trial]
                emotion = labels[session][trial - 1]
                rows.append(dict(path=str(path), session=session, subject=subject,
                                 trial=trial, key=key, samples=shape[1],
                                 emotion=emotion, fear=int(emotion == 2)))
    return rows


def make_raw(data, names, unit="uV"):
    data = np.asarray(data, dtype=np.float64)
    if data.ndim != 2 or data.shape[0] != len(names) or data.shape[1] < 800:
        raise ValueError("Expected channels x samples, at least 4 seconds at 200 Hz")
    if not np.isfinite(data).all() or np.any(np.std(data, axis=1) == 0):
        raise ValueError("Nonfinite data or flat channel; inspect recording before training")
    if unit not in ("uV", "V"):
        raise ValueError("Unit must be uV or V")
    return mne.io.RawArray(data * (1e-6 if unit == "uV" else 1.0),
                           mne.create_info(names, SFREQ, "eeg"), verbose=False)


def extract_features(data, names, unit="uV"):
    raw = make_raw(data, names, unit)
    # Process each trial independently: no filter state crosses trial boundaries.
    raw.filter(1, 45, method="iir", iir_params=dict(order=4, ftype="butter"),
               verbose=False)
    # Non-overlapping 4-second Welch segments are averaged within this trial.
    psd, freqs = raw.compute_psd(method="welch", fmin=1, fmax=45,
                                 n_fft=800, n_per_seg=800, n_overlap=0,
                                 verbose=False).get_data(return_freqs=True)
    df = freqs[1] - freqs[0]
    powers = [psd[:, (freqs >= lo) & (freqs < hi)].sum(axis=1) * df
              for lo, hi in BANDS]
    return np.log10(np.maximum(np.stack(powers, axis=1), 1e-30)).ravel()


def predict_trial(bundle, data, names, unit="uV"):
    """Offline inference for one complete trial, not a validated realtime API."""
    if list(names) != bundle["channels"]:
        raise ValueError("Channel names/order must match the trained model exactly")
    feature = extract_features(data, names, unit).reshape(1, -1)
    model = bundle["pipeline"]
    score = float(model.predict_proba(feature)[0, list(model.classes_).index(1)])
    return {"fear": score >= 0.5, "fear_score": score,
            "note": "Uncalibrated classifier score, not fear intensity"}


def save_manifest(rows, out):
    with (out / "manifest.csv").open("w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def preview(rows, names, out, unit, show=False):
    import matplotlib
    if not show:
        matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    row = rows[0]
    data = loadmat(row["path"], variable_names=[row["key"]])[row["key"]]
    raw = make_raw(data[:, :2000], names, unit)
    mne.viz.set_browser_backend("matplotlib")
    figure = raw.plot(duration=10, n_channels=8, show=True, block=False,
                      scalings=dict(eeg=50e-6))
    figure.canvas.draw()
    figure.savefig(out / "mne_preview.png", dpi=130)
    if show:
        plt.show(block=True)
    else:
        plt.close(figure)


def train(rows, names, out, unit):
    features = []
    paths = list(dict.fromkeys(r["path"] for r in rows))
    for index, path in enumerate(paths, 1):
        selected = [r for r in rows if r["path"] == path]
        data = loadmat(path, variable_names=[r["key"] for r in selected])
        for row in selected:
            features.append(extract_features(data[row["key"]], names, unit))
        print(f"Features {index}/{len(paths)}: {Path(path).name}", flush=True)
    X = np.asarray(features)
    y = np.array([r["fear"] for r in rows])
    subjects = np.array([r["subject"] for r in rows])
    # Fixed untouched subject holdout; all sessions/trials of a person stay together.
    test = np.isin(subjects, [13, 14, 15])
    model = make_pipeline(StandardScaler(), LogisticRegression(
        class_weight="balanced", C=1.0, max_iter=3000, random_state=42))
    model.fit(X[~test], y[~test])
    pred = model.predict(X[test])
    score = model.predict_proba(X[test])[:, 1]
    report = dict(
        model="trial-level log-bandpower + balanced logistic regression",
        train_subjects=list(range(1, 13)), test_subjects=[13, 14, 15],
        train_trials=int((~test).sum()), test_trials=int(test.sum()),
        total_fear_trials=int(y.sum()), total_nonfear_trials=int((y == 0).sum()),
        balanced_accuracy=balanced_accuracy_score(y[test], pred),
        roc_auc=roc_auc_score(y[test], score),
        confusion_matrix=confusion_matrix(y[test], pred, labels=[0, 1]).tolist(),
        classification_report=classification_report(
            y[test], pred, labels=[0, 1], target_names=["nonfear", "fear"],
            output_dict=True, zero_division=0),
        caveat="Single subject holdout; trial-level, not live headband validation. "
               "Score is uncalibrated and is not fear intensity.",
        raw_unit_assumption=unit, sfreq=SFREQ,
    )
    (out / "metrics.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    bundle = dict(pipeline=model, channels=names, sfreq=SFREQ, bands=BANDS,
                  unit=unit, feature_version="trial-logpower-v1", report=report)
    joblib.dump(bundle, out / "fear_model.joblib")
    np.savez_compressed(out / "features.npz", X=X, y=y, subjects=subjects)
    # A saved model must survive loading and produce the same predictions.
    reloaded = joblib.load(out / "fear_model.joblib")
    np.testing.assert_allclose(reloaded["pipeline"].predict_proba(X[test]),
                               model.predict_proba(X[test]))
    print(json.dumps(report, indent=2), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["inspect", "preview", "train"])
    parser.add_argument("--data-root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--output", type=Path, default=HERE / "outputs")
    parser.add_argument("--unit", choices=["uV", "V"], default="uV")
    parser.add_argument("--show", action="store_true", help="Open interactive MNE browser")
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    names = channel_names(args.data_root)
    rows = inventory(args.data_root)
    save_manifest(rows, args.output)
    print(f"Verified {len(rows)} trials, fear={sum(r['fear'] for r in rows)}", flush=True)
    if args.command == "preview":
        preview(rows, names, args.output, args.unit, args.show)
    elif args.command == "train":
        train(rows, names, args.output, args.unit)


if __name__ == "__main__":
    main()
