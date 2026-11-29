// xinput1_4.dll stand-in for Nuvio / NuvioDeck only (placed in the app folder, which Windows searches first).
// Passes the controller through, except while the JoyXoff on-screen keyboard is visible: then the app sees
// "nothing pressed", so it stops navigating underneath the keyboard. After the keyboard closes, input stays
// muted until every button/stick is released, so the press that closed the keyboard doesn't leak through.
#include <windows.h>

typedef struct { WORD wButtons; BYTE bLeftTrigger, bRightTrigger; SHORT sThumbLX, sThumbLY, sThumbRX, sThumbRY; } XGAMEPAD;
typedef struct { DWORD dwPacketNumber; XGAMEPAD Gamepad; } XSTATE;

static HMODULE real;
static FARPROC pGetState, pSetState, pGetCaps, pEnable, pBattery, pKeystroke, pAudioIds, pGetStateEx;

static void load(void)
{
    if (real) return;
    WCHAR path[MAX_PATH]; GetSystemDirectoryW(path, MAX_PATH); lstrcatW(path, L"\\xinput1_4.dll");
    real = LoadLibraryW(path);
    if (!real) return;
    pGetState = GetProcAddress(real, "XInputGetState");
    pSetState = GetProcAddress(real, "XInputSetState");
    pGetCaps = GetProcAddress(real, "XInputGetCapabilities");
    pEnable = GetProcAddress(real, "XInputEnable");
    pBattery = GetProcAddress(real, "XInputGetBatteryInformation");
    pKeystroke = GetProcAddress(real, "XInputGetKeystroke");
    pAudioIds = GetProcAddress(real, "XInputGetAudioDeviceIds");
    pGetStateEx = GetProcAddress(real, (LPCSTR)100);
}

#include "gate_common.h"
#include <wchar.h>

static BOOL neutral(const XGAMEPAD *g)
{
    return g->wButtons == 0 && g->bLeftTrigger < 30 && g->bRightTrigger < 30 &&
           g->sThumbLX > -12000 && g->sThumbLX < 12000 && g->sThumbLY > -12000 && g->sThumbLY < 12000 &&
           g->sThumbRX > -12000 && g->sThumbRX < 12000 && g->sThumbRY > -12000 && g->sThumbRY < 12000;
}
static BOOL muted[4];
static DWORD gate(DWORD i, XSTATE *s, DWORD rc)
{
    if (rc != ERROR_SUCCESS || i > 3 || !s) return rc;
    BOOL kb = keyboardUp(); note("XInputGetState", kb);
    if (kb) muted[i] = TRUE;
    else if (muted[i] && neutral(&s->Gamepad)) muted[i] = FALSE;
    if (muted[i]) ZeroMemory(&s->Gamepad, sizeof(s->Gamepad));
    if (hideSelect()) s->Gamepad.wButtons &= ~0x0020;   // XINPUT_GAMEPAD_BACK
    return rc;
}

__declspec(dllexport) DWORD WINAPI XInputGetState(DWORD i, XSTATE *s)
{ load(); if (!pGetState) return ERROR_DEVICE_NOT_CONNECTED; return gate(i, s, ((DWORD (WINAPI*)(DWORD, XSTATE*))pGetState)(i, s)); }
DWORD WINAPI XInputGetStateEx(DWORD i, XSTATE *s)
{ load(); if (!pGetStateEx) return XInputGetState(i, s); return gate(i, s, ((DWORD (WINAPI*)(DWORD, XSTATE*))pGetStateEx)(i, s)); }
__declspec(dllexport) DWORD WINAPI XInputSetState(DWORD i, void *v)
{ load(); return pSetState ? ((DWORD (WINAPI*)(DWORD, void*))pSetState)(i, v) : ERROR_DEVICE_NOT_CONNECTED; }
__declspec(dllexport) DWORD WINAPI XInputGetCapabilities(DWORD i, DWORD f, void *c)
{ load(); return pGetCaps ? ((DWORD (WINAPI*)(DWORD, DWORD, void*))pGetCaps)(i, f, c) : ERROR_DEVICE_NOT_CONNECTED; }
__declspec(dllexport) void WINAPI XInputEnable(BOOL e)
{ load(); if (pEnable) ((void (WINAPI*)(BOOL))pEnable)(e); }
__declspec(dllexport) DWORD WINAPI XInputGetBatteryInformation(DWORD i, BYTE t, void *b)
{ load(); return pBattery ? ((DWORD (WINAPI*)(DWORD, BYTE, void*))pBattery)(i, t, b) : ERROR_DEVICE_NOT_CONNECTED; }
__declspec(dllexport) DWORD WINAPI XInputGetKeystroke(DWORD i, DWORD r, void *k)
{ load(); if (!pKeystroke) return ERROR_DEVICE_NOT_CONNECTED; if (keyboardUp()) return ERROR_EMPTY; return ((DWORD (WINAPI*)(DWORD, DWORD, void*))pKeystroke)(i, r, k); }
__declspec(dllexport) DWORD WINAPI XInputGetAudioDeviceIds(DWORD i, LPWSTR a, UINT *ac, LPWSTR b, UINT *bc)
{ load(); return pAudioIds ? ((DWORD (WINAPI*)(DWORD, LPWSTR, UINT*, LPWSTR, UINT*))pAudioIds)(i, a, ac, b, bc) : ERROR_DEVICE_NOT_CONNECTED; }

BOOL WINAPI DllMain(HINSTANCE h, DWORD r, LPVOID p) { return TRUE; }
