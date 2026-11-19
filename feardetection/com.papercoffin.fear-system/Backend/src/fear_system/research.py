"""Explicit training/evaluation helpers. Importing never trains; historical weights are incompatible."""
import numpy as np
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import StandardScaler
from sklearn.linear_model import LogisticRegression
from sklearn.metrics import balanced_accuracy_score, precision_score, recall_score, confusion_matrix
from .core import Pipeline, Config

def extract_trial(timestamps, eeg, cfg):
    """Reset at trial boundary; identical implementation to streaming/replay."""
    return [w for w in Pipeline(cfg).push(timestamps,eeg) if w['valid']]

def validate_split(train, validation, test, setting='zero', calibration=()):
    """Rows carry subject, trial (globally unique), stimulus and role metadata."""
    if setting not in ('zero','unlabelled','labelled'): raise ValueError('Unknown setting')
    for a,b in ((train,validation),(train,test),(validation,test)):
        for key in ('subject','trial','stimulus'):
            if {r[key] for r in a}&{r[key] for r in b}: raise ValueError('Leakage: '+key)
    if setting=='zero' and calibration: raise ValueError('Zero calibration forbids target data')
    for c in calibration:
        later=[r for r in test if r['subject']==c['subject']]
        if not later or any(c['end']>=r['start'] or c['trial']==r['trial'] for r in later):
            raise ValueError('Calibration must precede isolated test trials')
        if setting=='unlabelled' and 'label' in c: raise ValueError('Unlabelled calibration contains label')

def fit_baseline(X,y,metadata):
    cfg=Config(window=metadata.get('window',1))
    if metadata != cfg.metadata(): raise ValueError('Feature metadata must exactly match shared pipeline config')
    if np.asarray(X).ndim!=2 or np.asarray(X).shape[1]!=20: raise ValueError('20 features required')
    if set(np.unique(y))!={0,1}: raise ValueError('Fear=1, Non-Fear=0 required; SEED raw Fear=2')
    model=make_pipeline(StandardScaler(),LogisticRegression(C=1,class_weight='balanced',max_iter=1000,random_state=42))
    model.fit(X,y)
    return dict(model=model,metadata=metadata,calibration_validated=False)

def evaluate(y,score,subjects,valid,threshold=0):
    """Threshold must be locked using inner validation. Include every rejected/failed row."""
    y,score,subjects,valid=map(np.asarray,(y,score,subjects,valid))
    rows=[]
    for s in np.unique(subjects):
        all_s=subjects==s; mask=all_s & valid; pred=score[mask]>=threshold
        rows.append(dict(subject=str(s),coverage=float(mask.sum()/all_s.sum()),
            ba=float(balanced_accuracy_score(y[mask],pred)) if len(np.unique(y[mask]))==2 else None,
            recall=float(recall_score(y[mask],pred,zero_division=0)) if mask.any() else None,
            precision=float(precision_score(y[mask],pred,zero_division=0)) if mask.any() else None,
            confusion=confusion_matrix(y[mask],pred,labels=[0,1]).tolist()))
    ba=[r['ba'] for r in rows if r['ba'] is not None]
    rng=np.random.default_rng(42)
    ci=np.percentile([np.mean(rng.choice(ba,len(ba))) for _ in range(2000)],[2.5,97.5]).tolist() if ba else None
    return dict(subjects=rows,macro_ba=float(np.mean(ba)) if ba else None,subject_bootstrap_95=ci,
        failures=[int(i) for i in range(len(y)) if not valid[i] or (score[i]>=threshold)!=y[i]])


def export_bundle(fitted, cfg, path, version, dataset, manifest, validation, threshold=0.):
    """Call only after isolated development selection; never overwrites an artifact."""
    import json
    from .inference import contract
    model=fitted['model']; scaler,clf=model.steps[0][1],model.steps[1][1]
    if fitted['metadata'] != cfg.metadata(): raise ValueError('Metadata mismatch')
    bundle=dict(schema_version=1,features=contract(cfg),validity='experimental_athena',
        model_version=version,dataset=dataset,manifest=manifest,validation=validation,
        mean=scaler.mean_.tolist(),scale=scaler.scale_.tolist(),weights=clf.coef_[0].tolist(),
        intercept=float(clf.intercept_[0]),threshold=float(threshold),calibration_validated=False)
    with open(path,'x',encoding='utf8') as f: json.dump(bundle,f,indent=2,allow_nan=False)
