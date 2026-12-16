/* Silent FMOD Studio stand-in (temporary, until FMOD's own aarch64 libraries are in):
 * a sound system that plays nothing. Handles are valid dummies, instances report STOPPED,
 * every other export (stubgen.py) returns FMOD_OK with outputs left zero. */
#include <stdint.h>
#define EXPORT __attribute__((visibility("default")))
static uint64_t dummy[64];
#define H ((void *) dummy)
/* Create fails (FMOD_ERR_OUTPUT_INIT = 50): AudioManager then sets NoSound and skips all FMOD use. */
EXPORT int FMOD_Studio_System_Create(void **s, unsigned v) { (void) v; if (s) *s = 0; return 50; }
EXPORT int FMOD_Studio_System_GetCoreSystem(void *s, void **c) { (void) s; if (c) *c = H; return 0; }
EXPORT int FMOD_Studio_System_LoadBankFile(void *s, const char *f, unsigned fl, void **b) { (void) s; (void) f; (void) fl; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_System_LoadBankMemory(void *s, const char *m, int l, int mo, unsigned fl, void **b) { (void) s; (void) m; (void) l; (void) mo; (void) fl; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_System_GetEvent(void *s, const char *p, void **e) { (void) s; (void) p; if (e) *e = H; return 0; }
EXPORT int FMOD_Studio_System_GetEventByID(void *s, const void *id, void **e) { (void) s; (void) id; if (e) *e = H; return 0; }
EXPORT int FMOD_Studio_System_GetBus(void *s, const char *p, void **b) { (void) s; (void) p; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_System_GetBusByID(void *s, const void *id, void **b) { (void) s; (void) id; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_System_GetVCA(void *s, const char *p, void **b) { (void) s; (void) p; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_System_GetVCAByID(void *s, const void *id, void **b) { (void) s; (void) id; if (b) *b = H; return 0; }
EXPORT int FMOD_Studio_EventDescription_CreateInstance(void *d, void **i) { (void) d; if (i) *i = H; return 0; }
EXPORT int FMOD_Studio_EventInstance_GetPlaybackState(void *i, int *st) { (void) i; if (st) *st = 2; return 0; }
EXPORT int FMOD_Studio_Bank_GetLoadingState(void *b, int *st) { (void) b; if (st) *st = 3; return 0; }
EXPORT int FMOD_Studio_Bank_GetSampleLoadingState(void *b, int *st) { (void) b; if (st) *st = 3; return 0; }
EXPORT int FMOD_Studio_EventDescription_GetSampleLoadingState(void *b, int *st) { (void) b; if (st) *st = 3; return 0; }
EXPORT int FMOD_Studio_System_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_EventDescription_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_EventInstance_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_Bus_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_VCA_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_Bank_IsValid(void *x) { return x != 0; }
EXPORT int FMOD_Studio_CommandReplay_IsValid(void *x) { return x != 0; }
