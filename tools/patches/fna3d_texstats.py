#!/usr/bin/env python3
# Test-rig aid: with CI_TEXSTATS=1, FNA3D's OpenGL driver prints, every 600 swaps, how many
# 2D textures are alive and their bytes per surface format. Off by default.
import sys
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'CI_TEXSTATS' in s:
    print('already patched'); sys.exit(0)
hdr = '''
/* CI-RG353V texture stats */
static int64_t ciTexBytes[32]; static int32_t ciTexCount[32]; static int ciTexStats = -1; static int ciSwaps = 0;
static int64_t ciTexSize(FNA3D_SurfaceFormat f, int32_t w, int32_t h, int32_t levels)
{
	int64_t t = 0; int32_t l;
	for (l = 0; l < levels; l += 1) {
		int32_t lw = SDL_max(w >> l, 1), lh = SDL_max(h >> l, 1);
		int32_t bs = Texture_GetBlockSize(f);
		t += (int64_t)((lw + bs - 1) / bs) * ((lh + bs - 1) / bs) * Texture_GetFormatSize(f);
	}
	return t;
}
'''
a = 'static OpenGLRenderer *pumpRenderer = NULL; /* CI-RG353V */\n'
assert a in s
s = s.replace(a, a + hdr, 1)
# count at CreateTexture2D: find the function and its return
i = s.index('static FNA3D_Texture* OPENGL_CreateTexture2D(')
j = s.index('\treturn (FNA3D_Texture*) result;', i)
s = s[:j] + '\tif ((int) format < 32) { ciTexBytes[format] += ciTexSize(format, width, height, levelCount); ciTexCount[format] += 1; }\n\tif (SDL_getenv("CI_TEXLOG") != NULL && width * height >= 65536) SDL_Log("CI_TEXLOG create fmt %d %dx%d rt %d", format, width, height, isRenderTarget);\n' + s[j:]
a = '\t/* Run any threaded commands */\n\tExecuteCommands(renderer);\n'
assert a in s
s = s.replace(a, '''\tif (ciTexStats < 0) ciTexStats = SDL_getenv("CI_TEXSTATS") != NULL;
	if (ciTexStats && (++ciSwaps % 600) == 0) {
		int f; int64_t tot = 0;
		for (f = 0; f < 32; f += 1) if (ciTexCount[f]) { tot += ciTexBytes[f]; SDL_Log("CI_TEXSTATS fmt %d: %d tex, %lld MB", f, ciTexCount[f], (long long) (ciTexBytes[f] >> 20)); }
		SDL_Log("CI_TEXSTATS total created %lld MB (not counting frees)", (long long) (tot >> 20));
	}
''' + a, 1)
open(p, 'w').write(s)
print('patched')
