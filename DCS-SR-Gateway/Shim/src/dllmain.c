/*
 * DCS-SRS Voice Gateway shim: webrtc_plugin.dll
 *
 * A transparent proxy for Eagle Dynamics' webrtc_plugin.dll: it exports the same symbols, loads
 * the REAL plugin (renamed webrtc_plugin_orig.dll, or %WEBRTC_SHIM_REAL%) and forwards every call
 * unchanged (thunks.asm tail-jumps to the real function, whatever its signature).
 *
 * In a dedicated server process (--server) it also:
 *   - lets the server's VoiceChat join voice chat (gate bypass + external transport);
 *   - taps each player's decoded voice before VoiceChat's radio filtering;
 *   - hooks wRadio's network radio messages (frequency, modulation, crypto key, PTT);
 *   - mutes the server's own playout;
 *   - loads srs-gateway\srs-gateway.dll and forwards all of the above to it.
 * Each patch checks the code it changes first and does nothing if DCS has changed.
 *
 * Install / uninstall: see ..\README.md. Only on a server you operate.
 */
#define _CRT_SECURE_NO_WARNINGS
#include <windows.h>
#include <stdio.h>
#include <stdint.h>
#include <string.h>

/* from generated_exports.c */
extern const int          g_count;
extern void*              g_real_array[];
extern const char* const  g_names[];

static HMODULE            g_realModule = NULL;
static FILE*              g_log = NULL;
static CRITICAL_SECTION   g_lock;
static long               g_calls[512];   /* per-index call counter for throttling */

/* jmp target used if a real export is somehow missing (never expected). */
uint64_t ShimReturnZero(void) { return 0; }

static void now_stamp(char* out, size_t n) {
    SYSTEMTIME t; GetLocalTime(&t);
    _snprintf_s(out, n, _TRUNCATE, "%02d:%02d:%02d.%03d",
                t.wHour, t.wMinute, t.wSecond, t.wMilliseconds);
}

/* WEBRTC_SHIM_VERBOSE=1 turns on the diagnostic logging and the per-peer PCM recording; off by default so
 * nothing on DCS's voice/radio threads touches the disk in normal use. */
static int g_verbose = 0;

static void log_line(const char* fmt, ...) {
    if (!g_log) return;
    char stamp[32]; now_stamp(stamp, sizeof stamp);
    EnterCriticalSection(&g_lock);
    fprintf(g_log, "[%s t=%-5lu] ", stamp, GetCurrentThreadId());
    va_list ap; va_start(ap, fmt); vfprintf(g_log, fmt, ap); va_end(ap);
    fputc('\n', g_log);
    fflush(g_log);
    LeaveCriticalSection(&g_lock);
}

/*
 * Called by every asm thunk before it forwards. idx selects the export; a1..a4
 * are the first four integer/pointer argument registers at entry (RCX,RDX,R8,R9)
 * - meaningful for the low-frequency setup calls (peer ids, pointers, handles).
 *
 * Throttle: the audio pump (AddSourceSample/Send/AddMixerSample/...) fires every
 * ~20 ms. We log the first 8 calls of each export in full, then only every 1000th,
 * so setup stays legible and the file does not explode.
 */
/*
 * DEDICATED-SERVER EXTERNAL TRANSPORT FIX
 *
 * A client's VoiceChat calls RegisterExternalHandler() (no arguments) from
 * stopStream(false) on mission load; that hooks WebRTC's packet output into the
 * DCS transport. On a gate-patched dedicated server VoiceChat never makes that
 * call, so the server's half of every peer connection can't send and ICE times out
 * after 30 s. In a --server process we therefore call it ourselves, once, right
 * before the first CreatePeerConnection (or again after an Unregister), unless
 * VoiceChat already did.
 */
static int g_isServerProc = 0;
static int g_extRegistered = 0;
static int g_idxCreatePC = -1, g_idxRegExt = -1, g_idxUnregExt = -1;
typedef void (*void_fn)(void);

static int name_index(const char* n) {
    for (int i = 0; i < g_count; ++i) if (strcmp(g_names[i], n) == 0) return i;
    return -1;
}

static void transport_fix(int idx) {
    if (!g_isServerProc) return;
    if (idx == g_idxRegExt)   { g_extRegistered = 1; return; }
    if (idx == g_idxUnregExt) { g_extRegistered = 0; return; }
    if (idx == g_idxCreatePC && !g_extRegistered && g_idxRegExt >= 0) {
        g_extRegistered = 1;
        log_line("transport: server never registered its external handler - calling RegisterExternalHandler() before CreatePeerConnection");
        ((void_fn)g_real_array[g_idxRegExt])();
    }
}

/*
 * PER-PEER AUDIO TAP (--server processes only)
 *
 * VoiceChat registers one webrtc::ICallBack per remote peer with
 * RegisterCallback(int peer, std::unique_ptr<ICallBack>*). Its class is
 * voicechat::VoiceChatCallBack; vtable slot 6 receives that peer's decoded
 * remote audio, shaped like webrtc's AudioTrackSinkInterface::OnData:
 *     void OnAudio(this, const void* pcm, int bits, int sample_rate,
 *                  size_t channels, size_t frames)
 * (VoiceChat accepts 16-bit mono only and then runs its radio processing.)
 * We remember callback object -> peer at RegisterCallback, hook slot 6 of that
 * vtable once (after checking the target references VoiceChat's
 * "OnAudioReady: unsupported format" string), copy every frame out tagged with
 * the peer id, and then call VoiceChat's original, so behaviour is unchanged.
 * The tee runs BEFORE VoiceChat's own enabled/gating checks.
 *
 * With WEBRTC_SHIM_VERBOSE=1 also recorded as raw s16 PCM per peer in %TEMP%\webrtc_tap\peer_<id>_<rate>hz_<ch>ch.pcm
 * plus a log line on the first frame and every 500 frames.
 */
typedef void (*on_audio_fn)(void* self, const void* pcm, int bits, int rate, size_t ch, size_t frames);

#define TAP_MAX 64
static struct { void* obj; int peer; FILE* f; int rate; size_t ch; long frames; } g_tap[TAP_MAX];
static on_audio_fn g_tapOrig = NULL;
static int g_idxRegCb = -1, g_idxOnOffAudio = -1;
static CRITICAL_SECTION g_tapLock;

static int tap_slot_for(void* obj) {
    for (int i = 0; i < TAP_MAX; ++i) if (g_tap[i].obj == obj) return i;
    return -1;
}

/*
 * INCOMING VOICECHAT MESSAGES (--server only): inline hook on
 * VoiceChat+0x13CA20 = OnProcessMessage(VoiceChatManager*, const char* json, size_t len).
 * Verified by its exact first 17 bytes (all position-independent: two movs to the
 * shadow space and four pushes), copied into a trampoline that jumps back to +0x13CA31.
 * Logs each JSON message except SDP/ICE, truncated.
 */

/*
 * SRS GATEWAY BRIDGE (--server only): loads srs-gateway.dll (NativeAOT .NET, DCS-SRS/DCS-SR-Gateway)
 * from %SRS_GATEWAY_DIR% or, by default, <this shim's folder>\srs-gateway, and forwards it the
 * VoiceChat messages, each peer's decoded audio and the game radio state. No DLL = relay off.
 */
typedef int  (*gw_start_fn)(const wchar_t* dir);
typedef void (*gw_msg_fn)(const char* json, int len);
typedef void (*gw_peer_fn)(int peer);
typedef void (*gw_audio_fn)(int peer, const int16_t* pcm, int frames, int rate, int channels);
typedef void (*gw_radio_fn)(uint32_t objectId, int idx, int on, double freq, int mod);
typedef void (*gw_txs_fn)(uint32_t objectId, int cryptoKey, uint32_t keyedRadios);
typedef void (*gw_txf_fn)(uint32_t objectId);
static struct { gw_msg_fn msg; gw_peer_fn closed; gw_audio_fn audio; gw_radio_fn radio; gw_txs_fn txs; gw_txf_fn txf; } g_gw;
static int g_idxClosePeer = -1;
static volatile long g_gatewayWanted = 0;   /* set once the gate is patched; loaded on the next plugin call */

static void gateway_load(void) {
    wchar_t dir[MAX_PATH], path[MAX_PATH];
    if (!GetEnvironmentVariableW(L"SRS_GATEWAY_DIR", dir, MAX_PATH)) {
        HMODULE self = NULL;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                           (LPCWSTR)(void*)gateway_load, &self);
        GetModuleFileNameW(self, dir, MAX_PATH);
        wchar_t* slash = wcsrchr(dir, L'\\');
        if (slash) *slash = 0;
        wcscat_s(dir, MAX_PATH, L"\\srs-gateway");
    }
    _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s\\srs-gateway.dll", dir);
    HMODULE h = LoadLibraryExW(path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!h) { log_line("gateway: %ls not loaded (error %lu) - SRS relay off", path, GetLastError()); return; }
    gw_start_fn start = (gw_start_fn)GetProcAddress(h, "srsgw_start");
    if (!start) { log_line("gateway: srsgw_start missing in %ls", path); return; }
    if (!start(dir)) { log_line("gateway: srsgw_start failed - see %ls\\srs-gateway.log", dir); return; }
    g_gw.closed = (gw_peer_fn)GetProcAddress(h, "srsgw_peer_closed");
    g_gw.audio  = (gw_audio_fn)GetProcAddress(h, "srsgw_peer_audio");
    g_gw.radio  = (gw_radio_fn)GetProcAddress(h, "srsgw_radio_state");
    g_gw.txs    = (gw_txs_fn)GetProcAddress(h, "srsgw_transmit_start");
    g_gw.txf    = (gw_txf_fn)GetProcAddress(h, "srsgw_transmit_finish");
    g_gw.msg    = (gw_msg_fn)GetProcAddress(h, "srsgw_voicechat_message");
    log_line("gateway: started %ls (log: %ls\\srs-gateway.log)", path, dir);
}

typedef void (*procmsg_fn)(void* self, const char* json, size_t len);
static procmsg_fn g_procOrig = NULL;
static const uint8_t k_procPrologue[17] = {0x48,0x89,0x5C,0x24,0x18, 0x48,0x89,0x74,0x24,0x20, 0x57, 0x41,0x54, 0x41,0x55, 0x41,0x56};

static void procmsg_hook(void* self, const char* json, size_t len) {
    static long logged = 0;
    __try {
        if (g_verbose && json && len > 0 && len < 1000000 && logged < 2000 &&
            !strstr(json, "\"sdp\"") && !strstr(json, "candidate")) {
            ++logged;
            log_line("vcmsg: %.*s", (int)(len < 900 ? len : 900), json);
        }
        if (g_gw.msg && json && len > 0 && len < 1000000) g_gw.msg(json, (int)len);
    } __except (EXCEPTION_EXECUTE_HANDLER) {}
    g_procOrig(self, json, len);
}

static void install_procmsg_hook(void) {
    uint8_t* vc = (uint8_t*)GetModuleHandleW(L"VoiceChat.dll");
    if (!vc || g_procOrig) return;
    uint8_t* fn = vc + 0x13CA20;
    if (memcmp(fn, k_procPrologue, sizeof k_procPrologue) != 0) {
        log_line("vcmsg: OnProcessMessage prologue differs - not hooking");
        return;
    }
    uint8_t* tr = (uint8_t*)VirtualAlloc(NULL, 64, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    if (!tr) return;
    memcpy(tr, fn, 17);
    tr[17] = 0xFF; tr[18] = 0x25; *(int32_t*)(tr + 19) = 0;           /* jmp [rip+0] */
    *(uint64_t*)(tr + 23) = (uint64_t)(fn + 17);
    g_procOrig = (procmsg_fn)tr;
    DWORD old;
    if (!VirtualProtect(fn, 17, PAGE_EXECUTE_READWRITE, &old)) return;
    fn[0] = 0xFF; fn[1] = 0x25; *(int32_t*)(fn + 2) = 0;
    *(uint64_t*)(fn + 6) = (uint64_t)&procmsg_hook;
    for (int i = 14; i < 17; ++i) fn[i] = 0x90;
    VirtualProtect(fn, 17, old, &old);
    FlushInstructionCache(GetCurrentProcess(), fn, 17);
    log_line("vcmsg: hooked VoiceChat OnProcessMessage (VoiceChat+0x13CA20)");
}

/*
 * GAME-RADIO NET HOOKS (--server only). The crypto key and real frequency
 * travel in wRadio's net layer, not VoiceChat:
 *   wCommunicator::makeMessageData copies wMessage+0x178 (crypto key) -> wMessageData+0xE0,
 *   remote machines get procVoiceCommStartMessage_asyncnet(const wMessageData&),
 *   transmitter state via procVoiceCommTransmitter_asyncnet(bool on,int,uchar idx,float,double,float,wModulation),
 *   and procVoiceCommFinishMessage_asyncnet(bool, uchar).
 * We swap the matching slots in the exported communicator vtables and log, then call the originals.
 */
typedef void (*vc_start_fn)(void* self, const uint8_t* md);
typedef void (*vc_tx_fn)(void* self, int on, int a, int idx, float f1, double freq, float f2, int mod);
typedef void (*vc_fin_fn)(void* self, int a, int b);
static vc_start_fn g_wrStartOrig = NULL;
static vc_tx_fn g_wrTxOrig[3] = {0};   /* per class: wCommunicator, wHumanCommunicator, wNetVoiceCommunicator */
static vc_fin_fn g_wrFinOrig = NULL;
static void* g_wrTxImpl[3] = {0};

/* comm -> owning MovingObject: wNetVoiceCommunicator ctor stores LinkBase at comm+0x30 set to
 * (MovingObject+0x100) (LinkHost); edCore LinkBase::Set keeps the host pointer at LinkBase+0x10. */

static uint8_t* comm_owner(void* comm) {
    uint8_t* host = NULL;
    __try { host = *(uint8_t**)((uint8_t*)comm + 0x30 + 0x10); } __except (EXCEPTION_EXECUTE_HANDLER) { return NULL; }
    return host ? host - 0x100 : NULL;
}

static int comm_objid(void* comm) {
    uint8_t* obj = comm_owner(comm);
    int id = 0;
    if (obj) { __try { id = *(int32_t*)(obj + 0x1C); } __except (EXCEPTION_EXECUTE_HANDLER) { id = 0; } }
    return id;
}

static void wr_start_hook(void* self, const uint8_t* md) {
    __try {
        if (g_verbose) log_line("wradio: START obj=%d comm=%p i0=%d i4=%d q8=%016llX q10=%016llX i18=%d i1C=%d d_D8=%.3f CRYPTO_KEY(E0)=%d bE4=%u bitsE8=%08X",
                 comm_objid(self), self, *(int*)(md + 0), *(int*)(md + 4), *(unsigned long long*)(md + 8), *(unsigned long long*)(md + 0x10),
                 *(int*)(md + 0x18), *(int*)(md + 0x1C), *(double*)(md + 0xD8), *(int*)(md + 0xE0),
                 (unsigned)md[0xE4], *(unsigned*)(md + 0xE8));
        if (g_gw.txs) g_gw.txs((uint32_t)comm_objid(self), *(int*)(md + 0xE0), *(uint32_t*)(md + 0xE8));
    } __except (EXCEPTION_EXECUTE_HANDLER) {}
    g_wrStartOrig(self, md);
}
static void wr_fin_hook(void* self, int a, int b) {
    if (g_verbose) log_line("wradio: FINISH obj=%d comm=%p a=%d b=%u", comm_objid(self), self, a & 0xFF, (unsigned)(b & 0xFF));
    if (g_gw.txf) g_gw.txf((uint32_t)comm_objid(self));
    g_wrFinOrig(self, a, b);
}
#define WR_TX_HOOK(n) static void wr_tx_hook##n(void* self, int on, int a, int idx, float f1, double freq, float f2, int mod) { \
    if (g_verbose) log_line("wradio: TX-STATE obj=%d cls=%d comm=%p on=%d a=%d idx=%u f1=%.3f freq=%.0f f2=%.3f mod=%d", comm_objid(self), n, self, on & 0xFF, a, (unsigned)(idx & 0xFF), f1, freq, f2, mod); \
    if (g_gw.radio) g_gw.radio((uint32_t)comm_objid(self), idx & 0xFF, on & 0xFF, freq, mod); \
    g_wrTxOrig[n](self, on, a, idx, f1, freq, f2, mod); }
WR_TX_HOOK(0) WR_TX_HOOK(1) WR_TX_HOOK(2)
static void* g_wrTxHooks[3] = { (void*)wr_tx_hook0, (void*)wr_tx_hook1, (void*)wr_tx_hook2 };

static int swap_slot(void** vt, int maxSlots, void* target, void* hook, void** orig) {
    int n = 0;
    for (int i = 0; i < maxSlots; ++i) {
        if (vt[i] == target) {
            DWORD old;
            if (VirtualProtect(&vt[i], sizeof(void*), PAGE_READWRITE, &old)) {
                if (orig && !*orig) *orig = vt[i];
                vt[i] = hook;
                VirtualProtect(&vt[i], sizeof(void*), old, &old);
                ++n;
            }
        }
    }
    return n;
}

static void install_wradio_hooks(void) {
    HMODULE wr = GetModuleHandleW(L"wRadio.dll");
    if (!wr) { log_line("wradio: wRadio.dll not loaded"); return; }
    void* start = (void*)GetProcAddress(wr, "?procVoiceCommStartMessage_asyncnet@wCommunicator@@UEAAXAEBUwMessageData@@@Z");
    void* fin   = (void*)GetProcAddress(wr, "?procVoiceCommFinishMessage_asyncnet@wCommunicator@@UEAAX_NE@Z");
    g_wrTxImpl[0] = (void*)GetProcAddress(wr, "?procVoiceCommTransmitter_asyncnet@wCommunicator@@UEAAX_NHEMNMW4wModulation@@@Z");
    g_wrTxImpl[2] = (void*)GetProcAddress(wr, "?procVoiceCommTransmitter_asyncnet@wNetVoiceCommunicator@@UEAAX_NHEMNMW4wModulation@@@Z");
    const char* vtn[3] = { "??_7wCommunicator@@6B@", "??_7wHumanCommunicator@@6B@", "??_7wNetVoiceCommunicator@@6B@" };
    for (int c = 0; c < 3; ++c) {
        void** vt = (void**)GetProcAddress(wr, vtn[c]);
        if (!vt) { log_line("wradio: no %s", vtn[c]); continue; }
        int s = start ? swap_slot(vt, 200, start, (void*)wr_start_hook, (void**)&g_wrStartOrig) : 0;
        int f = fin ? swap_slot(vt, 200, fin, (void*)wr_fin_hook, (void**)&g_wrFinOrig) : 0;
        int t = 0;
        for (int k = 0; k < 3; ++k)   /* class may use the base or its own override */
            if (g_wrTxImpl[k]) { int r = swap_slot(vt, 200, g_wrTxImpl[k], g_wrTxHooks[c], (void**)&g_wrTxOrig[c]); t += r; }
        log_line("wradio: %s slots hooked start=%d finish=%d tx=%d", vtn[c], s, f, t);
    }
}

/*
 * SERVER PLAYOUT MUTE (--server only; WEBRTC_SHIM_SERVER_PLAYOUT=1 keeps it audible): the dedicated
 * server mixes and plays every peer it receives out of a real device. Playout must keep running, because its
 * 10 ms pull drives decoding and so the tap, so instead of stopping it we set ED's digital SetPlayoutGain
 * (ADM vtable +0x280) to 0 after every StartPlayout/SetPlayoutGain VoiceChat makes. Applied from the tap thread.
 */
static int g_idxPlayGain = -1, g_idxStartPlay = -1, g_keepPlayout = 0;
static volatile long g_needMute = 1;
typedef int (*gain_fn)(float);
static int g_idxSetPlayDev = -1, g_idxPlayDevCount = -1, g_idxPlayDevData = -1;
static void log_playout_devices(void) {
    static int done = 0;
    if (done++ || g_idxPlayDevCount < 0 || g_idxPlayDevData < 0) return;
    typedef int (*cnt_fn)(void); typedef int (*dat_fn)(int, char*, char*);
    __try {
        int n = ((cnt_fn)g_real_array[g_idxPlayDevCount])();
        log_line("devices: %d playout devices", n);
        for (int i = 0; i < n && i < 32; ++i) {
            char name[512] = {0}, guid[512] = {0};
            int r = ((dat_fn)g_real_array[g_idxPlayDevData])(i, name, guid);
            char clean[200]; int k = 0;
            for (int j = 0; j < 400 && k < 199; ++j) { unsigned char c = (unsigned char)name[j]; if (!c && (j + 1 >= 400 || !name[j + 1])) break; if (c >= 32 && c < 127) clean[k++] = (char)c; }
            clean[k] = 0;
            log_line("devices: playout[%d] r=%d name=\"%s\"", i, r, clean);
        }
    } __except (EXCEPTION_EXECUTE_HANDLER) { log_line("devices: enumeration failed"); }
}

static void playout_mute_now(void) {
    if (!g_isServerProc || g_keepPlayout || g_idxPlayGain < 0) return;
    if (InterlockedExchange(&g_needMute, 0) == 0) return;
    int r = ((gain_fn)g_real_array[g_idxPlayGain])(0.0f);
    log_line("mute: SetPlayoutGain(0.0) on server -> %d", r);
}

static void tap_hook(void* self, const void* pcm, int bits, int rate, size_t ch_in, size_t frames_in) {
    playout_mute_now();
    /* VoiceChat reads channels/frames as 32-bit ints: ignore any upper garbage */
    size_t ch = (uint32_t)ch_in, frames = (uint32_t)frames_in;
    int gwPeer = -1;
    EnterCriticalSection(&g_tapLock);
    int s = tap_slot_for(self);
    if (s >= 0) gwPeer = g_tap[s].peer;
    if (g_verbose && s >= 0 && pcm && frames > 0 && frames < 48000 && ch >= 1 && ch <= 2 && bits == 16) {
        if (!g_tap[s].f || g_tap[s].rate != rate || g_tap[s].ch != ch) {
            if (g_tap[s].f) fclose(g_tap[s].f);
            wchar_t dir[MAX_PATH], path[MAX_PATH];
            if (!GetEnvironmentVariableW(L"TEMP", dir, MAX_PATH)) wcscpy_s(dir, MAX_PATH, L".");
            _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s\\webrtc_tap", dir);
            CreateDirectoryW(path, NULL);
            _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s\\webrtc_tap\\peer_%d_%dhz_%zuch.pcm",
                         dir, g_tap[s].peer, rate, ch);
            g_tap[s].f = _wfopen(path, L"ab");
            g_tap[s].rate = rate; g_tap[s].ch = ch;
            log_line("tap: peer %d first audio: %d-bit %d Hz %zu ch, %zu frames/callback -> %ls",
                     g_tap[s].peer, bits, rate, ch, frames, path);
        }
        if (g_tap[s].f) fwrite(pcm, 2 * ch, frames, g_tap[s].f);
        if ((++g_tap[s].frames % 500) == 0) {
            const int16_t* p = (const int16_t*)pcm; int peak = 0;
            for (size_t i = 0; i < frames * ch; ++i) { int v = p[i] < 0 ? -p[i] : p[i]; if (v > peak) peak = v; }
            log_line("tap: peer %d callbacks=%ld last peak=%d", g_tap[s].peer, g_tap[s].frames, peak);
            fflush(g_tap[s].f);
        }
    }
    LeaveCriticalSection(&g_tapLock);
    if (g_gw.audio && gwPeer >= 0 && pcm && bits == 16 && frames > 0 && frames < 48000)
        g_gw.audio(gwPeer, (const int16_t*)pcm, (int)frames, rate, (int)ch);
    g_tapOrig(self, pcm, bits, rate, ch_in, frames_in);
}

/* does code at fn reference the ASCII string `s` via `lea r8,[rip+rel32]` within n bytes? */
static int code_refs_string(uint8_t* fn, size_t n, const char* s) {
    size_t sl = strlen(s);
    for (size_t i = 0; i + 7 <= n; ++i) {
        uint8_t* q = fn + i;
        if (q[0] == 0x4C && q[1] == 0x8D && q[2] == 0x05) {
            uint8_t* t = q + 7 + *(int32_t*)(q + 3);
            if (!IsBadReadPtr(t, sl) && memcmp(t, s, sl) == 0) return 1;
        }
    }
    return 0;
}

static void tap_register(int peer, void** uptr) {
    if (!g_isServerProc || !uptr || !*uptr) return;
    void* obj = *uptr;
    void** vtbl = *(void***)obj;
    HMODULE vc = GetModuleHandleW(L"VoiceChat.dll");
    if (!vc) return;
    EnterCriticalSection(&g_tapLock);
    if (!g_tapOrig) {
        uint8_t* fn = (uint8_t*)vtbl[6];
        if (!code_refs_string(fn, 0xC0, "OnAudioReady: unsupported format")) {
            log_line("tap: callback vtable slot 6 (%p) is not VoiceChat's OnAudioReady - not hooking", fn);
        } else {
            DWORD old;
            if (VirtualProtect(&vtbl[6], sizeof(void*), PAGE_READWRITE, &old)) {
                g_tapOrig = (on_audio_fn)fn;
                vtbl[6] = (void*)&tap_hook;
                VirtualProtect(&vtbl[6], sizeof(void*), old, &old);
                log_line("tap: hooked VoiceChatCallBack::OnAudioReady (VoiceChat+0x%llX) via vtable VoiceChat+0x%llX",
                         (unsigned long long)(fn - (uint8_t*)vc), (unsigned long long)((uint8_t*)vtbl - (uint8_t*)vc));
            }
        }
    }
    int s = tap_slot_for(obj);
    if (s < 0) {   /* reuse a slot of the same peer (reconnect) or a free one */
        for (int i = 0; i < TAP_MAX && s < 0; ++i) if (g_tap[i].obj && g_tap[i].peer == peer) s = i;
        for (int i = 0; i < TAP_MAX && s < 0; ++i) if (!g_tap[i].obj) s = i;
    }
    if (s >= 0) {
        if (g_tap[s].f && g_tap[s].peer != peer) { fclose(g_tap[s].f); g_tap[s].f = NULL; }
        g_tap[s].obj = obj; g_tap[s].peer = peer;
        log_line("tap: peer %d callback object %p", peer, obj);
        /* per-peer delivery is off by default (PeerWrapper+0x7B; nothing in DCS ever turns it on) */
        if (g_tapOrig && g_idxOnOffAudio >= 0) {
            typedef int (*onoff_fn)(int, int);
            int r = ((onoff_fn)g_real_array[g_idxOnOffAudio])(peer, 1);
            log_line("tap: OnOffOnAudioDataCallback(%d, 1) -> %d", peer, r);
        }
    }
    LeaveCriticalSection(&g_tapLock);
}

void LogCall(int idx, void* a1, void* a2, void* a3, void* a4) {
    long c;
    if (g_gatewayWanted && InterlockedExchange(&g_gatewayWanted, 0)) gateway_load();
    transport_fix(idx);
    if (idx == g_idxRegCb) tap_register((int)(intptr_t)a1, (void**)a2);
    if (g_gw.closed && idx == g_idxClosePeer) g_gw.closed((int)(intptr_t)a1);
    if (g_isServerProc && (idx == g_idxPlayGain || idx == g_idxStartPlay)) g_needMute = 1;
    if (g_verbose && g_isServerProc && idx == g_idxSetPlayDev) log_playout_devices();
    EnterCriticalSection(&g_lock);
    c = (idx >= 0 && idx < 512) ? ++g_calls[idx] : 0;
    LeaveCriticalSection(&g_lock);

    if (!g_verbose) return;
    if (c > 8 && (c % 1000) != 0) return;

    const char* name = (idx >= 0 && idx < g_count) ? g_names[idx] : "?";
    if (c > 8)
        log_line("%s  (#%ld)  a1=%p a2=%p a3=%p a4=%p", name, c, a1, a2, a3, a4);
    else
        log_line("%s  a1=%p a2=%p a3=%p a4=%p", name, a1, a2, a3, a4);
}

/* linker-provided base of this module; lets GetModuleFileNameW find OUR dll. */
extern IMAGE_DOS_HEADER __ImageBase;

static void build_sibling_path(wchar_t* out, size_t n, const wchar_t* leaf) {
    wchar_t self[MAX_PATH]; GetModuleFileNameW((HMODULE)&__ImageBase, self, MAX_PATH);
    wchar_t* slash = wcsrchr(self, L'\\');
    if (slash) *(slash + 1) = 0; else self[0] = 0;
    _snwprintf_s(out, n, _TRUNCATE, L"%s%s", self, leaf);
}

static void open_log(void) {
    wchar_t path[MAX_PATH];
    DWORD k = GetEnvironmentVariableW(L"WEBRTC_SHIM_LOG", path, MAX_PATH);
    if (k == 0 || k >= MAX_PATH) {
        wchar_t tmp[MAX_PATH];
        if (GetEnvironmentVariableW(L"TEMP", tmp, MAX_PATH))
            _snwprintf_s(path, MAX_PATH, _TRUNCATE, L"%s\\webrtc_shim.log", tmp);
        else
            wcscpy_s(path, MAX_PATH, L"webrtc_shim.log");
    }
    g_log = _wfopen(path, L"a");
}

static int load_real(void) {
    wchar_t path[MAX_PATH];
    DWORD k = GetEnvironmentVariableW(L"WEBRTC_SHIM_REAL", path, MAX_PATH);
    if (k == 0 || k >= MAX_PATH)
        build_sibling_path(path, MAX_PATH, L"webrtc_plugin_orig.dll");

    g_realModule = LoadLibraryExW(path, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (!g_realModule) {
        /* Degrade safely: every export becomes a no-op returning 0, so a missing
         * real plugin logs FATAL instead of crashing on the first forwarded call. */
        for (int i = 0; i < g_count; ++i) g_real_array[i] = (void*)&ShimReturnZero;
        log_line("FATAL: could not load real plugin (err=%lu) path=%ls", GetLastError(), path);
        return 0;
    }
    int ok = 0, miss = 0;
    for (int i = 0; i < g_count; ++i) {
        FARPROC p = GetProcAddress(g_realModule, g_names[i]);
        if (p) { g_real_array[i] = (void*)p; ++ok; }
        else   { g_real_array[i] = (void*)&ShimReturnZero; ++miss;
                 log_line("WARN: missing real export %s", g_names[i]); }
    }
    log_line("loaded real plugin: %ls  (resolved %d/%d, missing %d)", path, ok, g_count, miss);
    return 1;
}

/*
 * DEDICATED-SERVER VOICE GATE BYPASS
 *
 * VoiceChat.dll's init (tail-called from its `initialize` export) reads two
 * globalConfig booleans and, if either is true, skips the whole WebRTC setup and
 * marks itself "User type: dedicated server" (signalling relay only):
 *
 *     lea  rdx,["servermode"] ; Config::get ; Config::pop(bool*) ; cmp b,[rbp+x],0 ; jne SKIP
 *     lea  rdx,["norender"]   ; Config::get ; Config::pop(bool*) ; cmp b,[rbp+x],0 ; jne SKIP
 *
 * A GUI-hosted server (a player hosting) has both false, runs the WebRTC init,
 * and becomes "User type: GUI-server" in onPeerConnect. Here we NOP those two
 * `jne` so a dedicated server runs the same init; Lua then calls onPeerConnect /
 * startStream for it (GameGUI.lua, which does that on a GUI host, never runs on
 * a dedicated server).
 *
 * Found by pattern, never by fixed offset: the lea must point at the exact
 * string and the jne must follow within a few instructions. Anything unexpected
 * -> log and patch nothing. Only in processes started with --server, and
 * disabled entirely with WEBRTC_SHIM_NO_GATE=1.
 */
static int is_dedicated_process(void) {
    wchar_t v[8];
    if (GetEnvironmentVariableW(L"WEBRTC_SHIM_NO_GATE", v, 8)) return 0;
    const wchar_t* cmd = GetCommandLineW();
    return cmd && wcsstr(cmd, L"--server") != NULL;
}

static int find_text(HMODULE m, uint8_t** base, size_t* size) {
    uint8_t* b = (uint8_t*)m;
    IMAGE_DOS_HEADER* dos = (IMAGE_DOS_HEADER*)b;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return 0;
    IMAGE_NT_HEADERS64* nt = (IMAGE_NT_HEADERS64*)(b + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE) return 0;
    IMAGE_SECTION_HEADER* s = IMAGE_FIRST_SECTION(nt);
    for (int i = 0; i < nt->FileHeader.NumberOfSections; ++i, ++s) {
        if (memcmp(s->Name, ".text", 6) == 0) {
            *base = b + s->VirtualAddress;
            *size = s->Misc.VirtualSize;
            return 1;
        }
    }
    return 0;
}

/* Returns the address of the 6-byte `jne rel32` guarded by config key `key`, or NULL. */
static uint8_t* find_gate(HMODULE m, uint8_t* text, size_t n, const char* key) {
    IMAGE_NT_HEADERS64* nt = (IMAGE_NT_HEADERS64*)((uint8_t*)m + ((IMAGE_DOS_HEADER*)m)->e_lfanew);
    uint8_t* img_end = (uint8_t*)m + nt->OptionalHeader.SizeOfImage;
    uint8_t* hit = NULL;
    int hits = 0;
    size_t klen = strlen(key) + 1;          /* include NUL: exact string match */
    for (size_t i = 0; i + 7 + 48 < n; ++i) {
        uint8_t* p = text + i;
        if (p[0] != 0x48 || p[1] != 0x8D || p[2] != 0x15) continue;   /* lea rdx,[rip+rel32] */
        int32_t rel = *(int32_t*)(p + 3);
        uint8_t* target = p + 7 + rel;
        if (target < (uint8_t*)m || target + klen > img_end) continue;
        if (memcmp(target, key, klen) != 0) continue;
        /* within 48 bytes: cmp byte ptr [rbp+disp8],0 ; jne rel32 */
        for (int j = 7; j < 48; ++j) {
            uint8_t* q = p + j;
            if (q[0] == 0x80 && q[1] == 0x7D && q[3] == 0x00 && q[4] == 0x0F && q[5] == 0x85) {
                hit = q + 4; ++hits; break;
            }
        }
    }
    return hits == 1 ? hit : NULL;          /* ambiguous or absent -> refuse */
}

static int patch_gate_now(void) {
    HMODULE vc = GetModuleHandleW(L"VoiceChat.dll");
    if (!vc) return 0;
    uint8_t* text; size_t n;
    if (!find_text(vc, &text, &n)) { log_line("gate: VoiceChat .text not found, not patching"); return 1; }
    uint8_t* g1 = find_gate(vc, text, n, "servermode");
    uint8_t* g2 = find_gate(vc, text, n, "norender");
    if (!g1 || !g2) {
        log_line("gate: pattern not found (servermode=%p norender=%p) - DCS version changed? not patching", g1, g2);
        return 1;
    }
    /* both jumps must go to the same skip block */
    uint8_t* t1 = g1 + 6 + *(int32_t*)(g1 + 2);
    uint8_t* t2 = g2 + 6 + *(int32_t*)(g2 + 2);
    if (t1 != t2) { log_line("gate: jump targets differ (%p vs %p), not patching", t1, t2); return 1; }

    static const uint8_t nop6[6] = { 0x66, 0x0F, 0x1F, 0x44, 0x00, 0x00 };
    DWORD old;
    uint8_t* lo = g1 < g2 ? g1 : g2;
    uint8_t* hi = g1 < g2 ? g2 : g1;
    if (!VirtualProtect(lo, (SIZE_T)(hi - lo) + 6, PAGE_EXECUTE_READWRITE, &old)) {
        log_line("gate: VirtualProtect failed err=%lu", GetLastError()); return 1;
    }
    memcpy(g1, nop6, 6);
    memcpy(g2, nop6, 6);
    VirtualProtect(lo, (SIZE_T)(hi - lo) + 6, old, &old);
    FlushInstructionCache(GetCurrentProcess(), lo, (SIZE_T)(hi - lo) + 6);
    log_line("gate: PATCHED VoiceChat dedicated-server gate (servermode jne @VoiceChat+0x%llX, norender jne @VoiceChat+0x%llX)",
             (unsigned long long)(g1 - (uint8_t*)vc), (unsigned long long)(g2 - (uint8_t*)vc));
    install_procmsg_hook();
    install_wradio_hooks();
    g_gatewayWanted = 1;   /* loaded from LogCall: this can run inside DllMain (loader lock) */
    return 1;
}

/* VoiceChat.dll normally is already mapped (we are its import). If not, retry
 * briefly from a thread; its `initialize` export runs seconds later. */
static DWORD WINAPI gate_thread(LPVOID unused) {
    (void)unused;
    for (int i = 0; i < 30000; ++i) { if (patch_gate_now()) return 0; Sleep(1); }
    log_line("gate: VoiceChat.dll never appeared, not patching");
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved) {
    (void)hinst; (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        InitializeCriticalSection(&g_lock);
        open_log();
        log_line("==== webrtc_plugin shim attached, pid=%lu ====", GetCurrentProcessId());
        load_real();
        g_isServerProc = is_dedicated_process();
        g_idxCreatePC  = name_index("CreatePeerConnection");
        g_idxRegExt    = name_index("RegisterExternalHandler");
        g_idxUnregExt  = name_index("UnRegisterExternalHandler");
        g_idxRegCb     = name_index("RegisterCallback");
        g_idxOnOffAudio = name_index("OnOffOnAudioDataCallback");
        g_idxPlayGain   = name_index("SetPlayoutGain");
        g_idxStartPlay  = name_index("StartPlayout");
        g_idxSetPlayDev = name_index("SetPlayoutDevice");
        g_idxClosePeer  = name_index("ClosePeerConnection");
        g_idxPlayDevCount = name_index("GetPlayoutDevicesCount");
        g_idxPlayDevData  = name_index("GetPlayoutDeviceData");
        { wchar_t v[8]; g_verbose = GetEnvironmentVariableW(L"WEBRTC_SHIM_VERBOSE", v, 8) > 0 && v[0] == L'1'; }
        { wchar_t v[8]; g_keepPlayout = GetEnvironmentVariableW(L"WEBRTC_SHIM_SERVER_PLAYOUT", v, 8) > 0 && v[0] == L'1'; }
        InitializeCriticalSection(&g_tapLock);
        if (g_isServerProc && !patch_gate_now()) {
            HANDLE h = CreateThread(NULL, 0, gate_thread, NULL, 0, NULL);
            if (h) CloseHandle(h);
        }
    } else if (reason == DLL_PROCESS_DETACH) {
        log_line("==== shim detached ====");
        if (g_log) { fclose(g_log); g_log = NULL; }
    }
    return TRUE;
}
