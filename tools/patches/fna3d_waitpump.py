#!/usr/bin/env python3
# FNA3D side of sdl3_waitpump.py: sets the "CI.WaitHook" global SDL property to a function that runs queued
# threaded commands on the GL thread while SDL waits for vsync. CI_WAITPUMP_OFF=1 disables it.
# Needs fna3d_pump.py first.
import sys
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'ciWaitPump' in s:
    print('already patched'); sys.exit(0)
a = 'static OpenGLRenderer *pumpRenderer = NULL; /* CI-RG353V */\n'
assert a in s
s = s.replace(a, a + '''static void ciWaitPump(void); /* CI-RG353V */
''', 1)
a = '/* CI-RG353V: let the GL thread run queued threaded commands outside SwapBuffers */\n'
assert a in s
s = s.replace(a, '''/* CI-RG353V: called by our SDL3 while it waits for the page flip (on the GL thread) */
static void ciWaitPump(void)
{
	OpenGLRenderer *renderer = pumpRenderer;
	if (renderer != NULL && renderer->commands != NULL && renderer->threadID == SDL_GetCurrentThreadID())
	{
		ExecuteCommands(renderer);
	}
}

''' + a, 1)
a = '\tpumpRenderer = renderer; /* CI-RG353V */\n'
assert s.count(a) == 1
s = s.replace(a, a + '''\tif (SDL_getenv("CI_WAITPUMP_OFF") == NULL)
	{
		SDL_SetPointerProperty(SDL_GetGlobalProperties(), "CI.WaitHook", (void*) ciWaitPump);
		FNA3D_LogInfo("CI-RG353V: loads served during vsync wait");
	}
''', 1)
a = 'static void OPENGL_DestroyDevice(FNA3D_Device *device)\n{\n'
assert a in s
s = s.replace(a, a + '''\tSDL_SetPointerProperty(SDL_GetGlobalProperties(), "CI.WaitHook", NULL); /* CI-RG353V */
''', 1)
open(p, 'w').write(s)
print('patched')
