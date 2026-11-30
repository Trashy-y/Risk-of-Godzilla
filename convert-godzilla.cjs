const fs = require("node:fs");
const source = fs.readFileSync(process.argv[2]);
const faceCount = source.readUInt32LE(80);
if (source.length !== 84 + 50 * faceCount) throw Error("Unexpected binary STL size");
const cellWidth = Number(process.argv[4] || 0.23);
const cells = new Map();
const sums = [];
const indices = [];
const uniqueFaces = new Set();
for (let face = 0; face < faceCount; face++) {
  const offset = 84 + 50 * face;
  const corners = [];
  for (let i = 0; i < 3; i++) {
    const start = offset + 12 + i * 12;
    const p = [source.readFloatLE(start), source.readFloatLE(start + 4), source.readFloatLE(start + 8)];
    if (!p.every(Number.isFinite)) throw Error("Invalid coordinate");
    const key = p.map(v => Math.round(v / cellWidth)).join(",");
    let index = cells.get(key);
    if (index === undefined) {
      index = sums.length;
      cells.set(key, index);
      sums.push([...p, 1]);
    } else {
      const sum = sums[index];
      for (let axis = 0; axis < 3; axis++) sum[axis] += p[axis];
      sum[3]++;
    }
    corners.push(index);
  }
  if (corners[0] === corners[1] || corners[0] === corners[2] || corners[1] === corners[2]) continue;
  const key = [...corners].sort((a,b)=>a-b).join(",");
  if (uniqueFaces.has(key)) continue;
  uniqueFaces.add(key);
  // Orientation-preserving remap for Unity (x, z, -y).
  indices.push(corners[0], corners[1], corners[2]);
}
const links = new Map();
const vertices = [];
for (let n = 0; n < indices.length; n++) {
  const index = indices[n];
  if (!links.has(index)) {
    links.set(index, vertices.length);
    const [x,y,z,count] = sums[index];
    vertices.push([x/count,y/count,z/count]);
  }
  indices[n] = links.get(index);
}
const output = Buffer.alloc(12 + vertices.length*12 + indices.length*4);
output.write("RFM1",0);
output.writeInt32LE(vertices.length,4);
output.writeInt32LE(indices.length,8);
let offset = 12;
for (const p of vertices) for (const coordinate of p) { output.writeFloatLE(coordinate,offset); offset += 4; }
for (const index of indices) { output.writeInt32LE(index,offset); offset += 4; }
fs.writeFileSync(process.argv[3],output);
console.log({vertices:vertices.length,triangles:indices.length/3,bytes:output.length});
