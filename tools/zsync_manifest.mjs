// Igual ao zsync_manifest.py, para PCs sem Python: node tools/zsync_manifest.mjs ThoseIdles.exe ThoseIdles.exe.zsync
import { readFileSync, writeFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
const BS = 16384, [src, dst] = process.argv.slice(2);
const sha = b => createHash('sha256').update(b).digest();
const data = readFileSync(src), n = Math.ceil(data.length / BS), out = Buffer.alloc(53 + n * 12);
out.write('TIZS1', 0, 'latin1'); out.writeInt32LE(BS, 5); out.writeBigInt64LE(BigInt(data.length), 9);
sha(data).copy(out, 17); out.writeInt32LE(n, 49);
for (let i = 0; i < n; i++) {
  const blk = data.subarray(i * BS, (i + 1) * BS);
  let a = 0, b = 0;
  for (let k = 0; k < blk.length; k++) { a += blk[k]; b = (b + (blk.length - k) * blk[k]) >>> 0; }
  out.writeUInt32LE(((a & 0xffff) | ((b & 0xffff) << 16)) >>> 0, 53 + i * 12);
  sha(blk).copy(out, 57 + i * 12, 0, 8);
}
writeFileSync(dst, out);
console.log(n, 'blocos', out.length, 'bytes');
