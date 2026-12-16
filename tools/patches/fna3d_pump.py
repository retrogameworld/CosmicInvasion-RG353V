#!/usr/bin/env python3
# Adds FNA3D_PumpThreadedCommands() to FNA3D's OpenGL driver: runs the commands other
# threads queued for the GL thread (normally only run at SwapBuffers). The game's
# Threading.Run() calls it while the main thread waits for the content lock, which ends
# the startup deadlock of Cosmic Invasion on OpenGL.
import sys
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'FNA3D_IsGLThread' in s:
    print('already patched'); sys.exit(0)
a = 'static inline void ForceToMainThread('
s = s.replace(a, 'static OpenGLRenderer *pumpRenderer = NULL; /* CI-RG353V */\n\n' + a, 1)
a = 'static void OPENGL_DestroyDevice(FNA3D_Device *device)\n{\n'
assert a in s
s = s.replace(a, a + '\tif (pumpRenderer == (OpenGLRenderer*) device->driverData) pumpRenderer = NULL; /* CI-RG353V */\n', 1)
a = '/* Destroy any disposed resources */\n\tDisposeResources(renderer);\n}\n'
assert a in s
s = s.replace(a, a + '''
/* CI-RG353V: let the GL thread run queued threaded commands outside SwapBuffers */
__attribute__((visibility("default"))) void FNA3D_PumpThreadedCommands(void)
{
	OpenGLRenderer *renderer = pumpRenderer;
	if (renderer != NULL && renderer->threadID == SDL_GetCurrentThreadID())
	{
		ExecuteCommands(renderer);
	}
}

__attribute__((visibility("default"))) int FNA3D_IsGLThread(void)
{
	OpenGLRenderer *renderer = pumpRenderer;
	return (renderer != NULL && renderer->threadID == SDL_GetCurrentThreadID()) ? 1 : 0;
}
''', 1)
a = '\trenderer->threadID = SDL_GetCurrentThreadID();\n'
assert s.count(a) == 1
s = s.replace(a, a + '\tpumpRenderer = renderer; /* CI-RG353V */\n', 1)
open(p, 'w').write(s)
print('patched')
