const fs = require("node:fs");
const assert = require("node:assert/strict");

const output = process.argv[2];
if (!output) throw new Error("Usage: node build-riftmaw-model.cjs OUTPUT");

const add = (a, b) => a.map((v, i) => v + b[i]);
const sub = (a, b) => a.map((v, i) => v - b[i]);
const mul = (p, s) => p.map(v => v * s);
const dot = (a, b) => a.reduce((sum, v, i) => sum + v * b[i], 0);
const cross = (a, b) => [a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]];
const unit = p => mul(p, 1 / Math.max(1e-8, Math.hypot(...p)));
const clamp = (x, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, x));
const smooth = x => { x = clamp(x); return x*x*(3-2*x); };
const mix = (a, b, t) => a + (b-a)*t;
const pelvis = 0, skull = 1, jaw = 2, chest = 18;
const full = joint => () => [[joint, 1]];
const blend = (from, to, t) => [[from, 1-t], [to, t]];

// In this coordinate system Z is up and negative Y faces forward.
const joints = [
  [0,8,-23],[0,0,11],[0,-2.1,12.8],[0,19,-27],
  [-10,3,1],[10,3,1],[-9.1,10.2,-24],[9.1,10.2,-24],
  [1,33,-36],[3.2,49,-40],[8.5,68,-40.4],[16,83,-39],
  [-10.1,6,-35],[10.1,6,-35],[-10,10,-45.2],[10,10,-45.2],
  [-14,-.6,-7],[14,-.6,-7],[0,6,-8],
];
const parent = [-1,18,1,0,18,18,0,0,3,8,9,10,6,7,12,13,4,5,0];
const trunkWeights = (x, y, z) => blend(pelvis, chest, smooth((z+24)/22));
const neckWeights = (x, y, z) => blend(chest, skull, smooth((z-4)/11));

function oval(center, radius, weights, tilt = 0) {
  const [cx,cy,cz] = center, [rx,ry,rz] = radius;
  const c = Math.cos(tilt), s = Math.sin(tilt), scale = Math.min(rx,ry,rz);
  return { weights, distance(x,y,z) {
    const dy = y-cy, dz = z-cz, qx = (x-cx)/rx, qy = (dy*c+dz*s)/ry, qz = (-dy*s+dz*c)/rz;
    return (Math.sqrt(qx*qx+qy*qy+qz*qz)-1)*scale;
  }};
}

function taper(start, end, a, b, weights, vertical = 1) {
  const dx = end[0]-start[0], dy = end[1]-start[1], dz = (end[2]-start[2])/vertical;
  const denom = dx*dx+dy*dy+dz*dz;
  function along(x,y,z) {
    return clamp(((x-start[0])*dx+(y-start[1])*dy+(z-start[2])*dz/vertical)/denom);
  }
  return { weights(x,y,z) { return weights(along(x,y,z),x,y,z); }, distance(x,y,z) {
    const qx=x-start[0], qy=y-start[1], qz=(z-start[2])/vertical;
    const t=clamp((qx*dx+qy*dy+qz*dz)/denom);
    const ex=qx-t*dx, ey=qy-t*dy, ez=qz-t*dz;
    return Math.sqrt(ex*ex+ey*ey+ez*ez)-mix(a,b,smooth(t));
  }};
}

const skin = [
  oval([0,9,-23],[12.7,12.2,12.8],trunkWeights,.12),
  oval([0,5,-13],[13.1,12.5,15.1],trunkWeights,.15),
  oval([0,5,-3.5],[12.5,11.4,11.6],trunkWeights,.13),
  oval([0,9,3],[8.5,9.4,8.3],neckWeights,.38),
  taper([0,5,1],[0,-1,12],8,5.7,t=>blend(chest,skull,smooth(t)),1.14),
  oval([0,-3.5,15.3],[6.5,8.4,5.4],full(skull),.12),
  oval([0,-10.9,15.8],[4.9,6.25,2.25],full(skull),.05),
];
for (const side of [-1, 1]) {
  const [shoulder, elbow, hip, knee, ankle] = side < 0 ? [4,16,6,12,14] : [5,17,7,13,15];
  skin.push(
    oval([side*4.5,-5,17.4],[2.25,4.2,1.45],full(skull),.2),
    taper(joints[shoulder],joints[elbow],4.05,2.65,(t)=>blend(shoulder,elbow,smooth((t-.46)/.54)),1.12),
    taper(joints[elbow],[side*15.05,-4.75,-13.9],2.75,1.95,full(elbow),1.05),
    oval([side*15.05,-5.6,-14.5],[2.23,2.35,2.7],full(elbow),-.2),
    oval([side*10.35,9.3,-29.0],[6.6,7.9,10],full(hip),.3),
    taper(joints[hip],joints[knee],6.3,4.25,t=>blend(hip,knee,smooth((t-.47)/.53)),1.04),
    taper(joints[knee],joints[ankle],4.9,3.4,t=>blend(knee,ankle,smooth((t-.56)/.44)),1.04),
    oval([side*10.15,6.6,-47.85],[4.35,6.05,3.65],full(ankle),.06),
  );
  for (let digit=0; digit<3; digit++) {
    const x=side*(7.8+2.02*digit), y=1.9+.67*Math.abs(digit-1);
    skin.push(oval([x,y,-48.15],[1.3,4.2,2.05],full(ankle),.05));
  }
}
const tailNodes = [
  {id:pelvis,p:[0,12,-23],r:9.0}, ...[3,8,9,10,11].map((id,i)=>({id,p:joints[id],r:[8.4,6.45,4.7,3.0,1.68][i]})),
  {id:11,p:[23,98,-34.5],r:.53},
];
for(let i=1;i<tailNodes.length;i++){
  const a=tailNodes[i-1],b=tailNodes[i];
  skin.push(taper(a.p,b.p,a.r,b.r,t=>blend(a.id,b.id,smooth(t)),.84));
}

const vertices=[], triangles=[[],[]], zones=[];
function vertex(point, weights, paint=0) {
  const sums=new Map();
  for(const [joint,w] of weights) sums.set(joint,(sums.get(joint)||0)+w);
  const ranked=[...sums].filter(([,w])=>w>1e-6).sort((a,b)=>b[1]-a[1]).slice(0,4);
  const total=ranked.reduce((sum,[,w])=>sum+w,0);
  assert(total>0);
  const normalized = ranked.map(([id,w])=>[id,w/total]);
  while(normalized.length<4) normalized.push([0,0]);
  vertices.push({point,weights:normalized,paint});
  return vertices.length-1;
}
function face(group,a,b,c) {
  if(a!==b && b!==c && a!==c) triangles[group].push(a,b,c);
}
const smin=(a,b,k)=>{
  const h=Math.max(0,k-Math.abs(a-b))/k;
  return Math.min(a,b)-h*h*k*.25;
};
function surface(name, shapes, group, paint, bounds, step, blendWidth, relief) {
  const [lo,hi] = bounds, sizes=lo.map((v,i)=>Math.ceil((hi[i]-v)/step)+1);
  const [nx,ny,nz]=sizes, row=nx*ny;
  const field = new Float32Array(row*nz), cells=new Int32Array(row*nz).fill(-1);
  const index=(x,y,z)=>x+y*nx+z*row;
  const offsets=[0,1,nx,nx+1,row,row+1,row+nx,row+nx+1];
  const edges=[[0,1],[0,2],[0,4],[1,3],[1,5],[2,3],[2,6],[3,7],[4,5],[4,6],[5,7],[6,7]];
  function density(x,y,z){
    let result=1000;
    for(const shape of shapes) result=smin(result,shape.distance(x,y,z),blendWidth);
    return result;
  }
  for(let z=0;z<nz;z++) for(let y=0;y<ny;y++) for(let x=0;x<nx;x++){
    const pz=lo[2]+z*step;
    field[index(x,y,z)]=Math.max(density(lo[0]+x*step,lo[1]+y*step,pz), -51.30-pz);
  }
  for(let z=0;z<nz-1;z++) for(let y=0;y<ny-1;y++) for(let x=0;x<nx-1;x++){
    const i=index(x,y,z);
    const first=field[i]<0;
    if(offsets.every(k=>(field[i+k]<0)===first)) continue;
    const p=[0,0,0];
    let count=0;
    for(const [a,b] of edges){
      const av=field[i+offsets[a]],bv=field[i+offsets[b]];
      if((av<0)===(bv<0)) continue;
      const t=av/(av-bv);
      p[0]+=mix(a&1,b&1,t); p[1]+=mix((a>>1)&1,(b>>1)&1,t); p[2]+=mix(a>>2,b>>2,t);
      count++;
    }
    const point=p.map((v,k)=>lo[k]+(v/count+[x,y,z][k])*step);
    const distances=shapes.map(s=>s.distance(...point));
    const nearest=Math.min(...distances);
    const weights=[];
    for(let j=0;j<shapes.length;j++){
      const amount=1-smooth((distances[j]-nearest)/(blendWidth*1.8));
      if(amount>0) for(const [joint,w] of shapes[j].weights(...point)) weights.push([joint,w*amount]);
    }
    if(relief && point[2]>-50.8){
      const [px,py,pz]=point;
      const offset=.29;
      const n=unit([density(px+offset,py,pz)-density(px-offset,py,pz),
        density(px,py+offset,pz)-density(px,py-offset,pz),density(px,py,pz+offset)-density(px,py,pz-offset)]);
      const amount=skinRelief(px,py,pz)*relief;
      for(let k=0;k<3;k++) point[k]+=n[k]*amount;
    }
    cells[i]=vertex(point,weights,paint);
  }
  const firstFace=triangles[group].length;
  for(let z=1;z<nz-1;z++) for(let y=1;y<ny-1;y++) for(let x=1;x<nx-1;x++){
    const i=index(x,y,z);
    if(cells[i]<0) continue;
    const inside=field[i]<0;
    for(const [along,a,b] of [[1,nx,row],[nx,row,1],[row,1,nx]]){
      if((field[i+along]<0)===inside) continue;
      const quad=[cells[i],cells[i-a],cells[i-a-b],cells[i-b]];
      if(quad.some(v=>v<0)) throw new Error("Surface exceeds build volume: "+name);
      const [v0,v1,v2,v3]=quad;
      if(inside){face(group,v0,v1,v2);face(group,v0,v2,v3);}
      else {face(group,v0,v2,v1);face(group,v0,v3,v2);}
    }
  }
  zones.push([name,(triangles[group].length-firstFace)/3]);
}

function hash(x,y,z){
  let h=Math.imul(x,374761393)+Math.imul(y,668265263)+Math.imul(z,1442695041)|0;
  h=Math.imul(h^(h>>>13),1274126177);
  return ((h^(h>>>16))>>>0)/4294967295;
}
function noise(x,y,z){
  const ix=Math.floor(x),iy=Math.floor(y),iz=Math.floor(z);
  const ax=smooth(x-ix),ay=smooth(y-iy),az=smooth(z-iz);
  return mix(mix(mix(hash(ix,iy,iz),hash(ix+1,iy,iz),ax),mix(hash(ix,iy+1,iz),hash(ix+1,iy+1,iz),ax),ay),
    mix(mix(hash(ix,iy,iz+1),hash(ix+1,iy,iz+1),ax),mix(hash(ix,iy+1,iz+1),hash(ix+1,iy+1,iz+1),ax),ay),az);
}
function skinRelief(x,y,z){
  const broad=noise(x*.20,y*.21,z*.17)-.5;
  const fine=noise(x*.74+10,y*.62,z*.83)-.5;
  const folded=Math.sin(z*1.54 + x*.47 + y*.45 + broad*5.4)*(.15+.18*broad);
  const face=z>11&&y<3?.52:1;
  const sx=x*.48, sy=y*.54, sz=z*.70;
  const cx=Math.floor(sx),cy=Math.floor(sy),cz=Math.floor(sz);
  let first=Infinity, next=Infinity;
  for(let iz=cz-1;iz<=cz+1;iz++)for(let iy=cy-1;iy<=cy+1;iy++)for(let ix=cx-1;ix<=cx+1;ix++){
    const dx=ix+.14+.72*hash(ix,iy,iz)-sx;
    const dy=iy+.14+.72*hash(ix+89,iy,iz)-sy;
    const dz=iz+.14+.72*hash(ix,iy+53,iz)-sz;
    const d=dx*dx+dy*dy+dz*dz;
    if(d<first){next=first;first=d;}
    else if(d<next)next=d;
  }
  const grain=smooth((next-first)*3.3)-.5;
  return (broad*.52+fine*.31+folded+grain*.59)*face;
}

surface("Body",skin,0,0,[[-23,-22,-54],[30,103,25]],.59,2.3,1);
surface("Lower jaw",[
  oval([0,-7.4,11.8],[4.45,7,1.85],full(jaw),.19),
  oval([0,-1.1,11.7],[4.7,3.6,2.0],full(jaw),-.12)
],0,0,[[-6,-16,8],[6,4,15]],.34,1.3,.42);
surface("Mouth interior",[oval([0,-7.2,12.7],[3.7,5.0,1.0],full(jaw),.16)],0,3,
  [[-5,-13,10],[5,-1,15]],.44,.5,0);

function spike(group, paint, base, tip, width, depth, weights, sides=8, jagged=false){
  const axis=unit(sub(tip,base));
  const across=unit(cross(axis, Math.abs(axis[1])>.86 ? [1,0,0] : [0,1,0]));
  const around=cross(axis,across);
  const rings=[];
  const stages=jagged?[[0,.88],[.24,1],[.43,.73],[.54,.86],[.68,.44],[.78,.52],[.89,.19]]:
    [[0,1],[.39,.78],[.72,.40]];
  for(const [t,r] of stages){
    const ring=[];
    const center=add(base,mul(sub(tip,base),t));
    for(let i=0;i<sides;i++){
      const angle=i/sides*Math.PI*2;
      const irregular=jagged ? 1+(hash(i,Math.round(base[1]*2),0)-.5)*.57 : 1;
      const widthAtRing=r*irregular;
      const point=add(center,add(mul(across,Math.cos(angle)*width*widthAtRing),mul(around,Math.sin(angle)*depth*widthAtRing)));
      if(jagged && t>.2) point[2]+=(hash(i,Math.round(base[2]),Math.round(t*16))-.5)*.70;
      ring.push(vertex(point,weights,paint));
    }
    rings.push(ring);
  }
  const bottom=vertex(base,weights,paint), peak=vertex(tip,weights,paint);
  for(let i=0;i<sides;i++){
    const j=(i+1)%sides;
    face(group,bottom,rings[0][j],rings[0][i]);
    for(let k=1;k<rings.length;k++){
      face(group,rings[k-1][i],rings[k-1][j],rings[k][i]);
      face(group,rings[k-1][j],rings[k][j],rings[k][i]);
    }
    face(group,rings.at(-1)[i],rings.at(-1)[j],peak);
  }
}

const back=[
  [8,15,4.0],[10,11,4.9],[13.2,7.2,5.6],[15.2,3.2,6.7],[16.3,-1.6,8.15],[17.0,-7,8.55],[18.2,-12.3,7.6],
  [18.9,-17.4,6.8],[20.8,-22.3,5.9],[22.8,-26.2,5.0],
];
for(let i=0;i<back.length;i++){
  const [y,z,h]=back[i];
  const x=i%2===0?.28:-.24;
  const weight=trunkWeights(x,y,z);
  spike(1,0,[x,y-2.5,z-.45],[x+(.4*Math.sin(i*2)),y+h*.76,z+h*.66],1.2+h*.10,3.25,weight,10,true);
  if(i>0) for(const side of [-1,1]){
    const shift=4.3+(i>2?1.2:0), small=h*(.46+.07*(i%3));
    spike(1,0,[side*shift,y-3.4,z-1.8],[side*(shift+small*.52),y+small*.59,z+small*.42],
      1.45,1.8,weight,8,true);
  }
}
for(let i=2;i<tailNodes.length;i++){
  const a=tailNodes[i-1],b=tailNodes[i];
  for(let j=0;j<4;j++){
    const t=(j+.26)/4, p=a.p.map((coordinate,k)=>mix(coordinate,b.p[k],t)), r=mix(a.r,b.r,t);
    const h=Math.max(.85,r*.69)*(1+(j%2)*.13);
    const wt=blend(a.id,b.id,smooth(t));
    spike(1,0,[p[0],p[1],p[2]+r*.63],[p[0]+.27,p[1]+h*.58,p[2]+r*.8+h],
      .48+h*.28,.68+h*.23,wt,7,true);
  }
}
for(const side of [-1,1]){
  const ankle=side<0?14:15, elbow=side<0?16:17;
  for(let digit=0;digit<3;digit++){
    const x=side*(7.8+2.02*digit), y=1.9+.67*Math.abs(digit-1);
    spike(0,1,[x,y-2.2,-48.9],[x+side*.16,y-4.65,-50.65],.83,.88,[[ankle,1]]);
    const handX=side*(13.9+digit*.83);
    spike(0,1,[handX,-6.42,-15.4],[handX-side*.35,-7.45,-18+.48*Math.abs(digit-1)],.49,.55,[[elbow,1]]);
  }
  for(let tooth=0;tooth<7;tooth++){
    const y=-14.3+tooth*1.35, x=side*(3.25+tooth*.13);
    const z=13.95+tooth*.07;
    spike(0,1,[x,y,z],[x-side*.1,y+.15,z-(1.2-.075*tooth)],.28,.38,[[skull,1]],7);
    spike(0,1,[x*.88,y+.3,12.85+tooth*.12],[x*.9,y+.54,13.48+tooth*.08],.23,.29,[[jaw,1]],7);
  }
  const eye=[side*6.02,-6.3,16.35];
  const pupil=[side*6.31,-6.52,16.34];
  surface("Eye",[oval(eye,[.42,.83,.49],full(skull))],0,2,
    [sub(eye,[.7,1.1,.8]),add(eye,[.7,1.1,.8])],.15,.25,0);
  surface("Pupil",[oval(pupil,[.19,.23,.39],full(skull))],0,3,
    [sub(pupil,[.45,.45,.65]),add(pupil,[.45,.45,.65])],.11,.2,0);
}

for(const side of [-1,1]){
  const ankle=side<0?14:15;
  const sole=vertices.filter(({point:[x,y,z]})=>x*side>5&&x*side<15&&y<15&&z < -49.5);
  assert(sole.length>80,"Missing foot geometry");
  for(const {weights} of sole)
    assert(weights[0][0]===ankle && weights[0][1]>.85,"Sole must follow its own ankle");
}
for(const [region,indices] of triangles.entries()){
  const edgeUses=new Map();
  for(let t=0;t<indices.length;t+=3) for(let j=0;j<3;j++){
    const a=indices[t+j],b=indices[t+(j+1)%3];
    const key=Math.min(a,b)*vertices.length+Math.max(a,b);
    edgeUses.set(key,(edgeUses.get(key)||0)+1);
  }
  // Surface-net ambiguities can share an edge between four triangles in a single cell,
  // but a boundary edge indicates a lost face or a volume clipped at its edge.
  assert([...edgeUses.values()].every(n=>n===2 || n===4),"Open render mesh group "+region);
}
const header=24, jointBytes=16, vertexBytes=24;
const data=Buffer.alloc(header+joints.length*jointBytes+vertices.length*vertexBytes+
  (triangles[0].length+triangles[1].length)*4);
data.write("RFM2");
data.writeUInt32LE(joints.length,4);
data.writeUInt32LE(vertices.length,8);
data.writeUInt32LE(triangles[0].length,12);
data.writeUInt32LE(triangles[1].length,16);
data.writeFloatLE(-51.3,20);
let offset=header;
for(const [i,p] of joints.entries()){
  for(let axis=0;axis<3;axis++) data.writeFloatLE(p[axis],offset+axis*4);
  data.writeInt32LE(parent[i],offset+12);
  offset+=jointBytes;
}
for(const {point,weights,paint} of vertices){
  point.forEach((value,d)=>data.writeFloatLE(value,offset+4*d));
  for(let j=0;j<4;j++){
    data.writeUInt8(weights[j][0],offset+12+j);
    data.writeUInt8(j===0 ? 255-weights.slice(1).reduce((n,[,w])=>n+Math.floor(w*255),0) :
      Math.floor(weights[j][1]*255),offset+16+j);
  }
  data.writeUInt8(paint,offset+20);
  offset+=vertexBytes;
}
for(const indices of triangles) for(const index of indices){
  data.writeUInt32LE(index,offset);
  offset+=4;
}
assert.equal(offset,data.length);
fs.writeFileSync(output,data);
console.log({vertices:vertices.length,body:triangles[0].length/3,plates:triangles[1].length/3,zones});
