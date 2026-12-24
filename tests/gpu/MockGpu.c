#define _DEFAULT_SOURCE
#include <stdatomic.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>
#ifdef USE_NVML_HEADER
#include "nvml.h"
#else
typedef int nvmlReturn_t, nvmlTemperatureSensors_t;
typedef void *nvmlDevice_t;
typedef struct { unsigned gpu, memory; } nvmlUtilization_t;
typedef struct { unsigned long long total, free, used; } nvmlMemory_t;
typedef struct { unsigned version; int sensorType, temperature; } nvmlTemperature_t;
#define nvmlTemperature_v1 ((1u << 24) | sizeof(nvmlTemperature_t))
#endif

static _Atomic int mode, opened, freed, initialized, stopped, attempts, errors, reads, blocked;
static char module, device;
_Static_assert(sizeof(nvmlDevice_t) == sizeof(void *), "NVML device handle ABI");
_Static_assert(sizeof(nvmlMemory_t) == 24 && sizeof(nvmlUtilization_t) == 8 &&
               sizeof(nvmlTemperature_t) == 12, "NVML metrics ABI");
static int valid(nvmlDevice_t d) {
    void *p;
    memcpy(&p, &d, sizeof(p));
    return p == &device;
}
#define REQUIRE(expr) do { if (!(expr)) ++errors; } while (0)
void SetMode(int n) { mode = n; }
int Attempts(void) { return attempts; }
int Complete(void) { return freed; }
int Starts(void) { return initialized; }
int Reads(void) { return reads; }
int Errors(void) { return errors + (opened != freed) + (initialized != stopped); }
int Waiting(void) { return blocked; }

nvmlReturn_t nvmlInit_v2(void) {
    if (mode == 4) return 9;
    ++initialized;
    return 0;
}
nvmlReturn_t nvmlShutdown(void) {
    REQUIRE(!blocked && initialized == stopped + 1);
    ++stopped;
    return 0;
}
nvmlReturn_t nvmlDeviceGetCount_v2(unsigned *count) {
    *count = mode == 5 ? 0 : 2;
    return 0;
}
nvmlReturn_t nvmlDeviceGetHandleByIndex_v2(unsigned index, nvmlDevice_t *value) {
    if (index == 0) return 4;  // Denied. Try the second adapter.
    REQUIRE(index == 1);
    void *p = &device;
    memcpy(value, &p, sizeof(p));
    return 0;
}
nvmlReturn_t nvmlDeviceGetName(nvmlDevice_t d, char *name, unsigned size) {
    REQUIRE(valid(d) && size >= 96);
    snprintf(name, size, "NVIDIA GeForce RTX 3070 Ti");
    return 0;
}
nvmlReturn_t nvmlDeviceGetUtilizationRates(nvmlDevice_t d, nvmlUtilization_t *result) {
    REQUIRE(valid(d));
    ++reads;
    if (mode == 8) {
        blocked = 1;
        while (mode == 8) usleep(1000);
        blocked = 0;
    }
    result->gpu = mode == 7 ? 110 : (mode == 9 ? 0 : 76);
    result->memory = 7;
    return 0;
}
nvmlReturn_t nvmlDeviceGetMemoryInfo(nvmlDevice_t d, nvmlMemory_t *result) {
    REQUIRE(valid(d));
    if (mode == 6) return 3;
    result->total = 8ULL << 30;
    result->used = mode == 7 ? 9ULL << 30 : 13ULL << 28;
    result->free = result->total - result->used;
    return 0;
}
nvmlReturn_t nvmlDeviceGetTemperatureV(nvmlDevice_t d, nvmlTemperature_t *temp) {
    REQUIRE(valid(d) && temp->version == nvmlTemperature_v1 && temp->sensorType == 0);
    temp->temperature = mode == 7 ? -800 : 65;
    return 0;
}
nvmlReturn_t nvmlDeviceGetTemperature(nvmlDevice_t d, nvmlTemperatureSensors_t sensor, unsigned *temp) {
    REQUIRE(valid(d) && sensor == 0);
    *temp = mode == 7 ? 999 : 59;
    return 0;
}

void *LoadLibraryExW(uint16_t *path, void *reserved, unsigned flags) {
    char actual[256] = {0};
    for (int i=0; i<255 && path[i]; ++i) actual[i] = path[i];
    ++attempts;
    REQUIRE(!reserved && flags == 0x900);
    int system = strcmp(actual, "C:\\Windows\\System32\\nvml.dll") == 0;
    int vendor = strcmp(actual, "C:\\Program Files\\NVIDIA Corporation\\NVSMI\\nvml.dll") == 0;
    REQUIRE(system || vendor);
    if (mode == 1 || (mode == 2 && system)) return NULL;
    ++opened;
    return &module;
}
int FreeLibrary(void *m) {
    REQUIRE(m == &module && initialized == stopped);
    ++freed;
    return 1;
}
#define EXPORT(fn) if (!strcmp(symbol,#fn)) return (void *)fn
void *GetProcAddress(void *m, const char *symbol) {
    REQUIRE(m == &module);
    EXPORT(nvmlInit_v2);
    if (mode != 3) { EXPORT(nvmlShutdown); }
    EXPORT(nvmlDeviceGetCount_v2);
    EXPORT(nvmlDeviceGetHandleByIndex_v2);
    EXPORT(nvmlDeviceGetName);
    EXPORT(nvmlDeviceGetUtilizationRates);
    EXPORT(nvmlDeviceGetMemoryInfo);
    if (mode != 6) {
        if (mode != 2) { EXPORT(nvmlDeviceGetTemperatureV); }
        EXPORT(nvmlDeviceGetTemperature);
    }
    return NULL;
}
