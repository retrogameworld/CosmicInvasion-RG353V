#!/usr/bin/env python3
# Generates stand-in libraries from the real libraries' export lists:
# every export returns 0 (integer, pointer and float return registers cleared),
# except the functions defined in the matching *_overrides.c.
# usage: stubgen.py <symbols.txt> <overrides.c> <arch: aarch64|x86_64> <out.S>
import re, sys
syms = [l.strip().split('@')[0] for l in open(sys.argv[1]) if l.strip() and not l.startswith('_')]
src = open(sys.argv[2]).read()
over = set(re.findall(r'^\s*EXPORT\s+[^(]*?\b(\w+)\s*\(', src, re.M))
over |= {'SteamAPI_ISteamClient_' + g for g in re.findall(r'\bGETI\((\w+)\)', src) if g != 'name'}
arch = sys.argv[3]
body = {'aarch64': 'mov x0, xzr\n\tmov x1, xzr\n\tmovi d0, #0\n\tmovi d1, #0\n\tret',
        'x86_64': 'xor %eax, %eax\n\txor %edx, %edx\n\tpxor %xmm0, %xmm0\n\tpxor %xmm1, %xmm1\n\tret'}[arch]
out = ['\t.text']
n = 0
for s in syms:
    if s in over: continue
    out += [f'\t.globl {s}', f'\t.type {s}, %function', f'\t.p2align 2', f'{s}:', f'\t{body}', f'\t.size {s}, .-{s}']
    n += 1
out.append('\t.section .note.GNU-stack,"",%progbits')
open(sys.argv[4], 'w').write('\n'.join(out) + '\n')
print(f'{n} zero stubs, {len(over)} overrides: {sorted(over)}')
