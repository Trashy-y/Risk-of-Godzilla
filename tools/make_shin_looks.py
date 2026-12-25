"""Builds the extra geometry each adaptation adds to one Shin form, skinned to his bones, from the packed model the mod embeds.
blender -b --factory-startup --python tools/make_shin_looks.py -- repo form out.bytes
Layers: fins (glow over each dorsal spike, in 4 groups), fissures (long branching cracks), chest (cracks spreading from the sternum),
throat (glow over the neck front and mouth), plates (raised scutes). Also the tips of the big spikes, for arcs to jump between."""
import sys,os,gzip,struct,numpy as np
A=sys.argv[sys.argv.index("--")+1:]; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__))); import shin_model
from mathutils.bvhtree import BVHTree; from mathutils import Vector
N=int(A[1]); m=shin_model.load(A[0],N); V,T,NO,UV=m['v'],m['t'],m['n'],m['uv']; names=m['names']; H={k:h for k,h in zip(names,m['heads'])}; rnd=np.random.default_rng(40+N)
unit=lambda a:a/np.maximum(1e-9,np.linalg.norm(a,axis=-1,keepdims=True)); smooth=lambda a,b,x:(lambda t:t*t*(3-2*t))(np.clip((x-a)/(b-a),0,1))
dom=np.array(names)[m['bi'][np.arange(len(V)),m['bw'].argmax(1)]]
# ---- separate pieces of the mesh: spikes are their own islands on Forms 2 and 3, and have their own bones on Form 4
_,weld=np.unique(np.round(V*2000).astype(int),axis=0,return_inverse=True); weld=weld.ravel(); par=np.arange(weld.max()+1)
def root(i):
    while par[i]!=i: par[i]=par[par[i]]; i=par[i]
    return i
for a,b,c in weld[T]:
    a,b,c=root(a),root(b),root(c); par[b]=a; par[root(c)]=a
isle=np.array([root(i) for i in range(len(par))])[weld]; ids,size=np.unique(isle,return_counts=True); main=ids[size.argmax()]
P=dict(S={2:.8,3:1.0,4:1.5}[N])                                   # overall scale of details
def cfg(a,b,c): return {2:a,3:b,4:c}[N]
fin=np.zeros(len(V),bool); pieces=[]
if N==4: fin=np.array([d.startswith('fin') for d in dom])
for i in ids:
    q=np.where(isle==i)[0]
    if i==main or len(q)<12: continue
    if N!=4:
        c=V[q].mean(0); ext=np.ptp(V[q],axis=0)
        back=[d.startswith(('spine','neck','pelvis','tail')) for d in dom[q]]
        if np.mean(back)<.6 or ext.max()<.05 or c[1]<np.percentile(V[(np.abs(V[:,2]-c[2])<.12)&(np.abs(V[:,0])<.3),1],62): continue
        fin[q]=True
    if fin[q].mean()>.5: pieces.append(q)
if N!=4:                                                          # the bigger spikes are fused to the back: find them by how thin they are
    allb=BVHTree.FromPolygons(V.tolist(),T.tolist()); spot=np.where(np.array([d.startswith(('spine','pelvis','neck','tail0','tail1')) for d in dom])&~fin&(np.abs(V[:,0])<.62))[0]; thin=np.zeros(len(V),bool)
    for j in spot:
        h=allb.ray_cast(Vector(V[j]-NO[j]*.003),Vector(-NO[j])); thin[j]=h[0] is not None and h[3]<.075*P['S']
    mid_=np.zeros(len(V))                                         # only the ones standing on the back, not gill flaps or folds underneath
    for j in np.where(thin)[0]:
        near_=np.abs(V[:,2]-V[j,2])<.12; body_=near_&~thin&~fin&(np.abs(V[:,0])<.3); mid_[j]=np.percentile(V[body_,1],80) if body_.sum()>5 else 9
    thin&=V[:,1]>mid_-.03; share=np.zeros(len(par)); cnt=np.zeros(len(par))
    for _ in range(3):
        c=np.zeros(len(V)); k=np.zeros(len(V))
        for a,b in((0,1),(1,2),(2,0)): np.add.at(c,T[:,a],thin[T[:,b]]);np.add.at(k,T[:,a],1);np.add.at(c,T[:,b],thin[T[:,a]]);np.add.at(k,T[:,b],1)
        np.add.at(share,weld,c); np.add.at(cnt,weld,k); thin=(share/np.maximum(1,cnt))[weld]>.5; share[:]=0; cnt[:]=0
    par[:]=np.arange(len(par))
    for a,b,c in weld[T[thin[T].all(1)]]: a,b,c=root(a),root(b),root(c); par[b]=a; par[root(c)]=a
    r_=np.array([root(i) for i in range(len(par))])[weld]
    for i in np.unique(r_[thin]):
        q=np.where((r_==i)&thin)[0]
        if len(q)>=30: pieces.append(q); fin[q]=True
print('L',N,'islands',len(ids),'main',size.max(),'spikes',len(pieces),'fin verts',fin.sum())
skinv=(isle==main)&~fin if N!=4 else ~fin
skinv&=~np.array([d.startswith(('eye',)) for d in dom])
ST=T[skinv[T].all(1)]; bvh=BVHTree.FromPolygons(V.tolist(),ST.tolist())
def near(p):
    h=bvh.find_nearest(Vector(p)); return (np.array(h[0]),h[2]) if h[0] is not None else None
def ray(o,d):
    h=bvh.ray_cast(Vector(o),Vector(d)); return (np.array(h[0]),h[2]) if h[0] is not None else None
def bary(p,f):
    a,b,c=V[ST[f]]; v0,v1,v2=b-a,c-a,p-a; d00,d01,d11,d20,d21=v0@v0,v0@v1,v1@v1,v2@v0,v2@v1; k=max(1e-14,d00*d11-d01*d01); v=(d11*d20-d01*d21)/k; w=(d00*d21-d01*d20)/k; r=np.clip([1-v-w,v,w],0,1); return r/r.sum()
def nrm(p,f): r=bary(p,f); return unit(r@NO[ST[f]])
def weights(p,f):
    r=bary(p,f); acc={}
    for k,i in zip(r,ST[f]):
        for b,w in zip(m['bi'][i],m['bw'][i]): acc[int(b)]=acc.get(int(b),0)+k*w
    top=sorted(((w,b) for b,w in acc.items()),reverse=True)[:4]; top+=[(0,0)]*(4-len(top)); s=sum(w for w,_ in top); return [b for _,b in top],[w/s for w,_ in top]
class Layer:
    def __init__(s,name): s.name=name; s.v=[];s.n=[];s.uv=[];s.a=[];s.bi=[];s.bw=[];s.groups=[];s.ref=None;s.push=0
    def add(s,p,n,uv,a,bi,bw): s.v.append(p);s.n.append(n);s.uv.append(uv);s.a.append(a);s.bi.append(bi);s.bw.append(bw); return len(s.v)-1
# ---- which way along the body (towards the tail tip) each bone runs
kids={}; [kids.setdefault(p,[]).append(i) for i,p in enumerate(m['parents'])]
def flow(p,f):
    b=weights(p,f)[0][0]; q=m['parents'][b]; d=m['heads'][b]-m['heads'][q] if q>=0 else np.array([0,0,-1.]); return unit(d+1e-6)
def ribbon(layer,tris,path,width,bright,lift):
    """path: list of (point, face); width tapers at both ends"""
    k=len(path); prev=None; along=0
    for i,(p,f) in enumerate(path):
        n=nrm(p,f); t=unit(path[min(k-1,i+1)][0]-path[max(0,i-1)][0]); side=unit(np.cross(n,t)); x=i/(k-1); w=width*(.25+.75*min(1,4*x,2.2*(1-x)))*(.75+.5*rnd.random()); row=[]
        if i: along+=np.linalg.norm(p-path[i-1][0])
        for s in (-1,1):
            q=near(p+side*s*w+n*w*.3); q=(p,f) if q is None or np.linalg.norm(q[0]-p)>w*2.2 else q; nn=nrm(*q); a=bright*min(1,5*x+.15,3*(1-x))
            row.append(layer.add(q[0]+nn*lift,nn,(along*3,.5+.5*s),a,*weights(*q)))
        if prev: tris+=[(prev[0],row[0],prev[1]),(prev[1],row[0],row[1])]
        prev=row
def walk(p,f,d,length,step,wander,pull=0,region=None):
    path=[(p,f)]; n=nrm(p,f); zig=0
    for i in range(int(length/step)):
        n=nrm(p,f); d=unit(d-n*(d@n)); zig=.55*zig+rnd.normal(0,wander); dd=d*np.cos(zig)+np.cross(n,d)*np.sin(zig)
        if pull: g=flow(p,f)*np.sign(pull); g=unit(g-n*(g@n)); d=unit(d+g*abs(pull))
        q=near(p+dd*step)
        if q is None or np.linalg.norm(q[0]-p)<step*.35: break
        if region is not None and not region(*q): break
        if nrm(*q)@n<.05: break
        p,f=q; path.append(q)
    return path
def spread(ok,gap,tries=6000):
    a=np.linalg.norm(np.cross(V[ST[:,1]]-V[ST[:,0]],V[ST[:,2]]-V[ST[:,0]]),axis=1); pick=rnd.choice(len(ST),tries,p=a/a.sum()); r=rnd.random((tries,2)); r[r.sum(1)>1]=1-r[r.sum(1)>1]; got=[]
    for f,(u,v) in zip(pick,r):
        p=V[ST[f,0]]*(1-u-v)+V[ST[f,1]]*u+V[ST[f,2]]*v; g=gap(p) if callable(gap) else gap
        if (not got or min(np.linalg.norm(p-q[0]) for q in got)>g) and ok(p,f): got.append((p,f))
    return got
layers=[]; body=lambda p,f:dom[ST[f][0]]
LIMB=('foot','toe','hand','thumb','index','middle','ring','pinky','eye','jaw','head','snout','skull','lower')
# ---- fins: a copy of every spike, brighter towards the tip
L=Layer('fins'); G=[[] for _ in range(4)]; order=sorted(range(len(pieces)),key=lambda i:-V[pieces[i]][:,2].mean()); tips=[]
if N==4:
    pieces=[np.where(dom==d)[0] for d in sorted({d for d in dom if d.startswith('fin')})]; order=sorted(range(len(pieces)),key=lambda i:-V[pieces[i]][:,2].mean())
sub=np.array([near(p)[0] for p in V[fin]]); far=np.zeros(len(V)); far[fin]=np.linalg.norm(V[fin]-sub,axis=1); remap=-np.ones(len(V),int); group=np.zeros(len(V),int)-1
for k,i in enumerate(order):
    q=pieces[i]; top=max(.02,np.percentile(far[q],98)); g=(k*3+k//4)%4 if N!=4 else int(rnd.integers(4)); group[q]=g
    for j in q: remap[j]=L.add(V[j]+NO[j]*.006*P['S'],NO[j],UV[j],float(np.clip(far[j]/top,0,1)**1.5*.95+.05*(far[j]>.02)),m['bi'][j].tolist(),m['bw'][j].tolist())
    j=q[far[q].argmax()]; tips.append((far[j],j))
for t in T[(remap[T]>=0).all(1)]: G[group[t[0]]].append(tuple(remap[t]))
L.ref=[int(j) for j in np.argsort(np.where(remap<0,10**9,remap))[:len(L.v)]]; L.push=.006*P['S']; L.groups=G; layers.append(L); tips=[j for h,j in sorted(tips,reverse=True)[:cfg(16,16,18)]]; tips.sort(key=lambda j:-V[j][2])
# ---- fissures: long cracks that follow the body, with branches
L=Layer('fissures'); tr=[]; s=P['S']
seeds=spread(lambda p,f:not body(p,f).startswith(LIMB) and nrm(p,f)[1]>-.55,s*cfg(.36,.36,.34))
ok=lambda p,f:not body(p,f).startswith(('eye','foot','toe','hand'))
for p,f in seeds:
    g=flow(p,f)*rnd.choice((-1,1)); long=s*rnd.uniform(.5,1.15); path=walk(p,f,g,long,.055*s,.55,.12*np.sign(g@flow(p,f)),ok)
    if len(path)<5: continue
    w=s*rnd.uniform(.045,.075); ribbon(L,tr,path,w,1,.006*s)
    for j in range(2,len(path)-2):
        if rnd.random()<.24:
            q,fq=path[j]; n=nrm(q,fq); t=unit(path[j+1][0]-q); a=rnd.choice((-1,1))*rnd.uniform(.6,1.1); d=t*np.cos(a)+np.cross(n,t)*np.sin(a); b=walk(q,fq,d,s*rnd.uniform(.15,.4),.045*s,.5,0,ok)
            if len(b)>3: ribbon(L,tr,b,w*.6,.8,.007*s)
L.groups=[tr]; layers.append(L); print('L fissures',len(seeds),'verts',len(L.v))
# ---- chest: cracks spreading from the sternum
L=Layer('chest'); tr=[]
mid=np.array([0,1,1]); d={2:(0,-1,.35),3:(0,-.55,1),4:(0,-.12,1)}[N]; o=(H['spine1'] if N==2 else H['spine2'] if N==3 else H['spine1']*.45+H['neck']*.55)*mid
c=ray(o,unit(np.array(d,float))); 
while True:                                                       # step out past any inner surface
    q=ray(c[0]+unit(np.array(d,float))*.01,unit(np.array(d,float)))
    if q is None: break
    c=q
print('L sternum',c[0].round(2)); R=s*cfg(1.25,1.15,.98); nc=nrm(*c); e1=unit(np.cross(nc,[0,1,.1])); e2=np.cross(nc,e1)
arms=cfg(15,15,17)
for k in range(arms):
    a=2*np.pi*(k+rnd.uniform(-.25,.25))/arms; q=near(c[0]+(e1*np.cos(a)+e2*np.sin(a))*s*.05); path=walk(*q,e1*np.cos(a)+e2*np.sin(a),R*rnd.uniform(.6,1.05),.05*s,.62,0,ok)
    if len(path)<5: continue
    w=s*.085; ribbon(L,tr,path,w,1,.007*s)
    for j in range(2,len(path)-2):
        if rnd.random()<.32:
            q,fq=path[j]; n=nrm(q,fq); t=unit(path[j+1][0]-q); a=rnd.choice((-1,1))*rnd.uniform(.7,1.4); b=walk(q,fq,t*np.cos(a)+np.cross(n,t)*np.sin(a),s*rnd.uniform(.12,.42),.045*s,.55,0,ok)
            if len(b)>3: ribbon(L,tr,b,w*.6,.85*(1-.4*j/len(path)),.008*s)
L.groups=[tr]; layers.append(L); print('L chest verts',len(L.v)); chest=c[0]
# ---- throat: the front of the neck, the jaw and the inside of the mouth
L=Layer('throat')
line={2:['spine1','neck0','neck1','head'],3:['spine2','neck0','neck1','neck2','head'],4:['spine1','neck','head']}[N]; line=np.array([H[k]*np.array([0,1,1]) for k in line]); jaw=H['jaw']*np.array([0,1,1])
seg=np.linalg.norm(np.diff(line,axis=0),axis=1); cum=np.r_[0,np.cumsum(seg)]; cand=np.where(np.array([d.startswith(('neck','head','jaw','snout','skull','spine','gills','wattle','upperw','lowerw','chestb')) for d in dom])&~fin)[0]
al=np.zeros(len(V)); jv=np.where(np.array([d.startswith('jaw') for d in dom]))[0]; tip=V[jv][V[jv][:,2].argmax()]*np.array([0,1,1]); mouth=jaw*.6+tip*.4; mr=np.linalg.norm(tip-jaw)*.75
for i in cand:
    p=V[i]*np.array([0,1,1]); best=None
    for k in range(len(seg)):
        u=np.clip((p-line[k])@(line[k+1]-line[k])/seg[k]**2,0,1); q=line[k]+u*(line[k+1]-line[k]); e=np.linalg.norm(p-q)
        if best is None or e<best[0]: best=(e,cum[k]+u*seg[k],unit(line[k+1]-line[k]))
    x=best[1]/cum[-1]; ax=best[2]; under=unit(np.cross(ax,[1,0,0])); under=under if under[1]-.8*under[2]<0 else -under; under=-under if N==4 and under[2]<0 else under
    face=NO[i]@under; al[i]=smooth(.2,.9,face)*smooth(*cfg((.25,.8),(.3,.85),(.42,.8)),x)*smooth(cfg(.5,.5,.5),cfg(.2,.2,.18),abs(V[i][0]))
    dm=np.linalg.norm(V[i]*np.array([.8,1,1])-mouth); al[i]=max(al[i],smooth(1.25,.35,dm/mr)*(1 if NO[i]@(mouth-V[i])>0 else .25))
remap=-np.ones(len(V),int); use=T[(al[T].max(1)>.02)&~fin[T].any(1)]
for j in np.unique(use): remap[j]=L.add(V[j]+NO[j]*.005*s,NO[j],UV[j],float(al[j]),m['bi'][j].tolist(),m['bw'][j].tolist())
L.ref=[int(j) for j in np.unique(use)]; L.push=.005*s; L.groups=[[tuple(remap[t]) for t in use]]; layers.append(L); print('L throat verts',len(L.v),'mouth',mouth.round(2),'r',mr.round(2))
# ---- plates: raised, keeled scutes over the back, flanks, thighs and tail
L=Layer('plates'); tr=[]; belly=cfg(-.15,-.2,-.35)
def armour(p,f):
    b=body(p,f); n=nrm(p,f); return not b.startswith(('foot','toe','hand','thumb','index','middle','ring','pinky','eye','jaw','head','snout','skull','gills','wattle','lower','nub')) and n[1]>belly and not (N==4 and n[2]>.5 and b.startswith(('spine','neck','pelvis')) and abs(p[0])<.45)
r0=s*cfg(.15,.15,.135); pts=spread(armour,r0*1.28,cfg(16000,16000,26000)); SKIN=8
for p,f in pts:
    n=nrm(p,f); g=flow(p,f); b=body(p,f); g=unit(g-n*(g@n)); 
    if not b.startswith(('tail','thigh','shin','upper')): g=unit(np.array([0,-.35,-1])-n*(np.array([0,-.35,-1])@n))
    e=np.cross(n,g); r=r0*rnd.uniform(.85,1.2); h=r*rnd.uniform(.17,.25)*cfg(1,1,1.7); a,bb,cc=ST[f]; J=np.linalg.lstsq(np.array([[(V[k]-V[a])@g,(V[k]-V[a])@e] for k in(bb,cc)])+1e-9,np.array([UV[k]-UV[a] for k in(bb,cc)]),rcond=None)[0]; J=J*min(1,1.2/max(1e-6,np.abs(J).max())) ; uvc=bary(p,f)@UV[ST[f]]
    def pt(x,y,z):
        q=near(p+g*x+e*y); q=(p,f) if q is None or np.linalg.norm(q[0]-p)>r*2.4 or nrm(*q)@n<-.1 else q; return q[0]+(n*.65+nrm(*q)*.35)*z,weights(*q)
    rings=[]
    for rad,z in ((1,-.012*s),(.86,h*.62),(.5,h*.95)):
        row=[]
        for k in range(SKIN):
            a_=2*np.pi*k/SKIN; j=1+.14*np.sin(k*2.4+p[0]*40+p[2]*23); x,y=np.cos(a_)*rad*1.4*r*j,np.sin(a_)*rad*.92*r*j; zz=z*(1+.95*(x/r) if rad<1 else 1); q,w=pt(x,y,zz); row.append((q,w,uvc+J.T@np.array([x,y])))
        rings.append(row)
    top,wt=pt(.35*r,0,h*1.5); idx=[]; cen=p-n*h*.6
    for row in rings: idx.append([L.add(q,unit(unit(q-cen)*.6+n*.4),uv,1,*w) for q,w,uv in row])
    ti=L.add(top,n,uvc+J.T@np.array([.35*r,0]),1,*wt)
    for u in range(2):
        for k in range(SKIN): k2=(k+1)%SKIN; A_,B_,C_,D_=idx[u][k],idx[u][k2],idx[u+1][k],idx[u+1][k2]; tr+=[(A_,B_,C_),(B_,D_,C_)]
    tr+=[(idx[2][k],idx[2][(k+1)%SKIN],ti) for k in range(SKIN)]
va=np.array(L.v); tt=np.array(tr); fn=np.cross(va[tt[:,1]]-va[tt[:,0]],va[tt[:,2]]-va[tt[:,0]]); nn=np.array(L.n); fl=(fn*nn[tt[:,0]]).sum(1)<0; tt[fl]=tt[fl][:,::-1]; an=np.zeros_like(va); [np.add.at(an,tt[:,k],fn*np.where(fl,-1,1)[:,None]) for k in range(3)]; L.n=list(unit(an)); tr=[tuple(x) for x in tt]
L.groups=[tr]; layers.append(L); print('L plates',len(pts),'verts',len(L.v))
# ---- pack
out=bytearray(b'LOOK'+struct.pack('<ii',N,len(layers)))
for l in layers:
    k=len(l.v); out+=struct.pack('<B',len(l.name))+l.name.encode()+struct.pack('<Bi',int(l.ref is not None),k); al8=np.round(np.clip(np.array(l.a,float),0,1)*255).astype('u1').tobytes()
    if l.ref is not None: assert np.abs(V[l.ref]-np.array(l.v)).max()<.02; out+=struct.pack('<f',l.push)+np.array(l.ref,'<i4').tobytes()+al8
    else: out+=np.array(l.v,'<f4').tobytes()+np.clip(np.round(np.array(l.n)*127),-127,127).astype('i1').tobytes()+np.array(l.uv,'<f4').tobytes()+al8+np.array(l.bi,'u1').tobytes()+np.round(np.array(l.bw)*65535).astype('<u2').tobytes()
    out+=struct.pack('<i',len(l.groups))
    for g in l.groups: g=np.array(g,'<i4').reshape(-1); out+=struct.pack('<i',len(g))+g.tobytes()
out+=struct.pack('<i',len(tips))
for j in tips: b=int(m['bi'][j][m['bw'][j].argmax()]); out+=struct.pack('<i3f',b,*(V[j]-m['heads'][b]))
data=gzip.compress(bytes(out),9,mtime=0); open(A[2],'wb').write(data); print('L packed',len(data),'tips',len(tips))
