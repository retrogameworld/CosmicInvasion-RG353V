/* Silent FMOD core stand-in (temporary): see fmodstudio_overrides.c. */
#include <stdint.h>
#define EXPORT __attribute__((visibility("default")))
static uint64_t dummy[64];
EXPORT int FMOD_System_Create(void **s, unsigned v) { (void) v; if (s) *s = (void *) dummy; return 0; }
EXPORT int FMOD_System_GetVersion(void *s, unsigned *v) { (void) s; if (v) *v = 0x00020220; return 0; }
