import sys,pickle
from ship import *;from old import old;from light import *
TR=json.loads(sys.argv[2]) if len(sys.argv)>2 else None
n=sys.argv[1];O=os.environ.get('OUT','out').rstrip('/')+'/';os.makedirs(O,exist_ok=True)
a=Ship(n,TR).build();r=shade(a);np.savez_compressed(O+n+'.npz',*r)
if n in('bismarck','iron_duke','derfflinger','mikasa'):
    b=old(n,a,TR);q=shade(b,sharp=0);np.savez_compressed(O+n+'_old.npz',*q)
    x,y=r[1]>.5,q[1]>.5;print(n,'footprint IoU',round((x&y).sum()/(x|y).sum(),4))
if n=='derfflinger':
    np.savez_compressed(O+n+'_low.npz',*shade(a,az=205,el=9,gain=1.6));np.savez_compressed(O+n+'_moon.npz',*shade(a,az=240,el=48,moon=True))
    np.savez_compressed(O+n+'_other.npz',*shade(a,az=60,el=40))
    for m in('albedo','height','normal','rough'): np.savez_compressed(O+n+'_'+m+'.npz',*shade(a,mode=m))
print(n,'done',flush=True)
