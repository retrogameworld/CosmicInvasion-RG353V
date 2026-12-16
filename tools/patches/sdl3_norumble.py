#!/usr/bin/env python3
# CI_NO_RUMBLE=1: SDL_RumbleJoystick / SDL_RumbleJoystickTriggers succeed without rumbling (the port turns vibration off).
import sys, re
p = sys.argv[1] + '/src/joystick/SDL_joystick.c'
s = open(p).read()
if 'CI_NO_RUMBLE' in s:
    print('already patched'); sys.exit(0)
n = 0
for fn in ('SDL_RumbleJoystick', 'SDL_RumbleJoystickTriggers'):
    m = re.search(r'\nbool ' + fn + r'\([^)]*\)\n\{\n', s)
    assert m, fn
    s = s[:m.end()] + '    if (SDL_getenv("CI_NO_RUMBLE")) {\n        return true;\n    }\n' + s[m.end():]
    n += 1
open(p, 'w').write(s)
print('patched', n)
