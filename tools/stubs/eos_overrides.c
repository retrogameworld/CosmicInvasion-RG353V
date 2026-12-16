/* Epic Online Services stand-in: EOS_Initialize answers EOS_NotConfigured (14), so the game
 * runs as it does on a PC where EOS can't start (EpicHelper.Init returns early).
 * All other exports are generated zero stubs (stubgen.py). */
#define EXPORT __attribute__((visibility("default")))
EXPORT int EOS_Initialize(const void *options) { (void) options; return 14; }
