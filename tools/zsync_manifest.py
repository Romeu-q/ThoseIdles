# Gera ThoseIdles.exe.zsync: hashes por bloco para a atualização por diferença (DeltaUpdate.cs).
import sys, hashlib, struct
BS = 16384
src, dst = sys.argv[1], sys.argv[2]
data = open(src, 'rb').read()
n = (len(data) + BS - 1) // BS
out = bytearray(b'TIZS1')
out += struct.pack('<iq', BS, len(data)) + hashlib.sha256(data).digest() + struct.pack('<i', n)
for i in range(n):
    blk = data[i*BS:(i+1)*BS]
    a = b = 0
    L = len(blk)
    for k, x in enumerate(blk):
        a += x; b += (L - k) * x
    out += struct.pack('<I', (a & 0xffff) | ((b & 0xffff) << 16)) + hashlib.sha256(blk).digest()[:8]
open(dst, 'wb').write(out)
print(n, 'blocos', len(out), 'bytes')
