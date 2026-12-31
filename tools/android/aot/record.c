// Records which methods the running Mono runtime compiled, as a profile its AOT compiler reads (docs/android.md, "Compiled
// ahead of time"). The runtime loads it itself: MONO_PROFILE=aot:<output file>. A file "<output>.save" asks for a dump.
//   $ANDROID_HOME/ndk/<version>/toolchains/llvm/prebuilt/linux-x86_64/bin/x86_64-linux-android29-clang -shared -fPIC -O2
//       -Wl,--unresolved-symbols=ignore-all -o libmono-profiler-aot.so record.c -llog
#include <android/log.h>
#include <pthread.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
typedef struct _M M;
typedef struct _C C;
typedef struct _I I;
typedef struct _T T;
typedef struct _S S;
typedef struct _P P;
typedef void *H;
typedef struct {
    int32_t id;
    uint32_t argc : 22;
    uint32_t open : 1;
    T *argv[];
} GI;
typedef struct {
    GI *cls, *mth;
} GC;
extern H mono_profiler_create(P *);
extern void mono_profiler_set_jit_done_callback(H, void (*)(P *, M *, void *));
extern void mono_profiler_set_inline_method_callback(H, void (*)(P *, M *, M *));
extern uint32_t mono_method_get_token(M *);
extern C *mono_method_get_class(M *);
extern const char *mono_method_get_name(M *);
extern S *mono_method_signature(M *);
extern char *mono_signature_full_name(S *);
extern uint32_t mono_signature_get_param_count(S *);
extern GC *mono_method_get_context(M *);
extern GC *mono_class_get_context(C *);
extern I *mono_class_get_image(C *);
extern C *mono_class_get_nesting_type(C *);
extern const char *mono_class_get_name(C *), *mono_class_get_namespace(C *);
extern T *mono_class_get_type(C *);
extern int mono_type_get_type(T *);
extern C *mono_class_from_mono_type(T *);
extern const char *mono_image_get_guid(I *), *mono_image_get_name(I *);
extern void *mono_get_root_domain(void), *mono_thread_attach(void *);
extern void mono_free(void *);
static P *const self = (P *)1;
static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;
static M **seen;
static int nseen, cap;
static char out[512];
static FILE *f;
static int next_id;
// pointer -> id
static struct {
    void *p;
    int id;
} *map;
static int mcap, mn;
static int *slot(void *p) {
    unsigned h = (unsigned)(((uintptr_t)p >> 3) * 2654435761u) & (mcap - 1);
    while (map[h].p && map[h].p != p) h = (h + 1) & (mcap - 1);
    if (!map[h].p) {
        map[h].p = p;
        map[h].id = -1;
        mn++;
    }
    return &map[h].id;
}
static void add(M *m) {
    pthread_mutex_lock(&lock);
    if (nseen == cap) {
        cap = cap ? cap * 2 : 65536;
        seen = realloc(seen, cap * sizeof *seen);
    }
    seen[nseen++] = m;
    pthread_mutex_unlock(&lock);
}
static void jit(P *p, M *m, void *j) { add(m); }
static void inl(P *p, M *m, M *in) { add(in); }
static void i4(int v) { fwrite(&v, 4, 1, f); }
static void str(const char *s) {
    int n = strlen(s);
    i4(n);
    fwrite(s, 1, n, f);
}
static void rec(int t, int id) {
    fputc(t, f);
    i4(id);
}
static int image(I *im) {
    int *s = slot(im);
    if (*s >= 0) return *s;
    const char *g = mono_image_get_guid(im);
    if (!g) return -1;
    int id = next_id++;
    *s = id;
    rec(1, id);
    str(mono_image_get_name(im));
    str(g);
    return id;
}
static int cls(C *);
static int inst(GI *g) {
    int ids[64];
    if (g->argc > 64) return -1;
    for (int i = 0; i < g->argc; i++) {
        int t = mono_type_get_type(g->argv[i]);
        if (!((t >= 2 && t <= 14) || t == 0x11 || t == 0x12 || t == 0x15 || t == 0x18 || t == 0x19 || t == 0x1c)) return -1;
        if ((ids[i] = cls(mono_class_from_mono_type(g->argv[i]))) < 0) return -1;
    }
    int id = next_id++;
    rec(3, id);
    i4(g->argc);
    for (int i = 0; i < g->argc; i++) i4(ids[i]);
    return id;
}
static int cls(C *c) {
    int *s = slot(c);
    if (*s >= 0) return *s;
    int im = image(mono_class_get_image(c)), gi = -1;
    if (im < 0) return -1;
    if (mono_type_get_type(mono_class_get_type(c)) == 0x15 && (gi = inst(mono_class_get_context(c)->cls)) < 0) return -1;
    char n[2048];
    C *o = mono_class_get_nesting_type(c);
    if (o)
        snprintf(n, sizeof n, "%s.%s/%s", mono_class_get_namespace(o), mono_class_get_name(o), mono_class_get_name(c));
    else
        snprintf(n, sizeof n, "%s.%s", mono_class_get_namespace(c), mono_class_get_name(c));
    int id = next_id++;
    rec(2, id);
    fputc(0x12, f);
    i4(im);
    i4(gi);
    str(n);
    *slot(c) = id;
    return id;
}
static void save(void) {
    pthread_mutex_lock(&lock);
    int n = nseen;
    M **a = malloc(n * sizeof *a);
    memcpy(a, seen, n * sizeof *a);
    pthread_mutex_unlock(&lock);
    mcap = 1 << 21;
    mn = 0;
    map = calloc(mcap, sizeof *map);
    next_id = 0;
    int wrote = 0, dyn = 0, skip = 0;
    char t[600];
    snprintf(t, sizeof t, "%s.part", out);
    f = fopen(t, "wb");
    if (!f) return;
    fwrite("AOTPROFILE", 1, 10, f);
    i4(1 << 16);
    for (int i = 0; i < n; i++) {
        M *m = a[i];
        if (!mono_method_get_token(m)) {
            dyn++;
            continue;
        }
        int *s = slot(m);
        if (*s >= 0) continue;
        *s = 0;
        C *c = mono_method_get_class(m);
        S *sig = mono_method_signature(m);
        if (!sig) {
            skip++;
            continue;
        }
        int ci = cls(c), gi = -1;
        if (ci < 0) {
            skip++;
            continue;
        }
        GC *x = mono_method_get_context(m);
        if (x && x->mth && (gi = inst(x->mth)) < 0) gi = -1;
        int id = next_id++;
        rec(4, id);
        i4(ci);
        i4(gi);
        i4(mono_signature_get_param_count(sig));
        str(mono_method_get_name(m));
        char *z = mono_signature_full_name(sig);
        str(z);
        mono_free(z);
        wrote++;
    }
    rec(0, 0);
    fclose(f);
    free(map);
    free(a);
    rename(t, out);
    __android_log_print(4, "aotprofile", "saved %d methods (%d seen, %d without a token, %d skipped)", wrote, n, dyn, skip);
}
static void *watch(void *x) {
    char q[600];
    snprintf(q, sizeof q, "%s.save", out);
    while (!mono_get_root_domain()) usleep(200000);
    sleep(3);
    int at = 0;
    for (;;) {
        usleep(300000);
        if (access(q, F_OK)) continue;
        if (!at) {
            mono_thread_attach(mono_get_root_domain());
            at = 1;
        }
        unlink(q);
        save();
    }
    return 0;
}
__attribute__((visibility("default"))) void mono_profiler_init_aot(const char *desc) {
    const char *c = strchr(desc, ':');
    snprintf(out, sizeof out, "%s", c ? c + 1 : "/data/data/org.ms2godot.client/files/client.aotprofile");
    H h = mono_profiler_create(self);
    mono_profiler_set_jit_done_callback(h, jit);
    mono_profiler_set_inline_method_callback(h, inl);
    pthread_t t;
    pthread_create(&t, 0, watch, 0);
    __android_log_print(4, "aotprofile", "recording to %s", out);
}
