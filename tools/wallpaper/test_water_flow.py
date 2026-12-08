"""Deterministic offline tests for the shared water-wheel discharge approximation."""
import unittest
import numpy as np
from water_flow import Stream, WheelDischarge

class DischargeTests(unittest.TestCase):
    def test_ballistic_downward_acceleration(self):
        s=Stream(80,10,110,-14,18,140,3,7)
        times=np.linspace(0,1,100)
        _,y=s.position(times)
        self.assertTrue(np.all(np.diff(y)>0))
        self.assertTrue(np.all(np.diff(np.diff(y))>0))
        targets=np.linspace(s.y,s.end_y,100)
        np.testing.assert_allclose(s.position(s.travel_time(targets))[1],targets,atol=1e-8)
    def test_determinism_and_movement(self):
        streams=[Stream(80,10,110,-14,18,140,3,7)]
        model=WheelDischarge(streams,(20,0,120,115),(15,110,130,50),(66,110))
        base=np.full((180,180,3),40,np.uint8)
        a=base.copy(); b=base.copy(); c=base.copy()
        model.apply(a,1.0);model.apply(b,1.0);model.apply(c,1.13)
        self.assertTrue(np.array_equal(a,b))
        self.assertGreater(int(np.count_nonzero(a!=c)),100)
        allowed=np.zeros(base.shape[:2],bool);allowed[0:115,20:140]=True;allowed[110:160,15:145]=True
        self.assertTrue(np.array_equal(a[~allowed],base[~allowed]))
    def test_foam_obstacle_mask(self):
        model=WheelDischarge([Stream(80,10,110,-14,18,140,3,7)],(20,0,120,110),(15,110,130,50),(66,110))
        base=np.full((180,180,3),40,np.uint8); out=base.copy()
        model.apply(out,2.1,foam_allowed=np.zeros((50,130),np.float32))
        self.assertTrue(np.array_equal(out[110:160,15:145],base[110:160,15:145]))

    def test_loop_periodicity(self):
        model=WheelDischarge([Stream(80,10,110,-14,18,140,3,7)],(0,0,180,110),(0,110,180,65),(66,110))
        a=np.full((180,180,3),40,np.uint8); b=a.copy()
        model.apply(a,1.25); model.apply(b,31.25)
        np.testing.assert_array_equal(a,b)
    def test_each_stream_has_own_impact(self):
        streams=[Stream(80,10,110,-14,18,140,3,7),Stream(120,40,115,10,20,130,3,5)]
        model=WheelDischarge(streams,(0,0,180,110),(0,110,180,65),(66,110))
        for stream in streams:
            x,y=stream.position(float(stream.travel_time(stream.end_y)))
            self.assertGreater(model.impact_env[round(y)-110,round(x)],.95)
        self.assertLess(model.impact_env[0,97],.1)

if __name__=='__main__':unittest.main()
