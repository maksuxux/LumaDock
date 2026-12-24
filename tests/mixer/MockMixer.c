// Linux/Mono test double. COM interface positions follow the Windows SDK.
// Identical instance IDs recur across devices, independently of enumeration order.
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdatomic.h>

typedef void *P;
typedef int H;
typedef struct { P *slots; int index; } Object;
typedef struct { uint32_t first; uint16_t second, third; uint8_t tail[8]; } Guid;
_Static_assert(sizeof(Guid) == 16, "GUID size");
static const Guid unknown = {0,0,0,{0xc0,0,0,0,0,0,0,0x46}};
static const Guid clsEnumerator = {0xbcde0395,0xe52f,0x467c,{0x8e,0x3d,0xc4,0x57,0x92,0x91,0x69,0x2e}};
static const Guid iidEnumerator = {0xa95664d2,0x9614,0x4f35,{0xa7,0x46,0xde,0x8d,0xb6,0x36,0x17,0xe6}};
static const Guid manager2 = {0x77aa99a0,0x1bd6,0x484f,{0x8b,0xc7,0x2c,0x65,0x4c,0x9a,0x9b,0x6f}};
static const Guid session1 = {0xf4b1a599,0x7266,0x4319,{0xa8,0xca,0xe7,0x0a,0xcb,0x11,0xe8,0xcd}};
static const Guid session2 = {0xbfb7ff88,0x7239,0x4fc9,{0x8f,0xa2,0x07,0xc9,0x50,0xbe,0x9c,0x6d}};
static const Guid simpleVolume = {0x87ce5498,0x68d6,0x44e5,{0x92,0x15,0x6d,0xa4,0x7e,0xf8,0x83,0xd8}};
static int same(const Guid *actual, const Guid *expected) {
    return actual && memcmp(actual, expected, sizeof(Guid)) == 0;
}
enum { N = 5, OK = 0, NO = 1, FAIL = -1 };
static atomic_int refs, inits, polls, writes, reversed, device, failGlobal;
static atomic_int labels, replacement;
static atomic_int removed = -1, failed = -1;
static atomic_int volume[N] = {25, 70, 40, 55, 15}, muted[N];
static const char *names[N] = {"Music", "Browser", "System", "Idle", "Expired"};
static const int pid[N] = {810001, 810002, 0, 810003, 810004};
static const int state[N] = {1, 1, 1, 0, 2};

void Reverse(int flag) { reversed = flag; }
void Labels(int mode) { labels = mode; }
void ReplaceMusic(int flag) { replacement = flag; }
void Device(int number) { device = number; }
void Remove(int i) { removed = i; }
void FailSession(int i) { failed = i; }
void FailGlobal(int flag) { failGlobal = flag; }
int Vol(int i) { return i >= 0 && i < N ? volume[i] : -1; }
int Muted(int i) { return i >= 0 && i < N ? muted[i] : -1; }
int Polls(void) { return polls; }
int Writes(void) { return writes; }
int RefCount(void) { return refs; }
int InitCount(void) { return inits; }
H CoInitializeEx(P reserved, unsigned mode) {
    if (reserved || mode != 0) return FAIL; // MTA
    ++inits;
    return OK;
}
void CoUninitialize(void) { --inits; }

// The Mono harness frees the UTF-16LE results with Marshal.FreeCoTaskMem.
static H text(const char *ascii, P *result) {
    size_t n = strlen(ascii);
    unsigned char *p = calloc(n+1, 2);
    *result = p;
    if (!p) return FAIL;
    for (size_t i=0; i<n; ++i) p[i*2] = (unsigned char)ascii[i];
    return OK;
}
static H numbered(const char *prefix, int n, P *result) {
    char buf[64];
    snprintf(buf, sizeof buf, "%s-%d", prefix, n);
    return text(buf, result);
}
static unsigned add(Object *o) { (void)o; ++refs; return 2; }
static unsigned release(Object *o) { (void)o; --refs; return 1; }
static H give(Object *o, P *out) {
    *out = o;
    if (!o) return FAIL;
    add(o);
    return OK;
}
static H query(Object *self, const Guid *id, P *out);
#define BASE query, add, release
#define SINGLE(name, ...) static P name##_slots[] = {BASE, __VA_ARGS__}; \
                          static Object name = {name##_slots, -1}
#define PER_APP(name, ...) static P name##_slots[] = {BASE, __VA_ARGS__}; \
    static Object name[N] = {{name##_slots,0},{name##_slots,1},{name##_slots,2}, \
                             {name##_slots,3},{name##_slots,4}}

static H setVolume(Object *o, float scalar, P context) {
    (void)context;
    if (!(scalar >= 0 && scalar <= 1)) return FAIL;
    volume[o->index] = (int)(scalar*100 + 0.5f);
    ++writes;
    return OK;
}
static H getVolume(Object *o, float *out) { *out = volume[o->index]/100.0f; return OK; }
static H setMute(Object *o, int enabled, P context) {
    (void)context;
    muted[o->index] = !!enabled;
    ++writes;
    return OK;
}
static H getMute(Object *o, int *out) { *out = muted[o->index]; return OK; }
PER_APP(simple, setVolume, getVolume, setMute, getMute);

static H getState(Object *o, int *out) { *out = state[o->index]; return OK; }
static H getDisplayName(Object *o, P *out) {
    if (o->index==1 && labels==1) return text("Music", out);
    if (o->index==0 && labels==2) return text("", out);
    return text(names[o->index], out);
}
static H getIdentifier(Object *o, P *out) { return numbered("app", o->index, out); }
static H getInstance(Object *o, P *out) {
    if (o->index==0 && replacement) return text("session-0-new", out);
    return numbered("session", o->index, out);
}
static H getPid(Object *o, unsigned *out) { *out = pid[o->index]; return OK; }
static H isSystem(Object *o) { return o->index == 2 ? OK : NO; }
PER_APP(control, getState, getDisplayName, 0,0,0,0,0,0,0,
        getIdentifier, getInstance, getPid, isSystem, 0);

static H query(Object *self, const Guid *id, P *out) {
    int i = self->index;
    if (same(id, &unknown)) return give(i >= 0 ? &control[i] : self, out);
    if (i >= 0) {
        if (same(id, &session2) || same(id, &session1)) return give(&control[i], out);
        if (same(id, &simpleVolume)) return give(&simple[i], out);
    }
    return give(NULL, out);
}
static H getCount(Object *o, int *out) {
    (void)o;
    int skip = removed;
    *out = N - (skip >= 0 && skip < N);
    return OK;
}
static H getSession(Object *o, int index, P *out) {
    (void)o;
    int reverse = reversed, skip = removed;
    for (int j=0; j<N; ++j) {
        int i = reverse ? N - 1 - j : j;
        if (i == skip) continue;
        if (index-- == 0) return give(i == failed ? NULL : &control[i], out);
    }
    return give(NULL, out);
}
SINGLE(sessions, getCount, getSession);
static H getEnumerator(Object *o, P *out) { (void)o; return give(&sessions, out); }
SINGLE(manager, 0, 0, getEnumerator);

static H activate(Object *o, const Guid *id, unsigned ctx, P args, P *out) {
    (void)o; (void)ctx; (void)args;
    return give(same(id, &manager2) ? &manager : NULL, out);
}
static H getId(Object *o, P *out) { (void)o; return numbered("device", device, out); }
SINGLE(endpoint, activate, 0, getId);
static H getDefault(Object *o, int flow, int role, P *out) {
    (void)o; (void)role;
    return give(flow == 0 && !failGlobal ? &endpoint : NULL, out);
}
SINGLE(enumerator, 0, getDefault);
H CoCreateInstance(const Guid *cls, P outer, unsigned ctx, const Guid *id, P *out) {
    (void)ctx;
    ++polls;
    return give(!outer && same(cls, &clsEnumerator) && same(id, &iidEnumerator) ? &enumerator : NULL, out);
}
