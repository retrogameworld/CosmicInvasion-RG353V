#!/usr/bin/env python3
# CI_FPS extras (after fna3d_fps.py): commands other threads forward to the GL thread (count, total time
# the callers waited, GL-thread time spent running them) and a frame-interval histogram, per 2 s window.
import sys
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'ciFwdN' in s:
    print('already patched'); sys.exit(0)
a = 'static int ciDraws = 0; static uint64_t ciSwapNs = 0;\n'
assert a in s
s = s.replace(a, a + 'static int ciFwdN = 0; static uint64_t ciFwdNs = 0, ciExecNs = 0; static int ciH17 = 0, ciH34 = 0, ciH50 = 0;\n', 1)
a = '''	SDL_WaitSemaphore(command->semaphore);
	SDL_DestroySemaphore(command->semaphore);
}'''
assert a in s
s = s.replace(a, '''	{
		uint64_t ts = SDL_GetTicksNS();
		SDL_WaitSemaphore(command->semaphore);
		__atomic_fetch_add(&ciFwdNs, SDL_GetTicksNS() - ts, __ATOMIC_RELAXED);
		__atomic_fetch_add(&ciFwdN, 1, __ATOMIC_RELAXED);
	}
	SDL_DestroySemaphore(command->semaphore);
}''', 1)
a = '''	SDL_LockMutex(renderer->commandsLock);
	cmd = renderer->commands;
	while (cmd != NULL)'''
assert a in s
s = s.replace(a, '''	uint64_t ciTs;
	if (renderer->commands == NULL) return; /* CI-RG353V: nothing queued */
	ciTs = SDL_GetTicksNS();
	SDL_LockMutex(renderer->commandsLock);
	cmd = renderer->commands;
	while (cmd != NULL)''', 1)
a = '''	renderer->commands = NULL; /* No heap memory to free! -caleb */
	SDL_UnlockMutex(renderer->commandsLock);
}'''
assert a in s
s = s.replace(a, '''	renderer->commands = NULL; /* No heap memory to free! -caleb */
	SDL_UnlockMutex(renderer->commandsLock);
	ciExecNs += SDL_GetTicksNS() - ciTs;
}''', 1)
a = '\t\t\tif (now - last > worst) worst = now - last;\n'
assert a in s
s = s.replace(a, a + '''\t\t\tif (now - last > 17500000ull) ciH17 += 1;
\t\t\tif (now - last > 34000000ull) ciH34 += 1;
\t\t\tif (now - last > 50000000ull) ciH50 += 1;
''', 1)
a = '''				t0 = now; n = 0; worst = 0; ciDraws = 0; ciSwapNs = 0;'''
assert a in s
s = s.replace(a, '''				SDL_Log("CI_FRM late>17.5 %d >34 %d >50 %d | fwd %d cmds, callers waited %.0f ms, GL ran them %.1f ms", ciH17, ciH34, ciH50, ciFwdN, ciFwdNs / 1e6, ciExecNs / 1e6);
				ciH17 = ciH34 = ciH50 = 0; ciFwdN = 0; ciFwdNs = 0; ciExecNs = 0;
''' + a, 1)
open(p, 'w').write(s)
print('patched')
