"""Non-executable JSON model bundles; raw standardized linear decision scores."""
import json
import math
from pathlib import Path
import numpy as np
from .core import CHANNELS, BANDS


def contract(cfg):
    return dict(pipeline=cfg.metadata(), feature_names=[f"{c}:{lo}-{hi}:log10_uV2" for c in CHANNELS for lo,hi in BANDS],
                power="demean; Hann; one-sided FFT PSD; band [lo,hi); integrate df; log10(max(power,1e-30)); channel-major")


class Bundle:
    def __init__(self, path, cfg):
        b=json.loads(Path(path).read_text(encoding='utf8'))
        if b['schema_version'] != 1 or b['features'] != json.loads(json.dumps(contract(cfg))):
            raise ValueError('Model feature contract mismatch')
        if b['validity'] not in ('experimental_athena', 'validated_athena'):
            raise ValueError('Model is not approved for Athena input')
        for key in ('model_version','dataset','manifest','validation'):
            if not b.get(key): raise ValueError('Missing provenance: '+key)
        self.mean=np.asarray(b['mean'],float); self.scale=np.asarray(b['scale'],float)
        self.weights=np.asarray(b['weights'],float)
        if any(v.shape!=(20,) or not np.isfinite(v).all() for v in (self.mean,self.scale,self.weights)) or (self.scale<=0).any():
            raise ValueError('Invalid model arrays')
        self.intercept=float(b['intercept']); self.threshold=float(b['threshold'])
        if not all(map(math.isfinite,(self.intercept,self.threshold))): raise ValueError('Invalid scalar')
        self.version=b['model_version']; self.status=b['validity']

    def score(self, x):
        x=np.asarray(x,float)
        if x.shape!=(20,) or not np.isfinite(x).all(): raise ValueError('Invalid features')
        return float(((x-self.mean)/self.scale)@self.weights+self.intercept)


class Temporal:
    def __init__(self, threshold=0., alpha=.3, hysteresis=.2):
        if not 0<alpha<=1 or hysteresis<0 or not all(map(math.isfinite,(threshold,alpha,hysteresis))):
            raise ValueError('Invalid temporal parameters')
        self.threshold,self.alpha,self.hysteresis=threshold,alpha,hysteresis
        self.reset()

    def reset(self):
        self.value=None; self.state='unknown'

    def update(self, score):
        self.value=score if self.value is None else self.alpha*score+(1-self.alpha)*self.value
        if self.value>=self.threshold+self.hysteresis: self.state='fear'
        elif self.value<=self.threshold-self.hysteresis: self.state='non_fear'
        return self.state
