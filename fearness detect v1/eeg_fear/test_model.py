import unittest
import numpy as np
from fear_model import extract_features, make_raw, predict_trial


class SignalTests(unittest.TestCase):
    def test_alpha_signal_and_units(self):
        t = np.arange(2000) / 200
        data = (20 * np.sin(2 * np.pi * 10 * t))[None, :]
        features = extract_features(data, ["Fp1"])
        self.assertEqual(int(np.argmax(features)), 2)
        np.testing.assert_allclose(features,
                                   extract_features(data * 1e-6, ["Fp1"], "V"))

    def test_bad_signal_rejected(self):
        for data in [np.zeros((1, 800)), np.full((1, 800), np.nan),
                     np.ones((1, 799))]:
            with self.assertRaises(ValueError):
                make_raw(data, ["Fp1"])

    def test_wrong_channel_order_rejected_before_prediction(self):
        with self.assertRaises(ValueError):
            predict_trial({"channels": ["Fp1", "Fp2"]},
                          np.zeros((2, 800)), ["Fp2", "Fp1"])


if __name__ == "__main__":
    unittest.main()
