import unittest
import numpy as np
from fear_system.core import Config,Pipeline,features
from fear_system.research import validate_split

class Checks(unittest.TestCase):
    def data(self,n=1500):
        t=np.arange(n)/256
        return t,np.stack([20*np.sin(2*np.pi*(8+c)*t) for c in range(4)],1)
    def test_causal_chunk_consistency(self):
        t,x=self.data()
        for duration in (.5,.75,1):
            cfg=Config(window=duration)
            expected=Pipeline(cfg).push(t,x); p=Pipeline(cfg); actual=[]
            for i in range(0,len(t),17): actual+=p.push(t[i:i+17],x[i:i+17])
            np.testing.assert_allclose([w['feature'] for w in expected],[w['feature'] for w in actual],atol=1e-12)
            self.assertEqual(expected[0]['feature'].shape,(20,))
            self.assertEqual(cfg.n,round(duration*256))
    def test_faults_recovery(self):
        t,x=self.data(); p=Pipeline(); p.push(t[:800],x[:800])
        self.assertFalse(p.push(t[799:800],x[799:800])[0]['valid'])
        self.assertFalse(p.push([100],[[np.nan,0,0,0]])[0]['valid'])
        self.assertFalse(p.push([101],[[1000]*4])[0]['valid'])
        p.push(t[:100],x[:100]); self.assertFalse(p.push(t[500:501],x[500:501])[0]['valid'])
        self.assertEqual(p.count,0)
        self.assertEqual(p.push(t[501:600],x[501:600]),[])
        self.assertTrue(any(w['valid'] for w in p.push(t[600:],x[600:])))
        flat=Pipeline().push(t,np.zeros_like(x)); self.assertTrue(all(not w['valid'] for w in flat))
    def test_tensor_and_split(self):
        with self.assertRaises(ValueError): Pipeline().push([0],np.zeros((1,62)))
        with self.assertRaises(ValueError): features(np.zeros((256,5)),Config())
        row=dict(subject='s',trial='t',stimulus='v')
        with self.assertRaises(ValueError): validate_split([row],[],[row])

if __name__=='__main__': unittest.main()

