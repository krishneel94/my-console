#pragma once
#include <windows.h>
// ---- is an on-screen keyboard up? JoyXoff's window class is JoyXboxVkWindow (other themes: Joy*VkWindow);
// my-console's own keyboard (ConsolePad) is the window titled "Console keyboard".
static BOOL found;
static BOOL CALLBACK enumProc(HWND w, LPARAM l)
{
    WCHAR c[64];
    if (!IsWindowVisible(w) || !GetClassNameW(w, c, 64)) return TRUE;
    WCHAR t[32]; if (GetWindowTextW(w, t, 32) && lstrcmpW(t, L"Console keyboard") == 0) { found = TRUE; return FALSE; }
    int n = lstrlenW(c);
    if (n > 11 && c[0] == L'J' && c[1] == L'o' && c[2] == L'y' && lstrcmpW(c + n - 8, L"VkWindow") == 0) { found = TRUE; return FALSE; }
    return TRUE;
}
static BOOL keyboardUp(void)
{
    static ULONGLONG last; static BOOL cached;
    ULONGLONG now = GetTickCount64();
    if (now - last >= 50) { found = FALSE; EnumWindows(enumProc, 0); cached = found; last = now; }
    return cached;
}
// Hide the Select/View button from this app entirely? (NuvioDeck uses it for profile switching.)
static BOOL hideSelect(void)
{
    static int v = -1;
    if (v < 0) { WCHAR p[MAX_PATH]; GetModuleFileNameW(NULL, p, MAX_PATH); CharLowerW(p); v = wcsstr(p, L"nuviodeck") != NULL; }
    return v;
}
// Diagnostics (build with -DGATE_LOG): C:\Users\Public\nuvio-gate.log gets one line per API every 10 s while in use.
static void note(const char *api, BOOL kb)
{
#ifndef GATE_LOG
    (void)api; (void)kb; return;
#else
    static ULONGLONG lastX, lastJ; static unsigned cx, cj;
    ULONGLONG now = GetTickCount64(); BOOL isX = api[0] == 'X';
    if (isX) cx++; else cj++;
    ULONGLONG *last = isX ? &lastX : &lastJ;
    if (now - *last < 10000) return;
    *last = now;
    char line[160]; SYSTEMTIME t; GetLocalTime(&t);
    int n = wsprintfA(line, "%02d:%02d:%02d %s calls=%u keyboard=%d\r\n", t.wHour, t.wMinute, t.wSecond, api, isX ? cx : cj, kb);
    HANDLE f = CreateFileA("C:\\Users\\Public\\nuvio-gate.log", FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_ALWAYS, 0, NULL);
    if (f != INVALID_HANDLE_VALUE) { DWORD w; WriteFile(f, line, n, &w, NULL); CloseHandle(f); }
#endif
}
