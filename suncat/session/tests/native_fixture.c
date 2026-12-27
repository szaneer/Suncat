/**
 * @file native_fixture.c
 * @brief Linux-only synthetic Windows session, display and XInput data for the Mono interop test.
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

/** @brief Modes shared with SessionChecks.NativeScene. No mode can open a real Windows desktop. */
enum scene {
  qhd_hdr,  ///< Local display at 119.88 Hz with an active HDR signal.
  rdp_sdr,  ///< A Remote Desktop test case with an empty console and no virtual gamepad bus.
  detached,  ///< No console display API access.
  locked,  ///< An active but noninteractive Windows sign-in desktop.
  occupied,  ///< A different user has the console.
  denied,  ///< Console query refused.
  truncated,  ///< Successful queries with insufficient data.
  fhd_sdr,  ///< Local display at 120 Hz with HDR preference but no active HDR.
  uhd_hdr,  ///< Local display at 59.94 Hz with active HDR.
  legacy,  ///< Older API cannot distinguish advanced color from HDR.
};

static enum scene current = qhd_hdr;  ///< Synthetic scenario for the next group of calls.
static uint32_t outstanding;  ///< Outstanding synthetic WTS buffers and desktop handles.
static uint32_t reply;  ///< One synchronous WTS result, released before reuse.
static int acquired;  ///< The fixture has one read-only input desktop handle.

/** @brief Change scenarios only when every owned object has been released. */
int FixtureSelect(uint32_t value) {
  if (value > legacy || outstanding || acquired) {
    return 0;
  }
  current = (enum scene) value;
  return 1;
}

/** @brief The synthetic process always belongs to session 7. */
uint32_t WTSGetActiveConsoleSessionId(void) {
  if (current == detached) {
    return UINT32_MAX;
  }
  return current == rdp_sdr || current == occupied || current == denied || current == truncated ? 1 : 7;
}

/** @brief Return only a protocol, connection state or the first UTF-16 code unit of the console owner field. */
int WTSQuerySessionInformationW(uintptr_t server, uint32_t session, int query, void **data, uint32_t *length) {
  if (server || outstanding || (session != 1 && session != 7) || (session == 1 && current == denied)) {
    return 0;
  }
  if (query == 5 && session == 1) {
    reply = current == occupied ? 'x' : 0;
    *length = current == occupied ? 4 : 2;
  } else if (query == 16 && session == 7) {
    reply = WTSGetActiveConsoleSessionId() == 7 ? 0 : 2;
    *length = 2;
  } else if (query == 8 && session == 7) {
    reply = current == detached ? 4 : 0;
    *length = 4;
  } else {
    return 0;
  }
  if (current == truncated) {
    --*length;
  }
  *data = &reply;
  ++outstanding;
  return 1;
}

/** @brief Detect skipped releases, the wrong pointer and double releases across scenarios. */
void WTSFreeMemory(void *data) {
  outstanding = data == &reply && outstanding == 1 ? 0 : UINT32_MAX;
}

/** @brief Accept only DESKTOP_READOBJECTS with no inherited access. */
uintptr_t OpenInputDesktop(uint32_t flags, int inherit, uint32_t access) {
  if (flags || inherit || access != 1 || acquired || current == detached) {
    return 0;
  }
  acquired = 1;
  return 42;
}

/** @brief Exercise Unicode names, a locked desktop, oversized lengths and access failure. */
int GetUserObjectInformationW(uintptr_t handle, int index, char16_t *name, uint32_t bytes, uint32_t *length) {
  if (!acquired || handle != 42 || index != 2 || bytes != 512 || current == denied) {
    return 0;
  }
  const char16_t local[] = u"Default";
  const char16_t lock[] = u"Winlogon";
  *length = current == locked ? sizeof(lock) : sizeof(local);
  memcpy(name, current == locked ? lock : local, *length);
  if (current == truncated) {
    *length = bytes + 2;
  }
  return 1;
}

/** @brief Require exactly one close for each acquired input desktop. */
int CloseDesktop(uintptr_t handle) {
  acquired = acquired == 1 && handle == 42 ? 0 : -1;
  return acquired == 0;
}

/** @brief Store an unaligned DWORD at a field offset in the SDK structure. */
static void field(uint8_t *buffer, size_t offset, uint32_t value) {
  memcpy(buffer + offset, &value, sizeof(value));
}

/** @brief Mock one connected controller in the third slot, with two separate A presses. */
uint32_t XInputGetState(uint32_t slot, uint8_t *state) {
  static uint32_t count = 0;
  if (slot != 2 || current == rdp_sdr || current == detached) {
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

/** @brief Fault cases on the simulated display API. */
enum fault {
  healthy,  ///< Validate and apply requests normally.
  refuse_validation,  ///< No valid topology.
  changed_timing,  ///< Primary monitor changed before apply.
  refuse_apply,  ///< Windows rejects the actual request.
  resize_once,  ///< Rebuild buffers after apparent hotplug.
  switched_route,  ///< Candidate source changed after validation.
  no_access,  ///< No local console.
};

static enum fault issue;  ///< Fault under test.
static uint32_t extended;  ///< Only changed by the synthetic SetDisplayConfig.
static uint32_t validated;  ///< A pending, validated topology.
static uint32_t validation_calls;  ///< Count attempted validations.
static uint32_t apply_calls;  ///< Count attempted writes.
static int retry_all;  ///< Simulated hotplug.

/** @brief Start a case or read one of the three counters used in tests. */
int FixtureLayout(int command) {
  switch (command) {
    case -1:
      return validation_calls;
    case -2:
      return apply_calls;
    case -3:
      return extended;
    default:
      if (command < 0 || command > no_access) {
        return -1;
      }
      issue = (enum fault) command;
      extended = 0;
      validation_calls = 0;
      apply_calls = 0;
      validated = 0;
      retry_all = command == resize_once;
      return 0;
  }
}

/** @brief A known HDMI primary at 4K60, retaining its pixel clock, plus an independent virtual route. */
static void physical(uint8_t *path, uint8_t *mode) {
  field(path, 0, 91);
  field(path, 8, 8);
  field(path, 20, 91);
  field(path, 28, 3);
  field(path, 32, 1);
  field(path, 36, 5);
  field(path, 40, 1);
  field(path, 44, 1);
  field(path, 48, 60);
  field(path, 52, 1);
  field(path, 60, 1);
  field(path, 68, 1);
  field(mode, 0, 1);
  field(mode, 4, 8);
  field(mode, 8, 91);
  field(mode, 16, 3840);
  field(mode, 20, 2160);
  field(mode, 24, 4);
  field(mode, 64, 2);
  field(mode, 68, 3);
  field(mode, 72, 91);
  field(mode, 80, 594000000);
}

/** @brief Complete the virtual path as either a standby monitor or an active extension to the right. */
static void additional(uint8_t *path, uint8_t *mode) {
  field(path, 0, 31);
  field(path, 8, 7);
  field(path, 12, extended ? 2 : UINT32_MAX);
  field(path, 20, 37);
  field(path, 28, 4);
  field(path, 32, extended ? 3 : UINT32_MAX);
  field(path, 36, 16);
  field(path, 60, 1);
  if (!extended) {
    return;
  }
  field(path, 40, 1);
  field(path, 44, 1);
  field(path, 48, 120);
  field(path, 52, 1);
  field(path, 68, 1);
  field(mode, 0, 1);
  field(mode, 4, 7);
  field(mode, 8, 31);
  field(mode, 16, 1920);
  field(mode, 20, 1080);
  field(mode, 24, 4);
  field(mode, 28, 3840);
  field(mode, 64, 2);
  field(mode, 68, 4);
  field(mode, 72, 37);
}

/** @brief Only validate or apply the exact expected nonpersistent change. Reject altered primary, saved layouts or missing validation. */
int SetDisplayConfig(uint32_t paths, const uint8_t *path, uint32_t modes, const uint8_t *mode, uint32_t flags) {
  if (flags == 0x60) {
    ++validation_calls;
  } else {
    ++apply_calls;
  }
  if (paths != (extended ? 1u : 2u) || modes != 2) {
    return 87;
  }
  uint8_t expected[144] = {0};
  uint8_t timing[256] = {0};
  physical(expected, timing);
  if (paths == 2) {
    additional(expected + 72, timing + 128);
    field(expected, 112, 1);
    field(expected, 116, 128);
    field(expected, 140, 1);
  }
  if (memcmp(expected, path, 72 * paths) || memcmp(timing, mode, 128)) {
    return 87;
  }
  if (flags == 0x60 && issue != refuse_validation) {
    validated = paths;
    return 0;
  }
  if (flags == 0xa0 && validated == paths && issue != refuse_apply) {
    extended = paths == 2;
    validated = 0;
    return 0;
  }
  return 5;
}

/** @brief Return bounded capacities for an active-only or all-paths query. */
int GetDisplayConfigBufferSizes(uint32_t flags, uint32_t *paths, uint32_t *modes) {
  if (current == detached || (flags == 1 && issue == no_access)) {
    return 5;  // ERROR_ACCESS_DENIED
  }
  *paths = 2;
  *modes = flags == 1 ? 4 : 3;
  return flags == 1 || flags == 2 ? 0 : 87;
}

/** @brief Retry once on an apparent hotplug, then report a single virtual monitor. */
int QueryDisplayConfig(uint32_t flags, uint32_t *paths, uint8_t *path, uint32_t *modes, uint8_t *mode, void *topology) {
  static int retry = 1;
  if (flags == 1 && *paths == 2 && *modes == 4 && !topology) {
    if (retry_all) {
      retry_all = 0;
      return 122;
    }
    physical(path, mode);
    additional(path + 72, mode + 128);
    if (issue == changed_timing && validated) {
      field(path, 48, 59);
    }
    if (issue == switched_route && validated) {
      field(path, 80, 16);
    }
    *modes = extended ? 4 : 2;
    return 0;
  }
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
  field(path, 48, current == rdp_sdr ? 32 : current == uhd_hdr ? 60000 :
                                                                 120000);
  field(path, 52, current == rdp_sdr ? 1 : current == fhd_sdr ? 1000 :
                                                                1001);
  field(path, 60, 1);
  field(path, 68, 1);
  field(mode, 64, 1);
  field(mode, 68, 7);
  field(mode, 72, 31);
  const int uhd = current == rdp_sdr || current == uhd_hdr;
  field(mode, 80, uhd ? 3840 : current == fhd_sdr ? 1920 :
                                                    2560);
  field(mode, 84, uhd ? 2160 : current == fhd_sdr ? 1080 :
                                                    1440);
  return 0;
}

/** @brief Return a GDI source, monitor path and HDR mode using independent target fields. */
int DisplayConfigGetDeviceInfo(uint32_t *request) {
  if (request[0] == 1 && request[1] == 84 && request[2] == 31 && request[4] == 7) {
    memcpy(request + 5, u"\\\\.\\DISPLAY7", sizeof(u"\\\\.\\DISPLAY7"));
    return 0;
  }
  if (request[0] == 2 && request[1] == 420 && request[2] == 91 && request[4] == 3) {
    memcpy(request + 41, u"physical", sizeof(u"physical"));
    return 0;
  }
  if (request[2] != 37 || request[4] != 4) {
    return 87;
  }
  if (request[0] == 2 && request[1] == 420) {
    if (current == rdp_sdr) {
      memcpy(request + 41, u"rdpview", sizeof(u"rdpview"));
    } else {
      memcpy(request + 41, u"fixture", sizeof(u"fixture"));
    }
    return 0;
  }
  if (current == legacy && request[0] == 9 && request[1] == 32) {
    request[5] = 3;
    request[7] = 10;
    return 0;
  }
  if (request[0] == 15 && request[1] == 36) {
    if (current == legacy) {
      return 87;
    }
    request[5] = current == rdp_sdr ? 0 : current == fhd_sdr ? 49 :
                                                               51;
    request[7] = current == rdp_sdr ? 8 : 10;
    request[8] = current == rdp_sdr || current == fhd_sdr ? 0 : 2;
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
  if (current == rdp_sdr && flags == 0x10000142 && filter[0] == 'V') {
    *count = 1;
    return 0;
  }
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
