// Test double for the Linux CascLib ABI. No game assets or storage required.
#include <stdint.h>
#include <stdbool.h>
#include <string.h>

static char storage, hd, sd;

bool CascOpenStorage(const char *path, uint32_t locale, void **out) {
    *out = &storage;
    return path && !locale;
}

bool CascOpenFile(void *root, const char *name, uint32_t locale, uint32_t flags, void **out) {
    if (root != &storage || locale || flags) return false;
    if (!strcmp(name, "war3.w3mod:_hd.w3mod:Textures\\Crystal.dds")) *out = &hd;
    else if (!strcmp(name, "war3.w3mod:Textures\\Crystal.blp")) *out = &sd;
    else return false;
    return true;
}

uint32_t CascGetFileSize(void *file, uint32_t *high) {
    *high = 0;
    return 2;
}

bool CascReadFile(void *file, void *buffer, uint32_t size, uint32_t *count) {
    if (size != 2) return false;
    memcpy(buffer, file == &hd ? "HD" : "SD", 2);
    *count = 2;
    return true;
}

bool CascCloseStorage(void *root) { return root == &storage; }
bool CascCloseFile(void *file) { return file == &sd || file == &hd; }
