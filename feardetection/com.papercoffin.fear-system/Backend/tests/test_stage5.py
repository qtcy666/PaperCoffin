import asyncio
import socket
import json
import tempfile
import unittest
from pathlib import Path
from argparse import Namespace
import numpy as np
from fear_system.core import Config
from fear_system.inference import Bundle, Temporal, contract
from fear_system.research import fit_baseline
from fear_system.service import run

class Stage5(unittest.TestCase):
    def test_bundle_and_standardization(self):
        rng=np.random.default_rng(3); X=rng.normal(size=(40,20)); y=np.arange(40)%2
        fitted=fit_baseline(X,y,Config().metadata())['model']
        scaler,clf=fitted.steps[0][1],fitted.steps[1][1]
        b=dict(schema_version=1,features=contract(Config()),validity='experimental_athena',
               model_version='test-only',dataset='synthetic test only',manifest='test',validation={'test_only':True},
               mean=scaler.mean_.tolist(),scale=scaler.scale_.tolist(),weights=clf.coef_[0].tolist(),
               intercept=float(clf.intercept_[0]),threshold=0)
        with tempfile.TemporaryDirectory() as d:
            path=Path(d)/'model.json'; path.write_text(json.dumps(b))
            model=Bundle(path,Config())
            np.testing.assert_allclose([model.score(x) for x in X],fitted.decision_function(X),atol=1e-12)
            with self.assertRaises(ValueError): Bundle(path,Config(window=.5))
            b['scale'][0]=0; path.write_text(json.dumps(b))
            with self.assertRaises(ValueError): Bundle(path,Config())
    def test_temporal(self):
        t=Temporal(alpha=.5,hysteresis=.2)
        self.assertEqual(t.update(0),'unknown')
        self.assertEqual(t.update(1),'fear')
        self.assertEqual(t.update(0),'fear')
        self.assertEqual(t.update(-2),'non_fear')
        t.reset(); self.assertEqual(t.state,'unknown'); self.assertIsNone(t.value)
    def test_websocket_simulation_replay(self):
        async def check():
            import websockets
            with tempfile.TemporaryDirectory() as d:
                d=Path(d)
                for mode in ('simulate','replay'):
                    with socket.socket() as sock:
                        sock.bind(('127.0.0.1',0)); port=sock.getsockname()[1]
                    args=Namespace(mode=mode,window=1.,seconds=3.,port=port,mac='',
                        input=str(d/'raw.jsonl') if mode=='replay' else None,
                        record=str(d/'raw.jsonl') if mode=='simulate' else None,
                        messages=None,diagnostics=str(d/(mode+'.json')),model=None,
                        demo_states=False,smoothing=.3,hysteresis=.2)
                    task=asyncio.create_task(run(args)); await asyncio.sleep(.2)
                    async with websockets.connect(f'ws://127.0.0.1:{port}',open_timeout=3,close_timeout=1) as ws:
                        m=json.loads(await asyncio.wait_for(ws.recv(),5))
                        self.assertEqual(m['fear_state'],'unknown'); self.assertIsNone(m['fear_score'])
                        self.assertIsNone(m['fear_level'])
                        self.assertEqual(m['mode'],mode); self.assertEqual(m['protocol_version'],1)
                    await task
        asyncio.run(check())



