"""Render four original instrumental sketches. Requires Python 3 and NumPy."""
import wave
from pathlib import Path
import numpy as np

rate = 44100
tau = np.pi * 2
rng = np.random.default_rng(1431)
# Each bar has a bass root, upper chord voicing and a lyrical response.
scores = [
    (82, [
        (41,[57,60,64,67],[76,79,None,81,79,76]),
        (40,[55,59,62,67],[74,76,79,None,71]),
        (38,[53,57,60,64],[69,72,76,77,None,76]),
        (36,[52,55,59,62],[74,None,72,67]),
        (41,[57,60,64,67],[69,72,None,76,79,81]),
        (43,[55,59,62,69],[83,None,81,79,74]),
        (33,[55,60,64,69],[76,72,69,None,67,69]),
        (36,[55,58,62,64],[72,None,74,76])
    ]),
    (105,[
        (38,[54,57,61,64],[69,73,74,None,76,78]),
        (35,[54,57,62,66],[81,78,76,None,74,73]),
        (31,[55,59,62,66],[71,74,78,81]),
        (33,[55,59,61,64],[76,None,73,69,71,73]),
        (42,[57,61,64,69],[73,76,None,78,81,85]),
        (35,[57,62,66,73],[83,None,81,78,74]),
        (40,[55,59,62,66],[71,74,76,78,None,74]),
        (33,[55,57,61,64],[73,71,69])
    ]),
    (73,[
        (34,[53,57,62,65],[74,77,None,81,79]),
        (33,[55,60,64,67],[76,None,72,67,69]),
        (38,[53,57,60,64],[69,72,76,77,None,76]),
        (36,[55,58,62,64],[74,70,67]),
        (34,[53,57,62,65],[69,74,77,None,81,84]),
        (43,[53,58,62,69],[82,81,None,79,77]),
        (33,[55,61,64,70],[76,73,70,None,69,67]),
        (38,[53,57,60,64],[65,69,None,72,76])
    ]),
    (64,[
        (39,[55,58,62,65],[79,None,77,74]),
        (34,[53,57,62,65],[72,74,70]),
        (36,[55,58,62,63],[67,70,None,74,75]),
        (32,[55,60,63,70],[72,None,70,67]),
        (39,[55,58,62,65],[65,70,74,None,79]),
        (31,[53,58,62,67],[82,None,79,77,74]),
        (32,[55,60,63,70],[75,72,None,70,67]),
        (34,[53,60,62,65],[65,67,70])
    ])
]

def put(t,x,level,pan=0):
    i=max(0,int(t*rate))
    n=min(len(x),len(mix)-i)
    if n>0:
        mix[i:i+n,0]+=x[:n]*level*np.sqrt(1-pan)
        mix[i:i+n,1]+=x[:n]*level*np.sqrt(1+pan)

def key(t,n,d,v,voice,pan=0):
    a=np.arange(round((d+.35)*rate))/rate
    f=440*2**((n-69)/12)
    p=tau*f*a+.007*np.sin(tau*4.9*a)
    if voice=='bass':
        w=np.sin(p)+.26*np.sin(2*p)+.07*np.sin(3*p)
        attack=.012
        decay=1.4
    elif voice=='pad':
        w=.49*np.sin(p*1.002)+.51*np.sin(p*.998)+.17*np.sin(p*2)
        attack=.32
        decay=.28
    elif voice=='bell':
        w=np.sin(p+.58*np.exp(-3*a)*np.sin(2.002*p))+.14*np.sin(2.005*p)+.064*np.sin(3.006*p)
        attack=.007
        decay=1.9
    elif voice=='pluck':
        w=np.sin(p)+.35*np.sin(p*2.001)+.16*np.sin(p*3.001)+.11*np.sin(p*4.004)
        attack=.003
        decay=5
    else:
        w=np.sin(p+.72*np.exp(-3*a)*np.sin(p))+.10*np.sin(p*3.003)*np.exp(-2*a)+.15*np.sin(p*1.003)
        attack=.009
        decay=1.17
    env=(1-np.exp(-a/attack))*np.exp(-a*decay)*np.minimum(1,(d+.35-a)/.35)**2
    put(t,w*env,v,pan)

def beat(t,k,v):
    a=np.arange(int(rate*.46))/rate
    h=rng.normal(size=len(a))
    if k=='kick':
        y=np.sin(tau*(49*a+2.9*(1-np.exp(-a*41))))*np.exp(-11*a)
    elif k=='rim':
        y=.4*np.sin(tau*201*a)*np.exp(-29*a)+np.convolve(h,np.ones(6)/4,'same')*np.exp(-21*a)
    else:
        y=np.diff(h,prepend=0)*np.exp(-48*a)
    put(t,y*(1-np.exp(-1000*a)),v, .28 if k=='hat' else -.06)

for track,(bpm,bars) in enumerate(scores):
    unit=60/bpm
    total=24*4*unit+5
    mix=np.zeros((round(rate*total),2),np.float32)
    for i in range(25):
        root,notes,tune=bars[i%8]
        start=i*4*unit
        phase=i//8
        swing=.055 if track!=1 else .025
        for j,n in enumerate(notes):
            key(start+j*.017,n,3*unit,.104,'keys' if track<3 else 'pad', (j-1.5)*.29)
            if track==3 or phase==1:
                key(start+.1,n,4*unit,.052,'pad', (.5-j)*.23)
        key(start,root,2.45*unit,.19,'bass')
        if i==24:
            key(start+.03,tune[0],2,.12,'bell')
            break
        if track!=3:
            key(start+unit*2.52,root+7 if i%2==1 else root+12,unit,.106,'bass')
        for j in range(1,8):
            if (track==1 or track==3 or j in (3,5,6)) and (i<22 or j<4):
                n=notes[([0,1,2,3,1,2,0,3] if i%2==0 else [2,0,3,1,3,2,1,0])[j]]
                key(start+(j/2+swing*(j%2))*unit,n+(12 if track==3 else 0),unit*.8,.056 if j%2 else .049,'pluck' if track!=3 else 'bell',(-1)**j*.45)
        if i>=2 and i<23 and i not in (8,16):
            for j,n in enumerate(tune):
                if n is None: continue
                timing=[0,.5,1.5,2,2.75,3.5] if phase!=1 else [0,.75,1.25,2.25,3,3.5]
                offset=timing[j]+(swing if timing[j]%1 else 0)
                key(start+offset*unit,n-(12 if phase==1 else 0),unit*(1.6 if j==len(tune)-1 else .8),.104+rng.uniform(0,.03),'bell' if track in (0,3) else 'keys',.08)
        if track<3 and 2<=i<22 and i!=15:
            for b in ([0,1.56,2.5] if i%2==0 else [0,2,2.78]):
                beat(start+b*unit,'kick',.22 if track!=2 else .14)
            for b in [1,3]:
                beat(start+b*unit+.024,'rim',.104 if track!=2 else .062)
            for j in range(8):
                beat(start+(j*.5+(j%2)*swing)*unit,'hat',.012+rng.uniform(0,.011))
    # A short stereo room and quiet dotted eighth delay.
    dry=mix.copy()
    for dt,amount in [(.048,.105),(.079,.083),(.127,.057),(.173,.042),(.75*unit,.102),(1.5*unit,.049)]:
        off=round(rate*dt)
        mix[off:]+=dry[:-off,::-1]*amount
    mix=np.tanh(1.14*mix)
    mix/=np.max(np.abs(mix))*1.29
    mix[-rate*2:]*=np.linspace(1,0,rate*2)[:,None]
    dest=Path(__file__).parent/('demo%d.wav'%track)
    with wave.open(str(dest),'wb') as out:
        out.setparams((2,2,rate,0,'NONE','NONE'))
        out.writeframes(np.round(32767*mix).astype('<i2').tobytes())
    print(dest, round(total,1), 'seconds, RMS dB', round(20*np.log10(np.mean(mix**2)**.5),1), flush=True)
