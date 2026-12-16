/* Steam stand-in for MARVEL Cosmic Invasion on the RG353V (the player's own copy).
 * Answers as a Steam client that is up but offline: SteamAPI_Init succeeds so the game
 * asks Steam about its DLC, IsSteamRunning says no so cloud saves, stats, achievements,
 * leaderboards and workshop stay off. The release build (-DCI_RELEASE) reports the base game (2753970) as owned,
 * and a DLC only when the player's ci-dlc.txt (tools/dlccheck: asks the player's own Steam) says the account owns it:
 * the DLC data is in the base game's files, so the port never unlocks paid DLC by itself.
 * All other exports are generated zero stubs (stubgen.py). */
#include <stdint.h>
#include <string.h>
#define EXPORT __attribute__((visibility("default")))

#ifdef CI_RELEASE
/* Release: the base game, plus the DLC that the player's own Steam account owns according to ci-dlc.txt in the game
 * folder (written on the player's PC by tools/dlccheck/ci-dlccheck, which asks Steam; CI_DLCFILE overrides the path).
 * The keyed check value only guards against damaged or hand-edited files. */
#include <stdio.h>
#include <stdlib.h>
static const uint32_t OWNED[] = { 2753970u };
static uint32_t dlc_ok[8]; static int dlc_n = -1;
static uint64_t dlc_check(uint64_t steamid, const uint32_t *ids, int n) {
	char buf[256]; int k = snprintf(buf, sizeof buf, "ci-dlc|%llu", (unsigned long long) steamid);
	for (int i = 0; i < n && k < (int) sizeof buf - 16; i++) k += snprintf(buf + k, sizeof buf - k, "|%u", ids[i]);
	uint64_t h = 1469598103934665603ull ^ 0x43695f444c43ull;
	for (int i = 0; i < k; i++) { h ^= (unsigned char) buf[i]; h *= 1099511628211ull; }
	return h;
}
static void dlc_load(void) {
	dlc_n = 0;
	const char *path = getenv("CI_DLCFILE"); FILE *f = fopen(path ? path : "ci-dlc.txt", "r");
	if (!f) return;
	char line[256]; unsigned long long sid = 0, chk = 0; uint32_t ids[8]; int n = 0, have = 0;
	while (fgets(line, sizeof line, f)) {
		unsigned long long v; unsigned u;
		if (sscanf(line, "steamid %llu", &v) == 1) sid = v;
		else if (sscanf(line, "owned %u", &u) == 1 && n < 8) ids[n++] = u;
		else if (sscanf(line, "check %llx", &v) == 1) { chk = v; have = 1; }
	}
	fclose(f);
	if (!have || dlc_check(sid, ids, n) != chk) { fprintf(stderr, "CI-RG353V: ci-dlc.txt does not check out: DLC stays locked\n"); return; }
	for (int i = 0; i < n; i++) dlc_ok[dlc_n++] = ids[i];
	fprintf(stderr, "CI-RG353V: ci-dlc.txt: %d DLC owned on this Steam account\n", dlc_n);
}
#else
static const uint32_t OWNED[] = { 2753970u, 4436470u, 5032670u };
#endif
static int owned(uint32_t app) {
	for (unsigned i = 0; i < sizeof(OWNED) / sizeof(OWNED[0]); i++) if (OWNED[i] == app) return 1;
#ifdef CI_RELEASE
	if (dlc_n < 0) dlc_load();
	for (int i = 0; i < dlc_n; i++) if (dlc_ok[i] == app) return 1;
#endif
	return 0;
}

/* A fake interface object: big zeroed block, never dereferenced by the flat API users
 * except as an opaque handle. */
static uint64_t fake_iface[256];
#define IFACE ((void *) fake_iface)

EXPORT int SteamAPI_Init(void) { return 1; }
EXPORT int SteamAPI_InitSafe(void) { return 1; }
EXPORT int SteamAPI_InitAnonymousUser(void) { return 1; }
EXPORT int SteamAPI_IsSteamRunning(void) { return 0; }
EXPORT int SteamAPI_RestartAppIfNecessary(uint32_t app) { (void) app; return 0; }
EXPORT int32_t SteamAPI_GetHSteamPipe(void) { return 1; }
EXPORT int32_t SteamAPI_GetHSteamUser(void) { return 1; }
EXPORT void *SteamClient(void) { return IFACE; }
EXPORT void *SteamInternal_CreateInterface(const char *v) { (void) v; return IFACE; }
EXPORT void *SteamInternal_FindOrCreateUserInterface(int32_t u, const char *v) { (void) u; (void) v; return IFACE; }
EXPORT void *SteamInternal_ContextInit(void *c) { (void) c; return IFACE; }

#define GETI(name) EXPORT void *SteamAPI_ISteamClient_##name(void *s, int32_t u, int32_t p, const char *v) \
	{ (void) s; (void) u; (void) p; (void) v; return IFACE; }
GETI(GetISteamUser) GETI(GetISteamFriends) GETI(GetISteamUtils) GETI(GetISteamMatchmaking)
GETI(GetISteamMatchmakingServers) GETI(GetISteamUserStats) GETI(GetISteamApps) GETI(GetISteamNetworking)
GETI(GetISteamRemoteStorage) GETI(GetISteamScreenshots) GETI(GetISteamGameSearch) GETI(GetISteamHTTP)
GETI(GetISteamController) GETI(GetISteamUGC) GETI(GetISteamMusic) GETI(GetISteamMusicRemote)
GETI(GetISteamHTMLSurface) GETI(GetISteamInventory) GETI(GetISteamVideo) GETI(GetISteamParentalSettings)
GETI(GetISteamInput) GETI(GetISteamParties) GETI(GetISteamRemotePlay) GETI(GetISteamGenericInterface)
EXPORT void *SteamAPI_ISteamClient_GetISteamAppList(void *s, int32_t u, int32_t p, const char *v)
	{ (void) s; (void) u; (void) p; (void) v; return IFACE; }

/* Ownership */
EXPORT int SteamAPI_ISteamApps_BIsSubscribed(void *s) { (void) s; return 1; }
EXPORT int SteamAPI_ISteamApps_BIsSubscribedApp(void *s, uint32_t app) { (void) s; return owned(app); }
EXPORT int SteamAPI_ISteamApps_BIsDlcInstalled(void *s, uint32_t app) { (void) s; return owned(app); }
EXPORT int SteamAPI_ISteamApps_BIsAppInstalled(void *s, uint32_t app) { (void) s; return owned(app); }
EXPORT const char *SteamAPI_ISteamApps_GetCurrentGameLanguage(void *s) { (void) s; return "english"; }
EXPORT const char *SteamAPI_ISteamApps_GetAvailableGameLanguages(void *s) { (void) s; return "english"; }
EXPORT const char *SteamAPI_ISteamApps_GetLaunchQueryParam(void *s, const char *k) { (void) s; (void) k; return ""; }
EXPORT uint32_t SteamAPI_ISteamUtils_GetAppID(void *s) { (void) s; return 2753970u; }
EXPORT const char *SteamAPI_ISteamUtils_GetSteamUILanguage(void *s) { (void) s; return "english"; }
EXPORT const char *SteamAPI_ISteamFriends_GetPersonaName(void *s) { (void) s; return "Player"; }
EXPORT const char *SteamAPI_ISteamFriends_GetFriendPersonaName(void *s, uint64_t id) { (void) s; (void) id; return ""; }
EXPORT const char *SteamAPI_ISteamFriends_GetFriendRichPresence(void *s, uint64_t id, const char *k) { (void) s; (void) id; (void) k; return ""; }
EXPORT const char *SteamAPI_ISteamMatchmaking_GetLobbyData(void *s, uint64_t id, const char *k) { (void) s; (void) id; (void) k; return ""; }
EXPORT const char *SteamAPI_ISteamMatchmaking_GetLobbyMemberData(void *s, uint64_t id, uint64_t u, const char *k) { (void) s; (void) id; (void) u; (void) k; return ""; }
