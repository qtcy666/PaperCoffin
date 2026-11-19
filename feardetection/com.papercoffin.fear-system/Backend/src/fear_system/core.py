"""Shared causal Muse pipeline. Samples are microvolts, acquisition timestamps are seconds."""
from collections import deque, Counter
from dataclasses import dataclass, asdict
import numpy as np
from scipy.signal import butter, sosfilt, iirnotch, tf2sos

CHANNELS = ['TP9', 'AF7', 'AF8', 'TP10']
BANDS = [(1, 4), (4, 8), (8, 14), (14, 31), (31, 45)]

@dataclass
class Config:
    sfreq: int = 256
    window: float = 1.0
    step: float = .1
    warmup: float = 2.0
    notch: float = 0
    max_uv: float = 500
    flat_uv: float = .1

    def metadata(self):
        return dict(feature_version='muse-logpower-v1', channels=CHANNELS, unit='uV',
                    reference='device-native; no digital rereference', bands=BANDS,
                    filter='causal Butterworth order=4 bandpass 1-45Hz; notch Q=30',
                    rounding='floor(seconds*fs+0.5)', window_samples=self.n,
                    actual_window=self.n/self.sfreq, **asdict(self))

    @property
    def n(self):
        if self.window not in (.5, .75, 1.) or self.sfreq != 256:
            raise ValueError('Only 256Hz Muse windows 0.5/0.75/1 supported')
        return int(self.window*self.sfreq+.5)

def features(filtered, cfg):
    x = np.asarray(filtered)
    if x.shape != (cfg.n, 4) or not np.isfinite(x).all():
        raise ValueError('Expected finite samples x 4, canonical channel order')
    taper = np.hanning(len(x))
    psd = abs(np.fft.rfft((x-x.mean(0))*taper[:, None], axis=0))**2
    psd *= 2/(cfg.sfreq*(taper*taper).sum())
    f = np.fft.rfftfreq(len(x), 1/cfg.sfreq)
    p = np.stack([psd[(f >= lo) & (f < hi)].sum(0)*cfg.sfreq/len(x) for lo, hi in BANDS], 1)
    return np.log10(np.maximum(p, 1e-30)).ravel()

class Pipeline:
    def __init__(self, cfg=None):
        self.cfg = cfg or Config()
        self.cfg.n
        self.sos = butter(4, [1,45], fs=self.cfg.sfreq, btype='bandpass', output='sos')
        if self.cfg.notch:
            b,a = iirnotch(self.cfg.notch,30,fs=self.cfg.sfreq)
            self.sos = np.concatenate([tf2sos(b,a),self.sos])
        self.stats = Counter()
        self.last = None
        self.reset()

    def reset(self):
        self.buffer = deque(maxlen=self.cfg.n)
        self.raw = deque(maxlen=self.cfg.n)
        self.zi = np.zeros((len(self.sos),2,4))
        self.count = 0
        self.next_emit = self.cfg.n
        self.last = None

    def push(self, t, x):
        t,x = np.asarray(t),np.asarray(x)
        if t.ndim != 1 or x.shape != (len(t),4):
            raise ValueError('timestamps[N], EEG[N,4] required; no 62-channel padding')
        out=[]
        for stamp,row in zip(t,x):
            reason=None
            if not np.isfinite(stamp): reason='timestamp_nonfinite'
            elif self.last is not None:
                delta=stamp-self.last
                if delta<=0: reason='duplicate_or_reordered'
                elif delta>1.5/self.cfg.sfreq:
                    reason='gap_or_clock_jump'
                    self.stats['estimated_missing_by_timestamp'] += max(0,round(delta*self.cfg.sfreq)-1)
            if not np.isfinite(row).all(): reason='nonfinite'
            elif abs(row).max()>self.cfg.max_uv: reason='amplitude_or_saturation'
            if reason:
                self.stats[reason]+=1
                self.reset()
                safe_stamp=float(stamp) if np.isfinite(stamp) else 0.0
                out.append(dict(valid=False,reasons=[reason], start=safe_stamp,end=safe_stamp))
                continue
            self.last=float(stamp)
            filtered,self.zi=sosfilt(self.sos,row[None,:],axis=0,zi=self.zi)
            self.buffer.append((float(stamp),filtered[0]))
            self.raw.append(row.copy())
            self.count+=1
            if self.count < max(self.cfg.n,round(self.cfg.warmup*self.cfg.sfreq)): continue
            if self.count < self.next_emit: continue
            # Absolute rounded schedule avoids accumulating 26-sample hop drift.
            k=int((self.count-self.cfg.n)/(self.cfg.step*self.cfg.sfreq))+1
            self.next_emit=self.cfg.n+int(k*self.cfg.step*self.cfg.sfreq+.5)
            bad=np.any(np.std(np.array(self.raw),axis=0)<self.cfg.flat_uv)
            out.append(dict(valid=not bool(bad),reasons=['flat'] if bad else [],
                            start=self.buffer[0][0],end=self.buffer[-1][0],
                            feature=features(np.array([v for _,v in self.buffer]),self.cfg)))
        return out
