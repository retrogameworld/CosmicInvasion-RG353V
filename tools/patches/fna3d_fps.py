#!/usr/bin/env python3
# CI_FPS=1: FNA3D's OpenGL SwapBuffers logs frames per second (and the worst frame) every 2 s.
import sys, re
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'CI_FPS' in s:
    print('already patched'); sys.exit(0)
a = 'static OpenGLRenderer *pumpRenderer = NULL; /* CI-RG353V */\n'
assert a in s
s = s.replace(a, a + 'static int ciDraws = 0; static uint64_t ciSwapNs = 0;\n', 1)
for fn in ('OPENGL_DrawIndexedPrimitives', 'OPENGL_DrawInstancedPrimitives', 'OPENGL_DrawPrimitives'):
    m = re.search(r'\nstatic void ' + fn + r'\([^)]*\) \{\n', s)
    assert m, fn
    s = s[:m.end()] + '\tciDraws += 1;\n' + s[m.end():]
# time the swap itself
i = s.index('static void OPENGL_SwapBuffers(')
for old in ('\t\tSDL_GL_SwapWindow((SDL_Window*) overrideWindowHandle);\n',):
    j = s.index(old, i); s = s[:j] + '\t\t{ uint64_t ts = SDL_GetTicksNS(); SDL_GL_SwapWindow((SDL_Window*) overrideWindowHandle); ciSwapNs += SDL_GetTicksNS() - ts; }\n' + s[j + len(old):]
    j = s.index(old, j); s = s[:j] + '\t\t{ uint64_t ts = SDL_GetTicksNS(); SDL_GL_SwapWindow((SDL_Window*) overrideWindowHandle); ciSwapNs += SDL_GetTicksNS() - ts; }\n' + s[j + len(old):]
a = '\t/* Run any threaded commands */\n\tExecuteCommands(renderer);\n'
assert a in s
s = s.replace(a, '''\t{
		static int on = -1; static uint64_t t0 = 0, last = 0, worst = 0; static int n = 0;
		uint64_t now = SDL_GetTicksNS();
		if (on < 0) on = SDL_getenv("CI_FPS") != NULL;
		if (on) {
			if (t0 == 0) t0 = last = now;
			if (now - last > worst) worst = now - last;
			last = now; n += 1;
			if (now - t0 >= 2000000000ull) {
				SDL_Log("CI_FPS %.1f fps, worst frame %.1f ms, %d draws/frame, swap %.1f ms/frame", n * 1e9 / (double) (now - t0), worst / 1e6, ciDraws / n, ciSwapNs / 1e6 / n);
				t0 = now; n = 0; worst = 0; ciDraws = 0; ciSwapNs = 0;
			}
		}
	}
''' + a, 1)
open(p, 'w').write(s)
print('patched')
