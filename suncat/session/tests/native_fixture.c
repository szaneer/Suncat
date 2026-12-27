/**
 * @file native_fixture.c
 * @brief Linux-only synthetic display and XInput data for the companion's Mono interop test.
 * @details No real devices, desktop access, credentials, installers or sessions are used.
 */
#if !defined(__linux__) || !defined(__x86_64__)
  #error This fixture requires Linux x86-64.
#endif

#include <errno.h>
#include <stdint.h>
#include <string.h>
#include <uchar.h>

/** @brief Match DEVINFO_DATA and DEVICE_INTERFACE_DATA on x64. */
struct device_info {
  uint32_t bytes;  ///< Total bytes.
  uint8_t type[16];  ///< Unused GUID.
  uint32_t value;  ///< Flags or devnode.
  uintptr_t reserved;  ///< Alignment and reserved data.
};

_Static_assert(sizeof(struct device_info) == 32, "x64 layout");

/** @brief Store an unaligned DWORD at a field offset in the SDK structure. */
static void field(uint8_t *buffer, size_t offset, uint32_t value) {
  memcpy(buffer + offset, &value, sizeof(value));
}

/** @brief Mock one connected controller in the third slot, with two separate A presses. */
uint32_t XInputGetState(uint32_t slot, uint8_t *state) {
  static uint32_t count = 0;
  if (slot != 2) {
    return 1167;
  }
  memset(state, 0, 16);
  field(state, 0, ++count);
  state[5] = (count % 2 == 0) ? 0x10 : 0;
  return 0;
}

/** @brief A progressive 1440p120 and a 4K60 mode, plus one excluded interlaced entry. */
int EnumDisplaySettingsExW(const char16_t *name, int index, uint8_t *mode, uint32_t flags) {
  uint16_t size = 0;
  memcpy(&size, mode + 68, sizeof(size));
  if (flags || index < 0 || index > 2 || size != 220 || memcmp(name, u"\\\\.\\DISPLAY7", sizeof(u"\\\\.\\DISPLAY7")) != 0) {
    return 0;
  }
  field(mode, 168, 32);
  field(mode, 172, index == 0 ? 2560 : 3840);
  field(mode, 176, index == 0 ? 1440 : 2160);
  field(mode, 180, index == 2 ? 2 : 0);
  field(mode, 184, index == 1 ? 60 : 120);
  return 1;
}

/** @brief Return bounded capacities for an active-only query. */
int GetDisplayConfigBufferSizes(uint32_t flags, uint32_t *paths, uint32_t *modes) {
  *paths = 2;
  *modes = 3;
  return flags == 2 ? 0 : 87;
}

/** @brief Retry once on an apparent hotplug, then report a single virtual monitor. */
int QueryDisplayConfig(uint32_t flags, uint32_t *paths, uint8_t *path, uint32_t *modes, uint8_t *mode, void *topology) {
  static int retry = 1;
  if (flags != 2 || *paths != 2 || *modes != 3 || topology) {
    return 87;
  }
  if (retry) {
    retry = 0;
    return 122;
  }
  *paths = 1;
  *modes = 2;
  field(path, 0, 31);
  field(path, 8, 7);
  field(path, 12, 1);
  field(path, 20, 37);
  field(path, 28, 4);
  field(path, 48, 120000);
  field(path, 52, 1001);
  field(path, 60, 1);
  field(path, 68, 1);
  field(mode, 64, 1);
  field(mode, 68, 7);
  field(mode, 72, 31);
  field(mode, 80, 2560);
  field(mode, 84, 1440);
  return 0;
}

/** @brief Return a GDI source, monitor path and HDR mode using independent target fields. */
int DisplayConfigGetDeviceInfo(uint32_t *request) {
  if (request[0] == 1 && request[1] == 84 && request[2] == 31 && request[4] == 7) {
    memcpy(request + 5, u"\\\\.\\DISPLAY7", sizeof(u"\\\\.\\DISPLAY7"));
    return 0;
  }
  if (request[2] != 37 || request[4] != 4) {
    return 87;
  }
  if (request[0] == 2 && request[1] == 420) {
    memcpy(request + 41, u"fixture", sizeof(u"fixture"));
    return 0;
  }
  if (request[0] == 15 && request[1] == 36) {
    request[5] = 51;
    request[7] = 10;
    request[8] = 2;
    return 0;
  }
  return 87;
}

/** @brief Create one synthetic device information set. */
uintptr_t SetupDiCreateDeviceInfoList(void *type, void *window) {
  return !type && !window ? 42 : 0;
}

/** @brief Check the exact UTF-16 interface link and the structure size. */
int SetupDiOpenDeviceInterfaceW(uintptr_t set, const char16_t *path, uint32_t flags, struct device_info *item) {
  if (set != 42 || flags || item->bytes != sizeof(*item) || memcmp(path, u"fixture", sizeof(u"fixture"))) {
    return 0;
  }
  item->value = 1;
  return 1;
}

/** @brief With NULL detail, return the exposing devnode and ERROR_INSUFFICIENT_BUFFER. */
int SetupDiGetDeviceInterfaceDetailW(uintptr_t set, struct device_info *item, void *buffer, uint32_t bytes, uint32_t *needed, struct device_info *info) {
  if (set != 42 || !item->value || buffer || bytes || info->bytes != sizeof(*info)) {
    errno = 87;
    return 0;
  }
  *needed = 24;
  info->value = 100;
  errno = 122;
  return 0;
}

/** @brief Check completion of the one device query. */
int SetupDiDestroyDeviceInfoList(uintptr_t set) {
  return set == 42;
}

/** @brief Simulate a running devnode. */
uint32_t CM_Get_DevNode_Status(uint32_t *status, uint32_t *problem, uint32_t node, uint32_t flags) {
  *status = 8;
  *problem = 0;
  return !flags && node >= 100 && node <= 102 ? 0 : 1;
}

/** @brief Only the parent device carries MttVDD's exact hardware ID. */
uint32_t CM_Get_DevNode_Registry_PropertyW(uint32_t node, uint32_t key, uint32_t *type, void *data, uint32_t *size, uint32_t flags) {
  const char16_t value[] = u"ROOT\\MttVDD\0";
  if (flags || node != 101 || key != 2 || *size < sizeof(value)) {
    return 1;
  }
  *type = 7;
  *size = sizeof(value);
  memcpy(data, value, sizeof(value));
  return 0;
}

/** @brief One monitor child on the virtual display adapter. */
uint32_t CM_Get_Parent(uint32_t *parent, uint32_t node, uint32_t flags) {
  *parent = 101;
  return !flags && node == 100 ? 0 : 1;
}

/** @brief Require a present-only service filter or display class filter. */
uint32_t CM_Get_Device_ID_List_SizeW(uint32_t *count, const char16_t *filter, uint32_t flags) {
  *count = 9;
  return (flags == 0x10000142 && filter[0] == 'V') || (flags == 0x300 && filter[0] == '{') ? 0 : 1;
}

/** @brief A pair of NUL terminators completes the list. */
uint32_t CM_Get_Device_ID_ListW(const char16_t *filter, char16_t *items, uint32_t count, uint32_t flags) {
  if (!filter || count != 9) {
    return 1;
  }
  memcpy(items, flags == 0x300 ? u"adapter\0" : u"control\0", 18);
  return 0;
}

/** @brief Resolve only one of the two synthetic names. */
uint32_t CM_Locate_DevNodeW(uint32_t *node, const char16_t *instance, uint32_t flags) {
  *node = instance[0] == 'a' ? 101 : 102;
  return !flags && (instance[0] == 'a' || instance[0] == 'c') ? 0 : 1;
}
