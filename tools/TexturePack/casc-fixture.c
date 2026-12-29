// Test double for the Linux CascLib ABI. No game assets or storage required.
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdbool.h>
#include <string.h>

static char storage, hd, sd, hdModel, sdModel, skin, cursor;
static const char *names[] = {
    "war3.w3mod:Units\\Undead\\Abomination\\Abomination.mdx",
    "war3.w3mod:_hd.w3mod:Units\\Undead\\Abomination\\Abomination.mdx"
};
static const char *textures[] = {
    "war3.w3mod:_hd.w3mod:units\\other\\golems\\fleshgolem_main_diffuse.dds",
    "war3.w3mod:units\\a\\shared_diffuse.dds",
    "war3.w3mod:units\\b\\shared_diffuse.dds"
};
static const char profile[] = "[t002]\nfile=Units\\Undead\\Abomination\\Abomination.mdl\n";

void *CascFindFirstFile(void *root, const char *mask, char *data, void *list) {
    if (root != &storage || list) return NULL;
    if (!strcmp(mask,"*.dds")) { cursor=2; strcpy(data,textures[0]); return &cursor; }
    if (strcmp(mask, "*.mdx")) return NULL;
    cursor = 0;
    strcpy(data, names[0]);
    return &cursor;
}

bool CascFindNextFile(void *handle, char *data) {
    if (handle != &cursor) return false;
    if (cursor >= 2 && cursor < 4) { strcpy(data,textures[cursor++ - 1]); return true; }
    if (cursor != 0) return false;
    cursor++;
    strcpy(data, names[1]);
    return true;
}

bool CascFindClose(void *handle) { return handle == &cursor; }

bool CascOpenStorage(const char *path, uint32_t locale, void **out) {
    *out = &storage;
    return path && !locale;
}

bool CascOpenFile(void *root, const char *name, uint32_t locale, uint32_t flags, void **out) {
    if (root != &storage || locale || flags) return false;
    if (!strcmp(name, "war3.w3mod:_hd.w3mod:Textures\\Crystal.dds")) *out = &hd;
    else if (!strcmp(name, "war3.w3mod:Textures\\Crystal.blp")) *out = &sd;
    else if (!strcmp(name, "war3.w3mod:_hd.w3mod:Units\\Creeps\\GolemStatue\\GolemStatue_Diffuse.dds") ||
             !strcmp(name, "war3.w3mod:_hd.w3mod:Textures\\Portrait_BG_Diffuse.dds")) *out = &hd;
    else if (!strcmp(name, "war3.w3mod:Units\\Creeps\\GolemStatue\\GolemStatue_Diffuse.blp") ||
             !strcmp(name, "war3.w3mod:Textures\\Portrait_BG_Diffuse.blp")) *out = &sd;
    else if (!strcmp(name, textures[0]) || !strcmp(name, textures[1]) || !strcmp(name, textures[2])) *out = &hd;
    else if (!strcmp(name, names[0])) *out = &sdModel;
    else if (!strcmp(name, names[1])) *out = &hdModel;
    else if (!strcmp(name, "war3.w3mod:Units\\UnitSkin.txt")) *out = &skin;
    else return false;
    return true;
}

// Only the catalog check opts into the generated full model and texture.
static const char *fixture(void *file) {
    if (!getenv("MDLVIS_CASC_FIXTURE")) return NULL;
    if (file == &hdModel || file == &sdModel) return "modern.mdx";
    if (file == &sd) return "Crystal.blp";
    if (file == &hd) return "modern.dds";
    return NULL;
}

uint32_t CascGetFileSize(void *file, uint32_t *high) {
    *high = 0;
    if (fixture(file)) {
        FILE *input = fopen(fixture(file), "rb");
        if (!input) return 0;
        fseek(input, 0, SEEK_END);
        long size = ftell(input);
        fclose(input);
        return (uint32_t)size;
    }
    if (file == &skin) return sizeof(profile) - 1;
    if (file == &hdModel || file == &sdModel) return 16;
    return 2;
}

bool CascReadFile(void *file, void *buffer, uint32_t size, uint32_t *count) {
    if (fixture(file)) {
        FILE *input = fopen(fixture(file), "rb");
        if (!input) return false;
        *count = fread(buffer, 1, size, input);
        fclose(input);
        return *count == size;
    }
    if (file == &skin && size == sizeof(profile) - 1) {
        memcpy(buffer, profile, size);
        *count = size;
        return true;
    }
    if ((file == &hdModel || file == &sdModel) && size == 16) {
        uint32_t version = file == &hdModel ? 1100 : 800;
        memcpy(buffer, "MDLXVERS\004\0\0\0", 12);
        memcpy((char *)buffer + 12, &version, 4);
        *count = size;
        return true;
    }
    if (size != 2) return false;
    memcpy(buffer, file == &hd ? "HD" : "SD", 2);
    *count = 2;
    return true;
}

bool CascCloseStorage(void *root) { return root == &storage; }
bool CascCloseFile(void *file) { return file != NULL; }
