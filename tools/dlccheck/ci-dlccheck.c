/* ci-dlccheck: asks Steam which MARVEL Cosmic Invasion DLC your Steam account owns, for the RG353V port.
 *
 * The port's Steam stand-in reports only the base game as owned (the DLC's data is in the base game's files, so the
 * port cannot tell on its own who bought it). Run this once on your PC, with Steam running and signed in, from your
 * game folder (next to steam_api64.dll on Windows, or with lib64/libsteam_api.so on Linux). It asks Steam itself,
 * the way the game does, and writes ci-dlc.txt: copy that file into the port's cosmicinvasion/gamedata/ folder, and the
 * port unlocks the DLC that Steam says you own.
 *
 * Build: x86_64-w64-mingw32-gcc -O2 -s -o ci-dlccheck.exe ci-dlccheck.c        (Windows)
 *        gcc -O2 -s -o ci-dlccheck ci-dlccheck.c -ldl                             (Linux / Steam Deck)
 * MIT licence (see LICENSE in the repository). */
#include <stdio.h>
#include <stdint.h>
#include <stdbool.h>
#include <string.h>
#include <stdlib.h>
#include <time.h>
#ifdef _WIN32
#include <windows.h>
#define LIBNAME "steam_api64.dll"
static void *open_lib(void) { return (void *) LoadLibraryA(LIBNAME); }
static void *sym(void *h, const char *n) { return (void *) GetProcAddress((HMODULE) h, n); }
static void to_exe_dir(void) {
	char p[MAX_PATH]; DWORD n = GetModuleFileNameA(NULL, p, MAX_PATH);
	while (n > 0 && p[n - 1] != '\\' && p[n - 1] != '/') n--;
	if (n > 0) { p[n] = 0; SetCurrentDirectoryA(p); }
}
static void wait_key(void) { printf("\nPress Enter to close."); fflush(stdout); getchar(); }
#else
#include <dlfcn.h>
#include <unistd.h>
#define LIBNAME "lib64/libsteam_api.so"
static void *open_lib(void) {
	void *h = dlopen("./lib64/libsteam_api.so", RTLD_NOW);
	return h ? h : dlopen("./libsteam_api.so", RTLD_NOW);
}
static void *sym(void *h, const char *n) { return dlsym(h, n); }
static void to_exe_dir(void) {
	char p[4096]; ssize_t n = readlink("/proc/self/exe", p, sizeof p - 1);
	if (n <= 0) return;
	p[n] = 0;
	char *s = strrchr(p, '/'); if (s) { *s = 0; if (chdir(p) != 0) {} }
}
static void wait_key(void) { }
#endif

#define GAME_APP 2753970u
static const struct { uint32_t id; const char *name; } DLC[] = {
	{ 4436470u, "Cyclops & The Thing" },
	{ 5032670u, "The Siege of Castle Doom" },
};

/* the same keyed check value the port's Steam stand-in recomputes (it only guards against typing mistakes and
   casual edits; the file is yours) */
static uint64_t check(uint64_t steamid, const uint32_t *ids, int n) {
	char buf[256]; int k = snprintf(buf, sizeof buf, "ci-dlc|%llu", (unsigned long long) steamid);
	for (int i = 0; i < n && k < (int) sizeof buf - 16; i++) k += snprintf(buf + k, sizeof buf - k, "|%u", ids[i]);
	uint64_t h = 1469598103934665603ull ^ 0x43695f444c43ull;
	for (int i = 0; i < k; i++) { h ^= (unsigned char) buf[i]; h *= 1099511628211ull; }
	return h;
}

typedef bool (*init_t)(void);   /* the flat API returns C++ bool (one byte) */
typedef void (*shutdown_t)(void);
typedef void *(*iface_t)(void);
typedef bool (*owns_t)(void *, uint32_t);
typedef uint64_t (*steamid_t)(void *);

int main(void) {
	to_exe_dir();
	printf("MARVEL Cosmic Invasion DLC check for the RG353V port\n\n");
	void *h = open_lib();
	if (!h) { printf("%s not found: run this in your MARVEL Cosmic Invasion game folder.\n", LIBNAME); wait_key(); return 1; }
	init_t init = (init_t) sym(h, "SteamAPI_Init");
	shutdown_t shut = (shutdown_t) sym(h, "SteamAPI_Shutdown");
	iface_t apps = (iface_t) sym(h, "SteamAPI_SteamApps_v008");
	iface_t user = (iface_t) sym(h, "SteamAPI_SteamUser_v023");
	owns_t sub = (owns_t) sym(h, "SteamAPI_ISteamApps_BIsSubscribedApp");
	owns_t inst = (owns_t) sym(h, "SteamAPI_ISteamApps_BIsDlcInstalled");
	steamid_t sid = (steamid_t) sym(h, "SteamAPI_ISteamUser_GetSteamID");
	if (!init || !apps || !sub || !inst || !user || !sid) { printf("This %s is not the one MARVEL Cosmic Invasion ships with.\n", LIBNAME); wait_key(); return 1; }

	/* Steam needs to know which game is asking: steam_appid.txt (removed again if we made it) */
	int made = 0; FILE *f = fopen("steam_appid.txt", "r");
	if (f) fclose(f); else if ((f = fopen("steam_appid.txt", "w"))) { fprintf(f, "%u\n", GAME_APP); fclose(f); made = 1; }
	bool ok = init();
	if (made) remove("steam_appid.txt");
	if (!ok) {
		printf("Steam did not answer. Start Steam, sign in with the account that owns MARVEL Cosmic Invasion,\n"
		       "and run this again.\n");
		wait_key(); return 1;
	}
	void *a = apps(); void *u = user();
	uint64_t steamid = sid(u);
	uint32_t owned[8]; int n = 0;
	if (!sub(a, GAME_APP)) printf("This Steam account does not own MARVEL Cosmic Invasion.\n");
	for (unsigned i = 0; i < sizeof DLC / sizeof DLC[0]; i++) {
		int yes = sub(a, DLC[i].id) || inst(a, DLC[i].id);
		printf("  %-26s %s\n", DLC[i].name, yes ? "owned" : "not owned");
		if (yes) owned[n++] = DLC[i].id;
	}
	if (shut) shut();

	f = fopen("ci-dlc.txt", "w");
	if (!f) { printf("\nCould not write ci-dlc.txt here.\n"); wait_key(); return 1; }
	time_t t = time(NULL); char date[32]; strftime(date, sizeof date, "%Y-%m-%d", localtime(&t));
	fprintf(f, "# MARVEL Cosmic Invasion DLC check for the RG353V port (ci-dlccheck), %s\n", date);
	fprintf(f, "# copy this file into ports/cosmicinvasion/gamedata/\n");
	fprintf(f, "steamid %llu\n", (unsigned long long) steamid);
	for (int i = 0; i < n; i++) fprintf(f, "owned %u\n", owned[i]);
	fprintf(f, "check %016llx\n", (unsigned long long) check(steamid, owned, n));
	fclose(f);
	printf("\nWrote ci-dlc.txt (%d DLC owned). Copy it into ports/cosmicinvasion/gamedata/ on your handheld.\n", n);
	wait_key();
	return 0;
}
