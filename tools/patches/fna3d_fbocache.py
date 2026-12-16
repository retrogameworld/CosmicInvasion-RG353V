#!/usr/bin/env python3
# CI_FBOCACHE=1: one cached framebuffer per (color texture, depth renderbuffer) for single-target 2D
# render targets, instead of re-attaching textures to FNA3D's one shared framebuffer at every switch
# (each re-attach costs Mali driver work: ~2.8 ms/frame of SetRenderTarget in Cosmic Invasion stages).
# Cached framebuffers are dropped when their texture or renderbuffer is destroyed.
import sys, re
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'ciFbo' in s:
    print('already patched'); sys.exit(0)

helpers = '''
/* CI-RG353V framebuffer cache */
#define CI_FBO_MAX 32
typedef struct { GLuint tex, rb, fbo; } CiFbo;
static CiFbo ciFbos[CI_FBO_MAX]; static int ciFboCount = 0; static int ciFboOn = -1;
static void ciFboDrop(OpenGLRenderer *renderer, int i)
{
	GLuint f = ciFbos[i].fbo;
	if (renderer->currentDrawFramebuffer == f || renderer->currentReadFramebuffer == f)
	{
		renderer->glBindFramebuffer(GL_FRAMEBUFFER, renderer->targetFramebuffer);
		renderer->currentDrawFramebuffer = renderer->targetFramebuffer;
		renderer->currentReadFramebuffer = renderer->targetFramebuffer;
	}
	renderer->glDeleteFramebuffers(1, &f);
	ciFbos[i] = ciFbos[--ciFboCount];
}
static void ciFboForget(OpenGLRenderer *renderer, GLuint tex, GLuint rb)
{
	int i;
	for (i = ciFboCount - 1; i >= 0; i -= 1)
		if ((tex != 0 && ciFbos[i].tex == tex) || (rb != 0 && ciFbos[i].rb == rb)) ciFboDrop(renderer, i);
}
static GLuint ciFboGet(OpenGLRenderer *renderer, GLuint tex, GLuint rb, FNA3D_DepthFormat depthFormat)
{
	int i; GLuint f;
	for (i = 0; i < ciFboCount; i += 1)
		if (ciFbos[i].tex == tex && ciFbos[i].rb == rb) return ciFbos[i].fbo;
	if (ciFboCount == CI_FBO_MAX) ciFboDrop(renderer, 0);
	renderer->glGenFramebuffers(1, &f);
	BindFramebuffer(renderer, f);
	renderer->glFramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, tex, 0);
	if (rb != 0)
	{
		renderer->glFramebufferRenderbuffer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_RENDERBUFFER, rb);
		if (depthFormat == FNA3D_DEPTHFORMAT_D24S8)
			renderer->glFramebufferRenderbuffer(GL_FRAMEBUFFER, GL_STENCIL_ATTACHMENT, GL_RENDERBUFFER, rb);
	}
	ciFbos[ciFboCount].tex = tex; ciFbos[ciFboCount].rb = rb; ciFbos[ciFboCount].fbo = f; ciFboCount += 1;
	return f;
}
'''
a = 'static void OPENGL_SetRenderTargets(\n'
i = s.index(a)
s = s[:i] + helpers + '\n' + s[i:]

a = '\t/* Bind the right framebuffer, if needed */\n\tif (numRenderTargets <= 0)\n'
assert a in s
s = s.replace(a, '''\tif (ciFboOn < 0) ciFboOn = SDL_getenv("CI_FBOCACHE") != NULL;
	if (	ciFboOn && numRenderTargets == 1 &&
		renderTargets[0].colorBuffer == NULL &&
		renderTargets[0].type == FNA3D_RENDERTARGET_TYPE_2D	)
	{
		OpenGLTexture *ciTex = (OpenGLTexture*) renderTargets[0].texture;
		BindFramebuffer(renderer, ciFboGet(renderer, ciTex->handle, (rb == NULL) ? 0 : rb->handle, depthFormat));
		renderer->renderTargetBound = 1;
		ApplySRGBFlag(renderer, ciTex->format == FNA3D_SURFACEFORMAT_COLORSRGB_EXT);
		return;
	}

''' + a, 1)

for fn, arg, call in (('OPENGL_INTERNAL_DestroyTexture', 'texture', 'ciFboForget(renderer, texture->handle, 0);'),
                      ('OPENGL_INTERNAL_DestroyRenderbuffer', 'renderbuffer', 'ciFboForget(renderer, 0, renderbuffer->handle);')):
    m = re.search(r'\nstatic void ' + fn + r'\([^)]*\) \{\n', s)
    assert m, fn
    # skip the local declarations: insert after the first block of declarations
    j = m.end()
    k = j
    while re.match(r'\t[A-Za-z_][\w\s\*]*[\w\]];\n', s[k:]):
        k = s.index('\n', k) + 1
    s = s[:k] + '\t' + call + '\n' + s[k:]
open(p, 'w').write(s)
print('patched')
