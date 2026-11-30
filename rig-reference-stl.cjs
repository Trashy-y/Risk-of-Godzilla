const assert = require("node:assert/strict");
const fs = require("node:fs");

const [input, output] = process.argv.slice(2);
assert(input && output, "Usage: node rig-reference-stl.cjs Godzilladdd.stl RiftmawModel.rfm");
const stl = fs.readFileSync(input);
const faceCount = stl.readUInt32LE(80);
assert.equal(stl.length, 84 + faceCount * 50, "Expected a binary STL");

// These coordinates are in STL space, with Z up and negative Y forward.
const joints = [
  [0, 7, -22], [.3, .7, 11.7], [.3, -2.4, 13], [0, 20, -27],
  [-9.5, 4, 1], [9.5, 4, 1], [-9.5, 8.8, -24], [10.5, 12.5, -24],
  [2, 38, -38.5], [11, 56, -43], [33, 65.5, -43], [48.8, 51, -44],
  [-9.7, 4.7, -34], [10.9, 8.7, -34], [-9.5, 8.4, -45.7], [10.4, 15, -46],
  [-13, 1, -9], [14, 1, -9], [0, 7, -8],
  [5.1, 48, -41.5], [21.5, 63.5, -43.1], [42, 62.4, -43],
  [48.6, 43.9, -44.7], [41.2, 36.5, -44.9], [34.6, 31.7, -45.1],
];
const parents = [-1, 18, 1, 0, 18, 18, 0, 0, 3, 19, 20, 21, 6, 7, 12, 13, 4, 5, 0, 8, 9, 10, 11, 22, 23];
const tail = [3, 8, 19, 9, 20, 10, 21, 11, 22, 23, 24];
const tip = [29.8, 28.8, -45.3];

function fade(start, end, value) {
  const t = Math.max(0, Math.min(1, (value - start) / (end - start)));
  return t * t * (3 - 2 * t);
}

function tailWeights(point, influence) {
  let nearest = Infinity;
  let segment = 0;
  let along = 0;
  for (let i = 0; i < tail.length; i++) {
    const start = joints[tail[i]];
    const end = joints[tail[i + 1]] ?? tip;
    const line = end.map((v, axis) => v - start[axis]);
    const delta = point.map((v, axis) => v - start[axis]);
    const lengthSquared = line.reduce((sum, v) => sum + v * v, 0);
    const t = Math.max(0, Math.min(1, delta.reduce((sum, v, axis) => sum + v * line[axis], 0) / lengthSquared));
    const distance = delta.reduce((sum, v, axis) => sum + (v - t * line[axis]) ** 2, 0);
    if (distance < nearest) {
      nearest = distance;
      segment = i;
      along = t;
    }
  }
  const next = tail[segment + 1];
  const bend = next === undefined ? 0 : fade(.12, .88, along);
  return [[tail[segment], influence * (1 - bend)], [next ?? 0, influence * bend]];
}

function weights(point) {
  const [x, y, z] = point;
  const ax = Math.abs(x - .3);
  const left = x < .3;
  const footBoundary = left ? 16.5 : 22;
  const lowerLeg = (1 - fade(-41, -34, z)) *
    fade(.8, 2.4, ax) * (1 - fade(16.7, 20, ax)) * (1 - fade(footBoundary, footBoundary + 2.5, y));
  const tailBase = fade(17 + 5 * fade(2, 9, ax), 30, y) * (1 - fade(-14, -2, z));
  const tailReturn = fade(19, 26, x) * fade(12, 23, y) * (1 - fade(-33, -27, z));
  const tailInfluence = Math.max(tailBase, tailReturn) * (1 - lowerLeg);

  const chest = fade(-21, -3, z);
  const head = fade(6.2, 13.4, z) * (1 - fade(9.1, 15, y));
  // The opening is already sculpted into the reference. Follow that gap to the jaw hinge.
  const mouthLine = 13.1 + Math.max(0, -y - 3.5) * .16;
  const jaw = (1 - fade(mouthLine - .7, mouthLine + .75, z)) *
    (1 - fade(-3.2, 2.7, y)) * fade(7.5, 10, z);
  const leg = Math.max(lowerLeg, (1 - fade(-31, -20, z)) * fade(1.5, 5, ax) *
    (1 - fade(footBoundary, footBoundary + 4, y)));
  const shin = 1 - fade(-40, -30, z);
  const foot = 1 - fade(-46, -41, z);
  const arm = fade(8.3, 13.7, ax) * fade(-23, -15.4, z) *
    (1 - fade(1.1, 7.2, z)) * (1 - fade(7, 12.5, y));
  const elbow = 1 - fade(-14, -6, z);
  const remaining = 1 - tailInfluence;
  const trunk = remaining * (1 - head) * (1 - leg) * (1 - arm);
  const influences = [
    [0, trunk * (1 - chest)], [18, trunk * chest * (1 - jaw)],
    [1, remaining * head * (1 - jaw)],
    [2, remaining * jaw * (head + (1 - head) * (1 - leg) * (1 - arm) * chest)],
    [left ? 6 : 7, remaining * (1 - head) * leg * (1 - shin) * (1 - foot)],
    [left ? 12 : 13, remaining * (1 - head) * leg * shin * (1 - foot)],
    [left ? 14 : 15, remaining * (1 - head) * leg * foot],
    [left ? 4 : 5, remaining * (1 - head) * (1 - leg) * arm * (1 - elbow)],
    [left ? 16 : 17, remaining * (1 - head) * (1 - leg) * arm * elbow],
  ];
  if (tailInfluence > 0)
    influences.push(...tailWeights(point, tailInfluence));
  return influences.filter(([, weight]) => weight > 1e-5).sort((a, b) => b[1] - a[1]).slice(0, 4);
}

function isDorsal([x, y, z]) {
  if (z > -27 && y > 12 + .44 * (16 - z) && Math.abs(x) < 9.2)
    return true;
  return y > 29 && z > -44 && z > -33 - Math.min(15, Math.max(0, y - 32)) * .64;
}

const byPosition = new Map();
const vertices = [];
const faces = [[], []];
let floor = Infinity;
const groupForFace = new Uint8Array(faceCount);
for (let face = 0; face < faceCount; face++) {
  const corners = [];
  const center = [0, 0, 0];
  for (let corner = 0; corner < 3; corner++) {
    const offset = 84 + face * 50 + 12 + corner * 12;
    // Merge only bit-identical coordinates. Every vertex and triangle is retained at its original position.
    const key = stl.toString("latin1", offset, offset + 12);
    let index = byPosition.get(key);
    if (index === undefined) {
      const point = [0, 4, 8].map(axis => stl.readFloatLE(offset + axis));
      assert(point.every(Number.isFinite), "Invalid STL coordinate");
      floor = Math.min(floor, point[2]);
      index = vertices.length;
      vertices.push({ point, offset });
      byPosition.set(key, index);
    }
    vertices[index].point.forEach((v, axis) => center[axis] += v / 3);
    corners.push(index);
  }
  const group = isDorsal(center) ? 1 : 0;
  groupForFace[face] = group;
  faces[group].push(...corners);
}

const data = Buffer.alloc(24 + joints.length * 16 + vertices.length * 24 + faceCount * 12);
data.write("RFM2");
data.writeUInt32LE(joints.length, 4);
data.writeUInt32LE(vertices.length, 8);
data.writeUInt32LE(faces[0].length, 12);
data.writeUInt32LE(faces[1].length, 16);
data.writeFloatLE(floor, 20);
let offset = 24;
for (const [i, joint] of joints.entries()) {
  joint.forEach((v, axis) => data.writeFloatLE(v, offset + axis * 4));
  data.writeInt32LE(parents[i], offset + 12);
  offset += 16;
}
const vertexStart = offset;
const counts = new Uint32Array(joints.length);
for (const { point, offset: sourceOffset } of vertices) {
  const influences = weights(point);
  assert(influences.length > 0, "Vertex has no bone weights");
  const total = influences.reduce((sum, [, weight]) => sum + weight, 0);
  stl.copy(data, offset, sourceOffset, sourceOffset + 12);
  let assigned = 0;
  for (const [i, [joint, weight]] of influences.entries()) {
    const quantized = Math.floor(255 * weight / total);
    data[offset + 12 + i] = joint;
    data[offset + 16 + i] = quantized;
    assigned += quantized;
  }
  data[offset + 16] += 255 - assigned;
  counts[influences[0][0]]++;
  offset += 24;
}
const faceStarts = [offset, offset + 4 * faces[0].length];
for (const group of faces)
  for (const index of group) {
    data.writeUInt32LE(index, offset);
    offset += 4;
  }
assert.equal(offset, data.length);

// Walk the STL in source order and check every output triangle corner against its original bytes.
for (let face = 0; face < faceCount; face++) {
  const group = groupForFace[face];
  for (let corner = 0; corner < 3; corner++) {
    const index = data.readUInt32LE(faceStarts[group]);
    faceStarts[group] += 4;
    const original = 84 + face * 50 + 12 + corner * 12;
    const rigged = vertexStart + index * 24;
    assert(stl.subarray(original, original + 12).equals(data.subarray(rigged, rigged + 12)),
      `Triangle ${face} or its winding changed`);
  }
}
for (const joint of [2, 14, 15, ...tail])
  assert(counts[joint] > 0, `Unweighted joint ${joint}`);
fs.writeFileSync(output, data);
console.log(`Verified all ${faceCount.toLocaleString()} triangles and their winding byte-for-byte. ${vertices.length.toLocaleString()} unique vertices.`);
