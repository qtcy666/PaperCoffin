"""SEED-IV Fear-vs-rest stage-two P1 experiment."""
import os
for variable in ("OPENBLAS_NUM_THREADS", "OMP_NUM_THREADS", "MKL_NUM_THREADS"):
    os.environ[variable] = "1"

import argparse
from collections import Counter, defaultdict
from concurrent.futures import ProcessPoolExecutor
from contextlib import contextmanager
import csv
import hashlib
from importlib.metadata import version
import json
import msvcrt
from pathlib import Path
import platform
import sys
from tempfile import NamedTemporaryFile
from time import perf_counter
import traceback

import joblib
import numpy as np
from scipy.io import loadmat
from scipy.special import expit
from fear_model import BANDS, DEFAULT_ROOT, HERE
from .protocol import assign_blocks, data_inventory, sha, splits, trial_key


def fingerprint(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, ensure_ascii=False).encode()).hexdigest()


@contextmanager
def atomic(path, binary=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    with NamedTemporaryFile(mode="wb" if binary else "w", encoding=None if binary else "utf-8",
                            newline=None if binary else "", dir=path.parent, delete=False) as tmp:
        pending = Path(tmp.name)
        try:
            yield tmp
            tmp.close()
            pending.replace(path)
        finally:
            tmp.close()
            pending.unlink(missing_ok=True)


def write_json(path, value):
    with atomic(path) as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def write_csv(path, rows):
    with atomic(path) as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)


def checkpoint(path, signature, build):
    checksum = path.with_suffix(path.suffix + ".sha256")
    if path.exists() and checksum.exists():
        if read_json(checksum) != {"hash": sha(path), "signature": signature}:
            raise ValueError(f"Checkpoint integrity or signature mismatch: {path}")
        return joblib.load(path)
    payload = build()
    with atomic(path, binary=True) as stream:
        joblib.dump(payload, stream, compress=3)
    write_json(checksum, {"hash": sha(path), "signature": signature})
    return joblib.load(path)


def lock_config(args, out, files, rows, names, stimuli):
    docs = HERE.parents[1] / "Documentation"
    code = [HERE / "fear_model.py", *sorted(Path(__file__).parent.glob("*.py"))]
    config = dict(protocol=args.protocol, seed=args.seed, unit=args.unit, sfreq=200, windows=800,
                  bands=BANDS, channels=names, data_root=str(args.data_root), smoke=args.command == "smoke",
                  stimulus_sha256=fingerprint(stimuli), inventory_sha256=fingerprint(rows),
                  files={str(p.relative_to(args.data_root)): sha(p) for p in files},
                  code={p.name: sha(p) for p in code},
                  specs={p.name: sha(p) for p in sorted(docs.glob("PAPERCOFFIN_*.md"))},
                  python=platform.python_version(), platform=platform.platform(),
                  versions={p: version(p) for p in ("numpy", "scipy", "mne", "scikit-learn", "joblib", "torch")},
                  device="cpu", threads=1, bootstrap_seed=42)
    config = json.loads(json.dumps(config))
    target = out / "run_config.json"
    if target.exists():
        if read_json(target) != config:
            raise ValueError(f"Input or code changed; choose a new --output directory: {out}")
    else:
        write_json(target, config)
    return config


def freeze(out, config, rows, stimuli):
    partition = checkpoint(out / "stimulus_partition.joblib", fingerprint(config),
                           lambda: dict(zip(("placement", "objectives"), assign_blocks(stimuli))))
    placement = partition["placement"]
    folds = splits(rows, placement)
    keys = [trial_key(r) for r in rows]
    for stimulus in stimuli:
        stimulus["block"] = placement[stimulus["clip_group"]]
    write_json(out / "stimulus_groups.json", stimuli)
    write_csv(out / "trial_manifest.csv", [dict(row, trial_key=keys[i], block=placement[row["clip_group"]])
                                           for i, row in enumerate(rows)])
    write_json(out / "split_manifest.json", dict(protocol="P1", stimulus_sha256=config["stimulus_sha256"],
        **partition, blocks=[dict(size=sum(s["block"] == b for s in stimuli),
        counts=dict(Counter(f'{s["session"]}/{s["emotion"]}' for s in stimuli if s["block"] == b)))
        for b in range(3)], folds=[
            dict(subject=f["subject"], block=f["block"], train=[keys[i] for i in f["fit"]],
                 score=[keys[i] for i in f["test"]], inner=[
                    dict(train=[keys[i] for i in t], validation=[keys[i] for i in v])
                    for t, v in f["inner"]]) for f in folds]))
    print(f"Audit: 45 MAT, {len(rows)} trials, {len(placement)} stimulus groups; "
          f"45 outer submodels, 360 verified inner splits; {partition['objectives']}", flush=True)
    return folds


def feature_cache(out, config, rows, indices):
    from .models import features
    by_file = defaultdict(list)
    for i in sorted(indices):
        by_file[rows[i]["path"]].append(i)
    data = np.full((len(rows), 2, 62, 5), np.nan, dtype="float32")
    timings = []
    for index, (path, selected) in enumerate(by_file.items(), 1):
        relpath = str(Path(path).relative_to(config["data_root"]))
        keys = [rows[i]["key"] for i in selected]
        signature = fingerprint([fingerprint(config), relpath, keys])

        def build():
            start = perf_counter()
            source = loadmat(path, variable_names=keys)
            values = [features(source[key], config["unit"]) for key in keys]
            return dict(values=np.stack(values), keys=keys, seconds=perf_counter() - start)

        payload = checkpoint(out / "features" / f"{signature}.joblib", signature, build)
        values = payload["values"]
        assert payload["keys"] == keys and values.shape == (len(keys), 2, 62, 5)
        assert values.dtype == np.float32 and np.isfinite(values).all()
        data[selected] = values
        timings.append(dict(file=relpath, trials=len(keys), seconds=payload["seconds"]))
        print(f"Features {index}/{len(by_file)}: {relpath}", flush=True)
    write_json(out / "feature_timing.json", timings)
    return data


def train_fold(model, fold, x, rows, keys, config, out, smoke):
    from .models import fit, logits, select
    subject, block = fold["subject"], fold["block"]
    train_idx, test_idx = np.asarray(fold["fit"]), np.asarray(fold["test"])
    y = np.full(len(rows), -1)
    source = np.full((len(rows), 3), -1)
    y[train_idx] = [rows[i]["fear"] for i in train_idx]
    source[train_idx] = [[rows[i][k] for k in ("subject", "session", "emotion")] for i in train_idx]
    signature = fingerprint([fingerprint(config), model, fold, keys])
    path = out / "folds" / model / f"s{subject:02d}-v{block}.joblib"
    x = x[:, 1 if model == "A-P" else 0]
    candidates = (0.01, 0.1, 1.0, 10.0) if model in ("A", "A-P") else (25, 50, 100)

    def build():
        oof = {candidate: np.full(len(rows), np.nan) for candidate in candidates}
        inner_details = []
        for t, v in fold["inner"]:
            bundles, scores, _, seconds = fit(model, x[t], y[t], source[t], x[v], config["seed"], candidates)
            np.testing.assert_array_equal(bundles[candidates[0]]["center"],
                                          x[t].mean(axis=0, dtype=np.float64))
            for candidate, values in scores.items():
                assert np.isnan(oof[candidate][v]).all()
                oof[candidate][v] = values
            inner_details.append(dict(train_sha256=fingerprint([keys[i] for i in t]),
                                      validation_sha256=fingerprint([keys[i] for i in v]), seconds=seconds))
        assert all(np.array_equal(np.flatnonzero(np.isfinite(z)), train_idx) for z in oof.values())
        source_oof = {k: z[train_idx] for k, z in oof.items()}
        best, threshold, values = select(source_oof, y[train_idx], source[train_idx, 0])
        selection = dict(candidates=list(candidates), chosen=best, threshold=threshold,
                         edge=abs(threshold) == 4, metrics=values, inner=inner_details,
                         oof_keys=[keys[i] for i in train_idx], oof_logits=source_oof,
                         candidate_optima={k: select({k: z}, y[train_idx], source[train_idx, 0])
                                           for k, z in source_oof.items()})
        if smoke:
            t, v = fold["inner"][0]
            bundles, _, _, _ = fit(model, x[t], y[t], source[t], None, config["seed"], (best,))
            bundle = bundles[best]
            np.testing.assert_allclose(logits(bundle, x[v], single=True),
                                       logits(bundle, x[v][::-1], single=True)[::-1], atol=1e-6)
            np.testing.assert_allclose(logits(bundle, x[v], single=True),
                                       logits(bundle, x[v]), atol=2e-6)
            return dict(selection=selection, smoke=True)
        bundles, _, diagnostics, seconds = fit(model, x[train_idx], y[train_idx], source[train_idx],
                                                None, config["seed"], (best,))
        return dict(bundle=bundles[best], threshold=threshold, selection=selection,
                    fit_keys_sha256=fingerprint([keys[i] for i in train_idx]), signature=signature,
                    channels=config["channels"], sfreq=config["sfreq"], bands=config["bands"],
                    unit=config["unit"], feature="same-PSD log10 mean power" if model == "A-P" else "mean Gaussian DE",
                    diagnostics=diagnostics[best] if diagnostics else {}, refit_seconds=seconds)

    start = perf_counter()
    saved = checkpoint(path, signature, build)
    if smoke:
        return saved["selection"]
    target = x[test_idx]
    z = logits(saved["bundle"], target, single=True)
    np.testing.assert_array_equal(z, logits(joblib.load(path)["bundle"], target, single=True))
    assert np.isfinite(z).all()
    tau = saved["threshold"]
    predictions = [dict(model=model, subject=rows[i]["subject"], session=rows[i]["session"],
                        trial=rows[i]["trial"], clip_group=rows[i]["clip_group"],
                        submodel=f"s{subject:02d}-v{block}", block=block, logit=float(value),
                        score=float(expit(value)), threshold=tau, prediction=int(value >= tau))
                   for i, value in zip(test_idx, z)]
    stats = dict(subject=subject, block=block, model=model, seconds=perf_counter() - start,
                 refit_seconds=saved["refit_seconds"],
                 inner_seconds=sum(r["seconds"] for r in saved["selection"]["inner"]),
                 threshold=tau, grid_edge=saved["selection"]["edge"],
                 score_distribution=np.quantile(expit(z), [0, .25, .5, .75, 1]).tolist(),
                 reload_verified=True, **saved["diagnostics"])
    return predictions, stats


def run_models(models, folds, x, rows, out, config, smoke):
    keys = [trial_key(r) for r in rows]
    for model in models:
        if model in ("M0", "C-T0"):
            continue
        collected, details = [], []
        for fold in folds:
            result = train_fold(model, fold, x, rows, keys, config, out, smoke)
            if smoke:
                return result
            predictions, stat = result
            collected.extend(predictions)
            details.append(stat)
            print(f'{model} {stat["subject"]:02d}/15 V{stat["block"]}: {stat["seconds"]:.2f}s', flush=True)
        write_json(out / "models" / f"{model}.json", collected)
        write_json(out / "models" / f"{model}_timing.json", details)
    if "M0" in models:
        write_json(out / "models" / "M0.json", [
            dict(model="M0", subject=r["subject"], session=r["session"], trial=r["trial"],
                 clip_group=r["clip_group"], submodel=f's{fold["subject"]:02d}-v{fold["block"]}',
                 block=fold["block"], logit=None, score=None, threshold=None, prediction=0)
            for fold in folds for i in fold["test"] for r in [rows[i]]])
    if "C-T0" in models:
        main = read_json(out / "models" / "C11.json")
        write_json(out / "models" / "C-T0.json", [
            dict(r, model="C-T0", threshold=0., prediction=int(r["logit"] >= 0)) for r in main])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["audit", "features", "smoke", "loso", "report"])
    parser.add_argument("--data-root", type=Path, default=DEFAULT_ROOT)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--unit", choices=["uV", "V"], default="uV")
    parser.add_argument("--seed", type=int, default=42)
    parser.add_argument("--protocol", choices=["P1"], default="P1")
    parser.add_argument("--model", default="all")
    parser.add_argument("--workers", type=int, default=1)
    args = parser.parse_args()
    if args.workers < 1:
        parser.error("--workers must be positive")
    args.data_root = args.data_root.resolve()
    run_id = f'P1-seed{args.seed}' + ("-SMOKE" if args.command == "smoke" else "")
    out = (args.output or HERE / "outputs_stage2" / run_id).resolve()
    if (out == args.data_root or out.is_relative_to(args.data_root) or out == HERE
            or HERE.is_relative_to(out) or out.is_relative_to(HERE / "outputs")):
        parser.error("--output must be separate from the data and historical outputs")
    out.mkdir(parents=True, exist_ok=True)
    lock = (out / ".run.lock").open("a+b")
    try:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
    except OSError:
        lock.close()
        parser.error(f"Another process owns {out}")
    try:
        rows, names, stimuli = data_inventory(args.data_root)
        files = [args.data_root / name for name in ("ReadMe.txt", "channel_62_pos.locs", "SEED-IV_stimulation.xlsx")]
        files.extend(sorted({Path(row["path"]) for row in rows}))
        config = lock_config(args, out, files, rows, names, stimuli)
        folds = freeze(out, config, rows, stimuli)
        if args.command == "audit":
            return
        from .models import MODELS, numeric_smoke, torch
        torch.set_num_threads(1)
        torch.use_deterministic_algorithms(True)
        model = "C11" if args.model == "C-DG" else args.model
        if model not in (*MODELS, "all"):
            parser.error(f"Unknown model {model}")
        models = MODELS if model == "all" else (("C11", "C-T0") if model == "C-T0" else (model,))
        if args.command == "report":
            from .report import report
            report(out, config, rows, models)
            return
        if args.command == "smoke":
            numeric_smoke()
            fold = folds[0]
            selected = ("C11",) if model == "all" else models
            if any(m in ("M0", "C-T0") for m in selected):
                parser.error("Smoke requires a fit-capable model")
            x = feature_cache(out, config, rows, set(fold["fit"]))
            start = perf_counter()
            evidence = run_models(selected, [fold], x, rows, out, config, True)
            write_json(out / "smoke.json", dict(status="passed", scope="source-only, no outer scores",
                       model=selected[0], subject=fold["subject"], block=fold["block"],
                       seconds=perf_counter() - start, inner=evidence["inner"]))
            return
        x = (None if args.command == "loso" and model == "M0"
             else feature_cache(out, config, rows, set(range(len(rows)))))
        if args.command == "loso":
            if args.workers > 1 and len(models) > 2:
                from .models import model_worker
                parallel = [m for m in models if m not in ("M0", "C-T0")]
                with ProcessPoolExecutor(max_workers=args.workers) as pool:
                    jobs = [pool.submit(model_worker, m, folds, x, rows, out, config) for m in parallel]
                    for job in jobs:
                        job.result()
                run_models(("M0", "C-T0"), folds, x, rows, out, config, False)
            else:
                run_models(models, folds, x, rows, out, config, False)
            write_json(out / "execution.json", dict(model=model, workers=args.workers,
                       argv=[sys.executable, "-m", "stage2", *sys.argv[1:]]))
            from .report import report
            report(out, config, rows, models)
    except Exception:
        with (out / "failures.log").open("a", encoding="utf-8") as log:
            log.write(traceback.format_exc() + "\n")
        raise
    finally:
        lock.close()


if __name__ == "__main__":
    main()
