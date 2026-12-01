// Stand-in libmpv for NuvioDeck: forwards the calls NuvioDeck makes to its own libmpv-2.dll and switches on
// audio passthrough, so Dolby / DTS tracks go to the soundbar untouched (NuvioDeck has no setting for it).
// NuvioDeck loads it through the NUVIO_LIBMPV_PATH environment variable; setup sets that.
// The real library sits next to NuvioDeck's player module in its cache folder, which changes with each version.
#include <windows.h>
#include <psapi.h>
#include <string.h>

typedef void mpv_handle;
static HMODULE real;
static FARPROC sym(const char *name)
{
    if (!real) {
        HMODULE mods[512]; DWORD need; wchar_t path[MAX_PATH];
        if (EnumProcessModules(GetCurrentProcess(), mods, sizeof mods, &need))
            for (DWORD i = 0; i < need / sizeof *mods && !real; i++)
                if (GetModuleFileNameW(mods[i], path, MAX_PATH) && wcsstr(path, L"native-player-bridge")) {
                    wcscpy(wcsrchr(path, L'\\') + 1, L"libmpv-2.dll");
                    real = LoadLibraryW(path);
                }
        if (!real) return NULL;
    }
    return GetProcAddress(real, name);
}
#define FWD(ret, name, params, args) \
    __declspec(dllexport) ret name params { typedef ret (*fn) params; static fn f; if (!f) f = (fn)sym(#name); return f args; }

FWD(mpv_handle *, mpv_create, (void), ())
FWD(void, mpv_terminate_destroy, (mpv_handle *h), (h))
FWD(int, mpv_set_option, (mpv_handle *h, const char *n, int fmt, void *v), (h, n, fmt, v))
FWD(int, mpv_set_option_string, (mpv_handle *h, const char *n, const char *v), (h, n, v))
FWD(int, mpv_set_property, (mpv_handle *h, const char *n, int fmt, void *v), (h, n, fmt, v))
FWD(int, mpv_set_property_string, (mpv_handle *h, const char *n, const char *v), (h, n, v))
FWD(int, mpv_get_property, (mpv_handle *h, const char *n, int fmt, void *v), (h, n, fmt, v))
FWD(int, mpv_command, (mpv_handle *h, const char **a), (h, a))
FWD(const char *, mpv_error_string, (int e), (e))
FWD(void, mpv_free, (void *p), (p))
FWD(void *, mpv_wait_event, (mpv_handle *h, double t), (h, t))
FWD(void, mpv_wakeup, (mpv_handle *h), (h))

__declspec(dllexport) int mpv_initialize(mpv_handle *h)
{
    typedef int (*fn)(mpv_handle *); static fn f; if (!f) f = (fn)sym("mpv_initialize");
    mpv_set_option_string(h, "audio-spdif", "ac3,eac3,truehd,dts,dts-hd");
    return f(h);
}
