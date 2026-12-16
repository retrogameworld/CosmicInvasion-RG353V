/* Steam stand-in for MARVEL Cosmic Invasion on the RG353V (the player's own copy).
 * Answers as a Steam client that is up but offline: SteamAPI_Init succeeds so the game
 * asks Steam about its DLC, IsSteamRunning says no so cloud saves, stats, achievements,
 * leaderboards and workshop stay off. The release build (-DCI_RELEASE) reports only the base game (2753970) as
 * owned: the DLC data is in the base game's files and ownership can only come from Steam, so the port never unlocks
 * paid DLC.
 * All other exports are generated zero stubs (stubgen.py). */
#include <stdint.h>
#include <string.h>
#define EXPORT __attribute__((visibility("default")))

#ifdef CI_RELEASE
static const uint32_t OWNED[] = { 2753970u };
#else
static const uint32_t OWNED[] = { 2753970u, 4436470u, 5032670u };
#endif
static int owned(uint32_t app) {
	for (unsigned i = 0; i < sizeof(OWNED) / sizeof(OWNED[0]); i++) if (OWNED[i] == app) return 1;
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
