"""Score complete frozen predictions and generate the P1 report."""
from collections import Counter
import sys
import numpy as np
from sklearn.metrics import average_precision_score, precision_recall_curve, roc_auc_score
from .models import METRICS, confusion, metrics


def summarize(matrix, bootstrap):
    intervals = np.percentile(matrix[bootstrap].mean(axis=1), [2.5, 97.5], axis=0)
    return {m: dict(mean=float(matrix[:, j].mean()), sd=float(matrix[:, j].std(ddof=1)),
                    ci95=intervals[:, j].tolist()) for j, m in enumerate(METRICS)}


def score_rows(predictions):
    y = np.array([r["truth"] for r in predictions], dtype=bool)
    p = np.array([r["prediction"] for r in predictions], dtype=bool)
    tp, fp, tn, fn = map(int, confusion(y, p))
    values = dict(tp=tp, fp=fp, tn=tn, fn=fn, **dict(zip(METRICS, metrics(tp, fp, tn, fn).tolist())))
    for emotion, name in ((0, "neutral"), (1, "sad"), (3, "happy")):
        mask = np.array([r["emotion"] == emotion for r in predictions])
        total, errors = int(mask.sum()), int((p & mask).sum())
        values.update({f"{name}_n": total, f"{name}_fp": errors,
                       f"{name}_fpr": errors / total if total else None})
    values["roc_auc"] = values["ap"] = None
    if y.any() and not y.all() and predictions[0]["score"] is not None:
        score = [r["score"] for r in predictions]
        values["roc_auc"] = float(roc_auc_score(y, score))
        values["ap"] = float(average_precision_score(y, score))
    return values


def report(out, config, rows, models):
    io = sys.modules["__main__"]
    if config["smoke"]:
        raise ValueError("Smoke data cannot be scored")
    key = lambda row: tuple(row[k] for k in ("subject", "session", "trial"))
    truth = {key(r): r for r in rows}
    partition = io.read_json(out / "split_manifest.json")
    all_predictions, by_subject, slices, comparisons = [], [], [], []
    matrices, summary, curves = {}, {}, {}
    bootstrap = np.random.default_rng(42).integers(0, 15, size=(10000, 15))
    for model in models:
        predictions = io.read_json(out / "models" / f"{model}.json")
        if (Counter(key(r) for r in predictions) != Counter(truth.keys())
                or Counter(r["subject"] for r in predictions) != dict.fromkeys(range(1, 16), 72)):
            raise ValueError(f"{model}: expected 1,080 unique rows and 72 per subject")
        for r in predictions:
            source = truth[key(r)]
            group = source["clip_group"]
            block = partition["placement"][group]
            assert r["model"] == model and r["clip_group"] == group and r["block"] == block
            assert r["submodel"] == f's{r["subject"]:02d}-v{block}'
            r.update(truth=source["fear"], emotion=source["emotion"])
        all_predictions.extend(predictions)
        subject_rows = []
        for subject in range(1, 16):
            selected = [r for r in predictions if r["subject"] == subject]
            subject_rows.append(dict(model=model, subject=subject, **score_rows(selected)))
            for axis in ("session", "block"):
                for value in sorted({r[axis] for r in selected}):
                    slices.append(dict(model=model, subject=subject, axis=axis, value=value,
                                       **score_rows([r for r in selected if r[axis] == value])))
        by_subject.extend(subject_rows)
        matrix = np.array([[r[m] for m in METRICS] for r in subject_rows])
        matrices[model] = matrix
        pooled = score_rows(predictions)
        macro = summarize(matrix, bootstrap)
        summary[model] = dict(
            macro=macro, pooled=pooled,
            confusion_matrix=[[pooled["tn"], pooled["fp"]], [pooled["fn"], pooled["tp"]]],
            macro_auc=None if model == "M0" else float(np.mean([r["roc_auc"] for r in subject_rows])),
            macro_ap=None if model == "M0" else float(np.mean([r["ap"] for r in subject_rows])),
            meets_all_0_70=all(v["mean"] >= .70 for v in macro.values()))
        if model != "M0":
            precision, recall, thresholds = precision_recall_curve(
                [r["truth"] for r in predictions], [r["score"] for r in predictions])
            curves[model] = dict(precision=precision.tolist(), recall=recall.tolist(),
                                 score_thresholds=thresholds.tolist())
        timing = out / "models" / f"{model}_timing.json"
        if timing.exists():
            records = io.read_json(timing)
            summary[model]["fit_seconds"] = sum(r["inner_seconds"] + r["refit_seconds"] for r in records)
            summary[model]["grid_edge_count"] = sum(r["grid_edge"] for r in records)
    effects = {"C11−A": {"C11": 1, "A": -1}, "C11−C00": {"C11": 1, "C00": -1},
               "C11−C10": {"C11": 1, "C10": -1}, "C11−C01": {"C11": 1, "C01": -1},
               "interaction": {"C11": 1, "C10": -1, "C01": -1, "C00": 1}}
    for model in models:
        if model in ("C-U", "C-W3", "C-F", "C-T0", "C-delta", "C-theta", "C-alpha", "C-beta", "C-gamma"):
            effects[f"C11−{model}"] = {"C11": 1, model: -1}
    paired = {}
    for effect, terms in effects.items():
        if terms.keys() <= matrices.keys():
            delta = sum(sign * matrices[m] for m, sign in terms.items())
            paired[effect] = summarize(delta, bootstrap)
            for i, line in enumerate(delta, 1):
                comparisons.append(dict(effect=effect, subject=i, **dict(zip(METRICS, line.tolist()))))
    io.write_csv(out / "predictions.csv", all_predictions)
    io.write_csv(out / "metrics_by_subject.csv", by_subject)
    io.write_csv(out / "metrics_by_subject_slice.csv", slices)
    if comparisons:
        io.write_csv(out / "paired_by_subject.csv", comparisons)
    io.write_json(out / "precision_recall_curves.json", curves)
    io.write_json(out / "metrics_summary.json", dict(protocol="P1", n_subjects=15, n_trials=1080,
                  models=summary, paired=paired, bootstrap=dict(n=10000, seed=42)))
    write_markdown(out, config, summary, paired, models, partition, io)


def write_markdown(out, config, summary, paired, models, partition, io):
    lines = [
        "# PaperCoffin 第二阶段 SEED-IV P1", "",
        "以下指标和耗时均为实测。每方案 15 名被试、1,080 条唯一外层预测。",
        f"模型范围 {'完整预注册矩阵' if len(models) == 17 else '、'.join(models)}。",
        f"块试次数 {', '.join(str(b['size']) for b in partition['blocks'])}，"
        f"刺激组数 {len(partition['placement'])}，覆盖 {partition['objectives']['covered_cells']} 个块×场次×原情绪单元。",
        f"CPU 单线程，Python {config['python']}，{', '.join(f'{k} {v}' for k, v in config['versions'].items())}。",
        "", "| 模型 | Accuracy | Fear Recall | Fear Precision | BA | Fear F1 | Macro AP | 拟合秒数 |",
        "|---|---:|---:|---:|---:|---:|---:|---:|"]
    for model in models:
        stats = summary[model]
        cells = []
        for metric in METRICS:
            row = stats["macro"][metric]
            lo, hi = row["ci95"]
            cells.append(f'{row["mean"]:.3f} [{lo:.3f}, {hi:.3f}]')
        ap = "N/A" if stats["macro_ap"] is None else f'{stats["macro_ap"]:.3f}'
        lines.append(f'| {model} | ' + " | ".join(cells) + f' | {ap} | {stats.get("fit_seconds", 0):.1f} |')
    if "C11" in summary:
        missed = [f'{m} {v["mean"]:.3f}' for m, v in summary["C11"]["macro"].items()
                  if v["mean"] < .70]
        lines.extend(["", ("C11 未达到五项均 ≥0.70 的联合目标。未达项为 " + "、".join(missed) + "。"
                           if missed else "C11 达到五项均 ≥0.70 的预设点估计目标。")])
    lines.extend(["", "| 模型 | 池化矩阵 TN/FP/FN/TP | 池化 AP | 中性误报率 | 悲伤误报率 | 快乐误报率 |",
                  "|---|---:|---:|---:|---:|---:|"])
    for model, stats in summary.items():
        p = stats["pooled"]
        ap = "N/A" if p["ap"] is None else f'{p["ap"]:.3f}'
        lines.append(f'| {model} | {p["tn"]}/{p["fp"]}/{p["fn"]}/{p["tp"]} | {ap} | '
                     f'{p["neutral_fpr"]:.3f} | {p["sad_fpr"]:.3f} | {p["happy_fpr"]:.3f} |')
    if paired:
        lines.extend(["", "| 配对差 | BA [95% 区间] | Fear F1 [95% 区间] |", "|---|---:|---:|"])
        for label, values in paired.items():
            cells = [f'{values[m]["mean"]:+.3f} [{values[m]["ci95"][0]:+.3f}, {values[m]["ci95"][1]:+.3f}]'
                     for m in ("balanced_accuracy", "f1")]
            lines.append(f"| {label} | " + " | ".join(cells) + " |")
    timing = out / "feature_timing.json"
    if timing.exists():
        lines.extend(["", f"原始文件读取与特征提取合计 {sum(r['seconds'] for r in io.read_json(timing)):.2f} 秒。"])
    execution = out / "execution.json"
    if execution.exists():
        lines.extend(["", f"运行使用 {io.read_json(execution)['workers']} 个模型进程，每进程 1 个数值计算线程。"])
    lines.extend(["", "每人指标见 metrics_by_subject.csv。分场次、分块的矩阵及误报见 metrics_by_subject_slice.csv。",
                  "完整五项配对差、样本标准差、池化微平均和 AUC/AP 见 metrics_summary.json。",
                  "区间为 10,000 次被试簇 bootstrap，种子 42。区间描述本批刺激条件下的被试差异。",
                  "跨块 logit 尺度可能变化，PR/AP 和 ROC AUC 用于辅助解读。",
                  "P1 结果适用于整段刺激试次。短窗、头环和实际玩家均需独立验证。"])
    with io.atomic(out / "REPORT.md") as stream:
        stream.write("\n".join(lines) + "\n")
