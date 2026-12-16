#!/usr/bin/env python3
# SDL3 KMSDRM: while SwapWindow waits for the previous page flip (vsync), call a hook every ~1 ms.
# FNA3D puts the hook in the global property "CI.WaitHook": it runs GL work queued by loader threads,
# so a texture load no longer waits for the next frame. No hook set = SDL's normal wait.
import sys
p = sys.argv[1] + '/src/video/kmsdrm/SDL_kmsdrmvideo.c'
s = open(p).read()
if 'CI.WaitHook' in s:
    print('already patched'); sys.exit(0)
a = '''    ev.version = DRM_EVENT_CONTEXT_VERSION;
    ev.page_flip_handler = KMSDRM_FlipHandler;
'''
assert s.count(a) == 1
s = s.replace(a, a + '''    void (*ci_hook)(void) = (void (*)(void)) SDL_GetPointerProperty(SDL_GetGlobalProperties(), "CI.WaitHook", NULL); /* CI-RG353V */
''', 1)
a = '        ret = poll(&pfd, 1, -1);\n'
assert s.count(a) == 1
s = s.replace(a, '''        if (ci_hook) { /* CI-RG353V */
            ret = poll(&pfd, 1, 1);
            if (ret == 0) { ci_hook(); continue; }
        } else
        ret = poll(&pfd, 1, -1);
''', 1)
open(p, 'w').write(s)
print('patched')
