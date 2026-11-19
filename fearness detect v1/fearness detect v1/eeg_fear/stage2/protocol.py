"""Audited stimulus identity and metadata-only P1 split construction."""
from collections import Counter, defaultdict
from hashlib import file_digest
import re
from urllib.parse import parse_qs, urlparse
from xml.etree import ElementTree as ET
from zipfile import ZipFile

import numpy as np
from scipy.optimize import Bounds, LinearConstraint, milp
from scipy.sparse import csr_matrix
from fear_model import channel_names, inventory, read_labels

WORKBOOK_HASH = "857e53e2bfe514177ca99bce76b9b89995796ca861491da6953445374858d46a"
GROUPS = (
    """black-keys eye-3 rob-b-hood bite-of-china childs-eye bite-of-china
    bite-of-china very-happy-32 bite-of-china wedding-invitation bunshinsaba-2
    dearest aftershock foster-father-3 bunshinsaba-3 olympic-promo hungry-ghost
    hungry-ghost very-happy-64 my-life bite-of-china hear-me bite-of-china very-happy-5""",
    """annabelle secret rob-b-hood bite-of-china bite-of-china re-cycle
    bite-of-china childs-eye very-happy-47 apple-of-my-eye bunshinsaba-3
    hsue-shen-tsien 1408 bite-of-china my-life dearest hungry-ghost hawthorn-tree
    bite-of-china miss-anxiety bite-of-china little-daddy-30 goodbye-jinhua foster-father-40""",
    """fleet-of-time house-that-never-dies childs-eye dearest stolen-years very-happy-47
    my-life dearest aftershock great-hypnotist foster-father-3 bite-of-china bunshinsaba-3
    hawthorn-tree very-happy-1 bite-of-china hungry-ghost 20-once-again bite-of-china
    bite-of-china hungry-ghost bite-of-china so-young bite-of-china""",
)
REASONS = {
    "bite-of-china": "Hold out the whole series. Several clips lack verifiable episode labels, and platform copies use different IDs.",
    "my-life": "Hold out all three clips. The episode labels and source IDs conflict.",
    "childs-eye": "Same bilingual film and Tencent ID. Mixed time formats make exact cut comparison unreliable.",
    "hungry-ghost": "Same original film on iQiyi and Tencent, including an English-only title.",
    "aftershock": "Same bilingual film on Youku and Tencent; one endpoint uses mixed time formatting.",
    "bunshinsaba-3": "Bunshinsaba III and 笔仙 S3 are aliases, with a repeated Tencent media ID.",
    "dearest": "Repeated clips of the same named film with information pages in place of video links.",
    "rob-b-hood": "Repeated Tencent film ID with mixed time notation.",
    "hawthorn-tree": "Repeated bilingual film and Tencent ID under two emotion labels.",
    "foster-father-3": "Repeated EP3 and CCTV media ID. EP40 has a distinct episode and media ID.",
    "very-happy-47": "EP47 aliases share the same Youku media ID.",
}


def sha(path):
    with path.open("rb") as stream:
        return file_digest(stream, "sha256").hexdigest()


def workbook_rows(path):
    if sha(path) != WORKBOOK_HASH:
        raise ValueError("Stimulus workbook changed; P1 needs renewed row-by-row review")
    with ZipFile(path) as archive:
        shared = ["".join(t.text or "" for t in item.findall(".//{*}t"))
                  for item in ET.fromstring(archive.read("xl/sharedStrings.xml"))]
        sheet_names = [s.get("name") for s in ET.fromstring(archive.read("xl/workbook.xml")).findall(".//{*}sheet")]
        assert len(sheet_names) == 3
        for session, sheet in enumerate(sheet_names, 1):
            xml = ET.fromstring(archive.read(f"xl/worksheets/sheet{session}.xml"))
            for row in xml.findall(".//{*}row"):
                excel_row = int(row.attrib["r"])
                if 2 <= excel_row <= 25:
                    values = {}
                    for cell in row:
                        value = cell.findtext("{*}v")
                        if value is not None:
                            col = cell.attrib["r"].rstrip("0123456789")
                            values[col] = shared[int(value)] if cell.get("t") == "s" else value
                            if col in ("D", "E"):
                                values[col + "_style"] = cell.get("s")
                    yield session, sheet, excel_row, values


def time_candidates(raw):
    if ":" in raw:
        parts = list(map(int, raw.split(":")))
        return {"elapsed_text_s": sum(value * 60**i for i, value in enumerate(reversed(parts)))}
    serial = float(raw)
    return {"excel_days_to_seconds": round(serial * 86400, 3),
            "excel_mmss_misread_as_hhmm": round(serial * 1440, 3)}


def audit(root, rows):
    labels = read_labels(root)
    stimuli, ids, durations = [], defaultdict(set), defaultdict(list)
    for row in rows:
        durations[row["session"], row["trial"]].append(row["samples"] / 200)
    for session, sheet, excel_row, cells in workbook_rows(root / "SEED-IV_stimulation.xlsx"):
        trial = excel_row - 1
        label = int(cells["B"])
        if label != labels[session][trial - 1]:
            raise ValueError(f"Stimulus label mismatch at {sheet}!B{excel_row}")
        group = GROUPS[session - 1].split()[trial - 1]
        source = cells["C"]
        url = urlparse(source)
        media_id = parse_qs(url.query).get("v", [url.path.rsplit("/", 1)[-1]])[0]
        if url.netloc:
            ids[media_id].add(group)
        reason = REASONS.get(group, "Distinct original title or explicit distinct episode and source ID.")
        if cells.get("F"):
            reason += " Workbook links to film information in place of authorized media."
        stimuli.append(dict(session=session, trial=trial, sheet=sheet, excel_row=excel_row,
                            emotion=label, fear=int(label == 2), title=cells["A"], source=source,
                            media_id=media_id, clip_group=group, reason=reason,
                            start_raw=cells["D"], end_raw=cells["E"],
                            start_style=cells["D_style"], end_style=cells["E_style"],
                            start_candidates_s=time_candidates(cells["D"]),
                            end_candidates_s=time_candidates(cells["E"]),
                            eeg_duration_range_s=[min(durations[session, trial]), max(durations[session, trial])],
                            timing_policy="Candidate interpretations only; source identity governs merging."))
    conflicts = {i: sorted(groups) for i, groups in ids.items() if len(groups) > 1}
    if conflicts:
        raise ValueError(f"P1 blocked: source IDs cross groups: {conflicts}")
    positions = {(s["session"], s["trial"]): s for s in stimuli}
    assert len(stimuli) == len(positions) == 72
    assert len(rows) == 1080 and sum(r["fear"] for r in rows) == 270
    for row in rows:
        stimulus = positions[row["session"], row["trial"]]
        assert row["emotion"] == stimulus["emotion"] and row["fear"] == stimulus["fear"]
        row["clip_group"] = stimulus["clip_group"]
    return stimuli


def assign_blocks(stimuli):
    group_ids = sorted({r["clip_group"] for r in stimuli})
    counts = np.zeros((len(group_ids), 12), dtype=int)
    for row in stimuli:
        counts[group_ids.index(row["clip_group"]), 4 * (row["session"] - 1) + row["emotion"]] += 1
    constraints = []
    objectives = [{}, {}, {}]
    n = len(group_ids) * 3

    def add(coefficients, lower, upper=None):
        constraints.append((coefficients, lower, lower if upper is None else upper))

    for group in range(len(group_ids)):
        add({3 * group + block: 1 for block in range(3)}, 1)
    for block in range(3):
        for categories in ([2, 6, 10], [c for c in range(12) if c % 4 != 2]):
            add({3 * g + block: int(counts[g, categories].sum()) for g in range(len(group_ids))},
                1, np.inf)
        for category in range(13):
            values = counts[:, category] if category < 12 else counts.sum(axis=1)
            attainable = {0}
            for value in values:
                attainable |= {s + int(value) for s in attainable}
            levels = dict(enumerate(sorted(attainable), n))
            n += len(levels)
            add(dict.fromkeys(levels, 1), 1)
            add({**{3 * g + block: int(v) for g, v in enumerate(values) if v},
                 **{i: -s for i, s in levels.items() if s}}, 0)
            for i, s in levels.items():
                if category < 12:
                    objectives[0][i] = -int(s > 0)
                    objectives[1][i] = (s - 2) ** 2
                else:
                    objectives[2][i] = (s - 24) ** 2

    def solve(costs):
        cost = np.zeros(n)
        for i, value in costs.items():
            cost[i] = value
        rr, cc, vv = [], [], []
        for i, (coef, _, _) in enumerate(constraints):
            for j, value in coef.items():
                rr.append(i)
                cc.append(j)
                vv.append(value)
        matrix = csr_matrix((vv, (rr, cc)), shape=(len(constraints), n))
        result = milp(cost, integrality=np.ones(n), bounds=Bounds(0, 1),
                      constraints=LinearConstraint(matrix, [r[1] for r in constraints],
                                                   [r[2] for r in constraints]),
                      options={"mip_rel_gap": 0})
        if not result.success:
            raise RuntimeError(result.message)
        return np.rint(result.x).astype(int), round(result.fun)

    optima = []
    for objective in objectives:
        _, optimum = solve(objective)
        add(objective, optimum)
        optima.append(optimum)
    placement = {}
    for start in range(0, len(group_ids), 8):
        chunk = group_ids[start:start + 8]
        costs = {3 * (start + j) + b: b * 3 ** (len(chunk) - j - 1)
                 for j in range(len(chunk)) for b in (1, 2)}
        result, _ = solve(costs)
        for j, group in enumerate(chunk, start):
            block = int(np.argmax(result[3 * j:3 * j + 3]))
            add({3 * j + block: 1}, 1)
            placement[group] = block
    return placement, dict(covered_cells=-optima[0], cell_squared_error=optima[1],
                           total_squared_error=optima[2])


def trial_key(row):
    return f'{row["subject"]:02d}/{row["session"]}/{row["trial"]:02d}'


def splits(rows, placement):
    subjects = np.array([r["subject"] for r in rows])
    blocks = np.array([placement[r["clip_group"]] for r in rows])
    dimensions = [subjects, blocks, np.array([r["clip_group"] for r in rows]),
                  np.array([trial_key(r) for r in rows])]
    folds = []
    for subject in range(1, 16):
        dev = np.array([s for s in range(1, 16) if s != subject])
        for block in range(3):
            fit = np.flatnonzero((subjects != subject) & (blocks != block))
            test = np.flatnonzero((subjects == subject) & (blocks == block))
            inner = []
            for fold in range(4):
                held = dev[fold::4]
                a, z = [k for k in range(3) if k != block]
                for source, target in ((a, z), (z, a)):
                    train = np.flatnonzero((subjects != subject) & ~np.isin(subjects, held)
                                          & (blocks == source))
                    valid = np.flatnonzero(np.isin(subjects, held) & (blocks == target))
                    for dimension in dimensions:
                        for left, right in ((train, valid), (train, test), (valid, test)):
                            assert not np.intersect1d(dimension[left], dimension[right]).size
                    inner.append((train.tolist(), valid.tolist()))
            assert sorted(i for _, valid in inner for i in valid) == fit.tolist()
            folds.append(dict(subject=subject, block=block, fit=fit.tolist(),
                              test=test.tolist(), inner=inner))
    assert Counter(i for fold in folds for i in fold["test"]) == Counter(range(len(rows)))
    return folds


def data_inventory(root):
    rows = inventory(root)
    return rows, channel_names(root), audit(root, rows)
