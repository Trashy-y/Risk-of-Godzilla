"""Reads Shin/FormN.bytes (bones, mesh, textures) inside Blender. Used by make_shin_looks.py."""
import gzip,struct,io,numpy as np
def load(repo,n):
    b=gzip.open(f"{repo}/Shin/Form{n}.bytes").read(); p=8; o={}
    def u(f):
        nonlocal p; v=struct.unpack_from('<'+f,b,p); p+=struct.calcsize('<'+f); return v if len(v)>1 else v[0]
    k=u('i'); names=[];par=[];heads=[]
    for _ in range(k):
        l=b[p];p+=1;names.append(b[p:p+l].decode());p+=l;par.append(u('i'));heads.append(u('3f'))
    nv,nc=u('2i')
    def a(t,c,s):
        nonlocal p; r=np.frombuffer(b,t,c,p); p+=r.nbytes; return r.reshape(s)
    o.update(names=names,parents=par,heads=np.array(heads),v=a('<f4',nv*3,(-1,3)).astype(float),n=a('i1',nv*3,(-1,3)).astype(float),uv=a('<f4',nv*2,(-1,2)).astype(float),bi=a('u1',nv*4,(-1,4)),bw=a('<u2',nv*4,(-1,4))/65535.,t=a('<i4',nc,(-1,3)))
    o['n']/=np.maximum(1e-9,np.linalg.norm(o['n'],axis=1,keepdims=True))
    for key in('skin','glow'):
        l=u('i'); o[key]=picture(b[p:p+l]) if l else None; p+=l
    return o
def picture(data):
    import bpy,tempfile,os
    f=tempfile.mktemp('.jpg'); open(f,'wb').write(data); im=bpy.data.images.load(f); w,h=im.size; a=np.empty(w*h*4,np.float32); im.pixels.foreach_get(a); os.remove(f); return a.reshape(h,w,4)[...,:3].copy()   # row 0 is the bottom
