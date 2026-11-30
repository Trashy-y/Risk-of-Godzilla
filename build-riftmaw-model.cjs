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
  [0,9,-23],[0,1,11.4],[0,-1.05,13.05],[0,20,-27],
  [-9.1,3.2,.3],[9.1,3.2,.3],[-9.2,10.2,-24],[9.2,10.2,-24],
  [2,39,-38.4],[12,58,-43],[33,65.5,-42.8],[48.4,52,-44],
  [-10.2,6.6,-35],[10.2,6.6,-35],[-10,10,-45.1],[10,10,-45.1],
  [-13.6,2,-8.8],[13.6,2,-8.8],[0,7,-8],
  [5.1,49,-42.4],[21.5,63.5,-43.1],[42.2,62.4,-42.9],
  [46.7,43.9,-44.9],[38.0,34.4,-45.05],[28.9,29.0,-45.3],
];
const parent = [-1,18,1,0,18,18,0,0,3,19,20,21,6,7,12,13,4,5,0,8,9,10,11,22,23];
const trunkWeights = (x, y, z) => blend(pelvis, chest, smooth((z+24)/22));
const neckWeights = (x, y, z) => blend(chest, skull, smooth((z-4)/11));

function oval(center, radius, weights, tilt = 0, squaredProfile = false) {
  const [cx,cy,cz] = center, [rx,ry,rz] = radius;
  const c = Math.cos(tilt), s = Math.sin(tilt), scale = Math.min(rx,ry,rz);
  return { weights, distance(x,y,z) {
    const dy = y-cy, dz = z-cz, qx = (x-cx)/rx, qy = (dy*c+dz*s)/ry, qz = (-dy*s+dz*c)/rz;
    const x2=qx*qx,y2=qy*qy,z2=qz*qz;
    const extent=squaredProfile ? Math.sqrt(Math.sqrt(x2*x2+y2*y2+z2*z2)) : Math.sqrt(x2+y2+z2);
    return (extent-1)*scale;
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

const upperHead = [
  oval([0,-2.05,16.70],[4.48,5.95,4.15],full(skull),.07,true),
  oval([0,-7.15,16.75],[4.25,5.04,3.02],full(skull),.20),
  oval([0,-12.4,15.73],[3.10,3.11,1.83],full(skull),.10,true),
  oval([0,-9.65,17.18],[2.77,3.95,1.52],full(skull),.21),
  oval([0,-6.22,14.66],[3.89,5.61,1.33],full(skull),.20),
];
const lowerHead = [
  oval([0,-2.15,12.53],[4.16,3.85,2.42],full(jaw),.28),
  oval([0,-6.87,11.76],[3.45,5.76,1.63],full(jaw),.43),
  oval([0,-10.84,10.06],[2.48,2.30,1.44],full(jaw),.20,true),
];
const eyeSockets=[];
for(const side of [-1,1]){
  const x=n=>side*n;
  upperHead.push(
    taper([x(3.95),-3.9,18.16],[x(2.73),-10.55,16.97],1.38,.72,full(skull),.74),
    oval([x(4.15),-3.65,14.94],[1.31,4.16,1.64],full(skull),-.29),
    oval([x(3.11),-9.72,14.91],[.88,3.25,1.22],full(skull),.14),
    oval([x(3.86),1.22,15.72],[1.20,2.94,2.28],full(skull),-.41),
  );
  lowerHead.push(oval([x(2.04),-7.4,11.87],[.94,4.65,.97],full(jaw),.40));
  eyeSockets.push(
    oval([x(4.78),-6.99,16.61],[.81,2.06,1.06],full(skull),.11),
    oval([x(2.47),-14.54,16.89],[.58,.74,.37],full(skull),.31)
  );
}
const skin = [
  oval([0,10.7,-22.6],[12.3,10.9,13.7],trunkWeights,.06),
  oval([0,8.9,-12.7],[11.6,10.35,14.7],trunkWeights,.08),
  oval([0,6.9,-3.3],[10.5,11.35,11.9],trunkWeights,.18),
  oval([0,9.8,3],[8.65,9.4,8.8],neckWeights,.43),
  taper([0,4.6,2],[0,-.3,12.2],7.7,5.6,t=>blend(chest,skull,smooth(t)),1.13),
  {distance:(x,y,z)=>shapeField(upperHead,x,y,z,.77),weights:full(skull)},
];
for (const side of [-1, 1]) {
  const [shoulder, elbow, hip, knee, ankle] = side < 0 ? [4,16,6,12,14] : [5,17,7,13,15];
  skin.push(
    oval([side*3.56,-6.35,17.93],[2.04,3.55,1.18],full(skull),.32),
    taper(joints[shoulder],joints[elbow],3.65,2.52,t=>blend(shoulder,elbow,smooth((t-.42)/.58)),1.12),
    taper(joints[elbow],[side*14.9,-.65,-14.4],2.56,1.72,full(elbow),1.05),
    oval([side*14.9,-1.55,-15.2],[1.99,1.97,2.53],full(elbow),-.23),
    oval([side*10.15,9.15,-28.8],[6.45,8.4,10.5],full(hip),.27),
    taper(joints[hip],joints[knee],6.15,4.86,t=>blend(hip,knee,smooth((t-.44)/.56)),1.04),
    taper(joints[knee],joints[ankle],5.05,3.90,t=>blend(knee,ankle,smooth((t-.53)/.47)),1.04),
    oval([side*10.15,6.6,-47.8],[4.55,5.8,3.69],full(ankle),.06),
  );
  for (let digit=0; digit<3; digit++) {
    const x=side*(7.35+2.8*digit), y=1.15+.86*Math.abs(digit-1);
    skin.push(oval([x,y,-48.4],[1.30,3.8,2.08],full(ankle),.05));
  }
}
const tailNodes = [
  {p:[0,13,-23],r:9.1,w:[[pelvis,1]]},
  {p:joints[3],r:8.5,w:[[3,1]]},
  {p:[0.8,29,-33],r:7.4,w:blend(3,8,.42)},
  {p:joints[8],r:6.6,w:[[8,1]]},
  {p:joints[19],r:5.65,w:[[19,1]]},
  {p:joints[9],r:4.96,w:[[9,1]]},
  {p:joints[20],r:4.10,w:[[20,1]]},
  {p:joints[10],r:3.25,w:[[10,1]]},
  {p:joints[21],r:2.78,w:[[21,1]]},
  {p:joints[11],r:2.12,w:[[11,1]]},
  {p:joints[22],r:1.46,w:[[22,1]]},
  {p:joints[23],r:.91,w:[[23,1]]},
  {p:joints[24],r:.49,w:[[24,1]]},
  {p:[25.5,20.9,-45.1],r:.14,w:[[24,1]]}
];
const blendWeights = (a,b,t) => [...a.map(([id,w])=>[id,w*(1-t)]),...b.map(([id,w])=>[id,w*t])];
const tailVolume = [];
for(let i=1;i<tailNodes.length;i++){
  const a=tailNodes[i-1],b=tailNodes[i];
  tailVolume.push(taper(a.p,b.p,a.r,b.r,t=>blendWeights(a.w,b.w,t),.87));
}
skin.push({
  distance(x,y,z){let nearest=Infinity;for(const part of tailVolume)nearest=Math.min(nearest,part.distance(x,y,z));return nearest;},
  weights(x,y,z){
    let nearest=Infinity, segment;
    for(const part of tailVolume){
      const d=part.distance(x,y,z);
      if(d<nearest){nearest=d;segment=part;}
    }
    return segment.weights(x,y,z);
  }
});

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
function shapeField(shapes, x, y, z, blendWidth) {
  let result=1000;
  for(const shape of shapes) result=smin(result,shape.distance(x,y,z),blendWidth);
  return result;
}
function surface(name, shapes, group, paint, bounds, step, blendWidth, relief, cuts=[]) {
  const [lo,hi] = bounds, sizes=lo.map((v,i)=>Math.ceil((hi[i]-v)/step)+1);
  const [nx,ny,nz]=sizes, row=nx*ny;
  const field = new Float32Array(row*nz), cells=new Int32Array(row*nz).fill(-1);
  const index=(x,y,z)=>x+y*nx+z*row;
  const offsets=[0,1,nx,nx+1,row,row+1,row+nx,row+nx+1];
  const edges=[[0,1],[0,2],[0,4],[1,3],[1,5],[2,3],[2,6],[3,7],[4,5],[4,6],[5,7],[6,7]];
  function density(x,y,z){
    let result=shapeField(shapes,x,y,z,blendWidth);
    if(z>14 && y< -3)
      for(const cut of cuts) result=-smin(-result,cut.distance(x,y,z),.21);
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
  const front=smooth((6-y)/10), center=smooth((13-Math.abs(x))/6);
  const throat=front*center*smooth((z+4)/10);
  const belly=front*center*smooth((z+29)/7)*smooth((3-z)/7);
  const shin=smooth((-30-z)/12)*smooth((z+48)/5)*smooth((Math.abs(x)-3)/4)*smooth((22-y)/9);
  const foldPhase = z*(1.10+.17*shin)+Math.abs(x)*(.42+.19*throat)+broad*2.55+y*.14;
  const ridge = Math.pow(.5+.5*Math.cos(foldPhase), 2.4)-.36;
  const folded=ridge*(.53*throat+.77*belly+.55*shin);
  const facial=z>11&&y<3?.39:1;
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
  const rough=(.40+.27*shin+.15*(1-belly))*(1-.27*center*front);
  return (broad*.29+fine*.23+folded+grain*rough)*facial;
}

surface("Body",skin,0,0,[[-22,-20,-54],[56,75,25]],.47,1.85,1,eyeSockets);
surface("Lower jaw",lowerHead,0,0,[[-6,-15,7],[6,5,17]],.28,.92,.30);
surface("Mouth interior",[oval([0,-6.77,12.77],[2.30,4.69,.56],full(jaw),.43)],0,3,
  [[-5,-13,8],[5,0,16]],.31,.5,0);
surface("Tongue",[oval([0,-8.52,12.94],[1.21,3.47,.68],full(jaw),.52)],0,4,
  [[-3,-13,8],[3,-3,16]],.22,.5,0);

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
  [7.7,15.6,4.0],[9.8,13.1,5.05],[12.4,10.1,6.3],[15.8,6.3,7.8],[18.2,2.4,8.35],
  [19.8,-2.2,10.0],[20.7,-7.5,11.1],[21.5,-12.9,10.25],[22.0,-18.5,8.8],
  [23.3,-23.3,6.55],[25.2,-27.4,5.2],
];
for(let i=0;i<back.length;i++){
  const [y,z,h]=back[i];
  const x=i%2===0?.28:-.24;
  const weight=trunkWeights(x,y,z);
  spike(1,0,[x,y-3.0,z-.6],[x+.48*Math.sin(i*2),y+h*.76,z+h*.86],1.08+h*.105,
    2.65+h*.12,weight,10,true);
  if(i>0) for(const side of [-1,1]){
    const shift=3.4+(i>2?1.7:0), small=h*(.51+.055*(i%3));
    spike(1,0,[side*shift,y-4.15,z-1.8],[side*(shift+small*.54),y+small*.49,z+small*.62],
      1.24,1.82,weight,8,true);
  }
}
for(let i=4;i<tailNodes.length-1;i++){
  const a=tailNodes[i-1],b=tailNodes[i];
  const direction=unit(sub(b.p,a.p)), across=unit(cross(direction,[0,0,1]));
  const count=Math.max(1,Math.round(Math.hypot(...sub(b.p,a.p))/Math.max(1.5,2.3+1.1*a.r/5)));
  for(let j=0;j<count;j++){
    const t=(j+.26)/count, p=a.p.map((coordinate,k)=>mix(coordinate,b.p[k],t)), r=mix(a.r,b.r,t);
    const h=Math.max(.28,r*.63)*(1+(j%2)*.16), along=mul(direction,h*.63);
    const wt=blendWeights(a.w,b.w,t);
    spike(1,0,add(p,[0,0,r*.64]),add(add(p,along),[0,0,r*.81+h]),
      .23+h*.27,.38+h*.35,wt,7,true);
    if(r>2.7 && j%2===0) for(const side of [-1,1]){
      const root=add(add(p,mul(across,side*r*.57)),[0,0,r*.44]);
      const tip=add(add(root,mul(across,side*h*.58)),add(mul(along,.57),[0,0,h*.66]));
      spike(1,0,root,tip,.25+h*.17,.4+h*.19,wt,7,true);
    }
  }
}
function toothAt(x,y,upper,length){
  const direction=upper?1:-1;
  const shapes=upper?upperHead:lowerHead;
  const start=upper?12.25:15.1;
  const smoothing=upper?.77:.92;
  for(let step=0;step<34;step++){
    const z=start+step*.11*direction;
    if(shapeField(shapes,x,y,z,smoothing)>-.085)continue;
    spike(0,1,[x,y,z+.13*direction],[x*.97,y+.19,z-length*direction],
      .18,.24,[[upper?skull:jaw,1]],7);
    return;
  }
}
for(const side of [-1,1]){
  const ankle=side<0?14:15, elbow=side<0?16:17;
  for(let digit=0;digit<3;digit++){
    const x=side*(7.35+2.8*digit), y=1.15+.86*Math.abs(digit-1);
    spike(0,1,[x,y-2.2,-48.9],[x+side*.26,y-4.33,-50.65],.91,.95,[[ankle,1]]);
    const handX=side*(13.9+digit*.83);
    spike(0,1,[handX,-2.45,-16.4],[handX-side*.34,-3.2,-19+.47*Math.abs(digit-1)],.48,.52,[[elbow,1]]);
  }
  for(let tooth=0;tooth<8;tooth++){
    const y=-13.55+tooth*1.13, x=side*(2.52+tooth*.135);
    toothAt(x,y,true,.55+.34*Math.sin(tooth*.61+.45));
    if(tooth>0)toothAt(x*.84,y+.20,false,.49+.18*Math.sin(tooth*.74));
  }
  toothAt(side*.85,-14.83,true,.49);
  toothAt(side*1.75,-14.49,true,.52);
  toothAt(side*.84,-12.49,false,.44);
  const eye=[side*4.75,-7.05,16.62];
  const pupil=[side*5.005,-7.26,16.60];
  const nostril=[side*2.45,-14.42,16.68];
  surface("Eye",[oval(eye,[.32,.67,.38],full(skull))],0,2,
    [sub(eye,[.7,1.1,.8]),add(eye,[.7,1.1,.8])],.15,.25,0);
  surface("Pupil",[oval(pupil,[.11,.15,.28],full(skull))],0,3,
    [sub(pupil,[.45,.45,.65]),add(pupil,[.45,.45,.65])],.11,.2,0);
  surface("Nostril",[oval(nostril,[.27,.39,.13],full(skull),.24)],0,3,
    [sub(nostril,[.5,.7,.4]),add(nostril,[.5,.7,.4])],.10,.18,0);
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
