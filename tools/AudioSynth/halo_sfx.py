# 泣环（环刃）音效生成脚本：python3 halo_sfx.py（需要 numpy、scipy；同目录放 bfh1_metal_hit_01~06.wav，来自 rubberduck《75 CC0 breaking / falling / hit sfx》）。输出 throw_B.wav → sfx_chakram_throw.wav，zap_B.wav → sfx_zap.wav
import wave,numpy as np
from scipy import signal
SR=44100; rng=np.random.default_rng(7)
def load(f):
    w=wave.open(f); return np.frombuffer(w.readframes(w.getnframes()),dtype=np.int16).astype(np.float32)/32768
def save(f,x,peak=0.89):
    x=x/ (np.abs(x).max()+1e-9)*peak
    w=wave.open(f,'wb'); w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x*32767).astype(np.int16).tobytes()); w.close()
def t(d): return np.arange(int(d*SR))/SR
def bp(x,lo,hi,o=2): b,a=signal.butter(o,[lo/(SR/2),hi/(SR/2)],'band'); return signal.lfilter(b,a,x)
def lp(x,f,o=2): b,a=signal.butter(o,f/(SR/2)); return signal.lfilter(b,a,x)
def hp(x,f,o=2): b,a=signal.butter(o,f/(SR/2),'high'); return signal.lfilter(b,a,x)
def pitch(x,p): n=int(len(x)/p); return np.interp(np.arange(n)*p,np.arange(len(x)),x).astype(np.float32)
def place(buf,x,at,g=1.0):
    a=int(at*SR); n=min(len(x),len(buf)-a); buf[a:a+n]+=x[:n]*g
def sweep_bp_noise(d,f0,f1,f2,q=1.6):
    # 时变带通噪声：分块滤波（多普勒式“呼——”）
    n=int(d*SR); out=np.zeros(n,np.float32); blk=256; noise=rng.standard_normal(n+blk)
    zi=None
    for i in range(0,n,blk):
        k=i/n; f=f0+(f1-f0)*min(1,k*2) if k<0.5 else f1+(f2-f1)*(k-0.5)*2
        b,a=signal.butter(2,[f/(1+1/q)/(SR/2),min(0.99,f*(1+1/q)/(SR/2))],'band')
        if zi is None: zi=signal.lfilter_zi(b,a)*0
        y,zi=signal.lfilter(b,a,noise[i:i+blk],zi=zi); out[i:i+blk]=y[:min(blk,n-i)]
    return out
def crackle(d,rate0,rate1,decay):
    n=int(d*SR); x=np.zeros(n,np.float32); tt=0.0
    while True:
        k=tt/d; r=rate0+(rate1-rate0)*k; tt+=rng.exponential(1/r)
        if tt>=d: break
        i=int(tt*SR); L=int(SR*rng.uniform(0.0004,0.0025))
        x[i:i+L]+=rng.standard_normal(min(L,n-i))*rng.uniform(0.4,1)*np.exp(-tt/decay)
    return hp(x,1800)
metal={i:load(f'bfh1_metal_hit_0{i}.wav') for i in range(1,7)}

def throw(variant):
    d=0.5; tt=t(d); env=np.sin(np.pi*np.clip(tt/d,0,1))**1.5*np.exp(-tt*1.2)
    wh=sweep_bp_noise(d,350,1100,420)*env
    spin=0.6+0.4*np.sin(2*np.pi*(14+10*tt)*tt)            # 环刃旋转的“呼呼”调制
    body=lp(rng.standard_normal(len(tt)),220)*env*0.8
    x=wh*spin*1.0+body
    # 出鞘金属“铮”（高亮金属击打降调、只要起头 0.18s）
    shing=pitch(metal[1],0.82 if variant=='A' else 0.7)[:int(0.18*SR)]; shing*=np.exp(-np.arange(len(shing))/SR*14)
    place(x,hp(shing,1500)*0.55,0.0)
    # 紫电低鸣：120Hz 锯齿 + 抖动，淡淡垫底
    hum=signal.sawtooth(2*np.pi*120*tt+0.6*np.sin(2*np.pi*7*tt))*np.exp(-tt*5)*0.12
    x+=lp(hum,900)
    if variant=='B': x+=crackle(d,60,10,0.2)*0.25
    return x
def hit(variant):
    d=0.5; tt=t(d); x=np.zeros(len(tt),np.float32)
    m=metal[4] if variant=='A' else metal[2]
    place(x,pitch(m,0.85)[:len(x)]*0.9,0)                 # 金属砍入：低沉一点
    thump=np.sin(2*np.pi*(70-25*tt)*tt)*np.exp(-tt*18); x+=thump*0.7
    x+=crackle(d,900,40,0.09)*(1.1 if variant=='A' else 1.4)     # 电火花噼啪
    arc=signal.sawtooth(2*np.pi*(150+rng.standard_normal(len(tt)).cumsum()*0.02)*tt)*np.exp(-tt*22)
    x+=bp(arc,200,3000)*0.35                              # 一下短促电弧嗡
    return x
def master(x):
    # 轻压缩：软削波
    return np.tanh(x*1.6)/1.0
for v in 'AB':
    save(f'throw_{v}.wav',master(throw(v)))
    save(f'zap_{v}.wav',master(hit(v)))
