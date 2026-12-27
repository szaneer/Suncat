/**
 * @file DisplayLayout.cpp
 * @brief Compile-only checks against x64 Windows display, session, controller and SudoVDA 0.2 headers.
 * @details The WinForms companion and its isolated native fixture use explicit field offsets.
 * Validate each one independently without opening a monitor or loading a Windows driver.
 * @see https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-setdisplayconfig
 * @see https://github.com/SudoMaker/SudoVDA/blob/a4b09fa2aa731a964d0cb5d139cb1e6240e4da12/Common/Include/sudovda-ioctl.h
 */
#include <stddef.h>
#include <stdint.h>
#include <windows.h>

// These device and session headers require the base Windows types first.
#include <cfgmgr32.h>
#include <setupapi.h>
#include <sudovda-ioctl.h>
#include <wtsapi32.h>
#include <xinput.h>

// DisplayTarget.Match and the read-only source query.
static_assert(sizeof(DISPLAYCONFIG_PATH_INFO) == 72);
static_assert(sizeof(DISPLAYCONFIG_MODE_INFO) == 64);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, sourceInfo.adapterId) == 0);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, sourceInfo.id) == 8);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.adapterId) == 20);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.id) == 28);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.targetAvailable) == 60);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, flags) == 68);
static_assert(sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME) == 84);
static_assert(offsetof(DISPLAYCONFIG_SOURCE_DEVICE_NAME, header.size) == 4);
static_assert(offsetof(DISPLAYCONFIG_SOURCE_DEVICE_NAME, header.adapterId) == 8);
static_assert(offsetof(DISPLAYCONFIG_SOURCE_DEVICE_NAME, header.id) == 16);
static_assert(offsetof(DISPLAYCONFIG_SOURCE_DEVICE_NAME, viewGdiDeviceName) == 20);
static_assert(DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME == 1);
static_assert(DISPLAYCONFIG_PATH_ACTIVE == 1);
static_assert(QDC_ALL_PATHS == 1);
static_assert(QDC_VIRTUAL_MODE_AWARE == 16);

// PanelLayout.Read, PrimaryModes, AdditionalPath and Configure. No virtual-mode-aware bit fields.
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, sourceInfo.modeInfoIdx) == 12);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.modeInfoIdx) == 32);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.outputTechnology) == 36);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.rotation) == 40);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.scaling) == 44);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.refreshRate.Numerator) == 48);
static_assert(offsetof(DISPLAYCONFIG_PATH_INFO, targetInfo.refreshRate.Denominator) == 52);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, infoType) == 0);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, id) == 4);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, adapterId) == 8);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode.width) == 16);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode.height) == 20);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode.pixelFormat) == 24);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode.position.x) == 28);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode.position.y) == 32);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, sourceMode) + sizeof(DISPLAYCONFIG_SOURCE_MODE) == 36);
static_assert(offsetof(DISPLAYCONFIG_MODE_INFO, targetMode.targetVideoSignalInfo.pixelRate) == 16);
static_assert(DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE == 1);
static_assert(DISPLAYCONFIG_MODE_INFO_TYPE_TARGET == 2);
static_assert(DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DVI == 4);
static_assert(DISPLAYCONFIG_OUTPUT_TECHNOLOGY_HDMI == 5);
static_assert(DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EXTERNAL == 10);
static_assert(DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED == 11);
static_assert(static_cast<uint32_t>(DISPLAYCONFIG_OUTPUT_TECHNOLOGY_INTERNAL) == 0x80000000u);
static_assert(DISPLAYCONFIG_ROTATION_IDENTITY == 1);
static_assert(DISPLAYCONFIG_SCALING_PREFERRED == 128);
static_assert(DISPLAYCONFIG_PATH_MODE_IDX_INVALID == 0xffffffffu);
static_assert(QDC_ONLY_ACTIVE_PATHS == 2);
static_assert((SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_VALIDATE) == 0x60);
static_assert((SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_APPLY) == 0xa0);
static_assert((0xa0 & (SDC_SAVE_TO_DATABASE | SDC_ALLOW_CHANGES)) == 0);

// Screens.ReadColor and Modes.Read. Advanced color alone cannot verify HDR.
static_assert(DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME == 2);
static_assert(sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME) == 420);
static_assert(offsetof(DISPLAYCONFIG_TARGET_DEVICE_NAME, monitorDevicePath) == 164);
static_assert(sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME::monitorDevicePath) == 256);
static_assert(DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO == 9);
static_assert(sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO) == 32);
static_assert(offsetof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO, value) == 20);
#if defined(NTDDI_WIN11_GA) && NTDDI_VERSION >= NTDDI_WIN11_GA
static_assert(DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2 == 15);
static_assert(sizeof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2) == 36);
static_assert(offsetof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2, value) == 20);
static_assert(offsetof(DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2, activeColorMode) == 32);
static_assert(DISPLAYCONFIG_ADVANCED_COLOR_MODE_WCG == 1);
static_assert(DISPLAYCONFIG_ADVANCED_COLOR_MODE_HDR == 2);
#endif
static_assert(sizeof(DEVMODEW) == 220);
static_assert(offsetof(DEVMODEW, dmSize) == 68);
static_assert(offsetof(DEVMODEW, dmBitsPerPel) == 168);
static_assert(offsetof(DEVMODEW, dmPelsWidth) == 172);
static_assert(offsetof(DEVMODEW, dmPelsHeight) == 176);
static_assert(offsetof(DEVMODEW, dmDisplayFlags) == 180);
static_assert(offsetof(DEVMODEW, dmDisplayFrequency) == 184);
static_assert(DM_INTERLACED == 2);

// DeviceNode, DesktopSwitch and InputCheck.
static_assert(sizeof(SP_DEVINFO_DATA) == 32);
static_assert(sizeof(SP_DEVICE_INTERFACE_DATA) == 32);
static_assert(offsetof(SP_DEVINFO_DATA, DevInst) == 20);
static_assert(offsetof(SP_DEVICE_INTERFACE_DATA, Flags) == 20);
static_assert(SPINT_ACTIVE == 1);
static_assert(CM_DRP_HARDWAREID == 2);
static_assert(DN_STARTED == 8);
static_assert(REG_MULTI_SZ == 7);
static_assert((CM_GETIDLIST_FILTER_PRESENT | CM_GETIDLIST_FILTER_CLASS) == 0x300);
static_assert((CM_GETIDLIST_FILTER_PRESENT | CM_GETIDLIST_FILTER_SERVICE | CM_GETIDLIST_DONOTGENERATE) == 0x10000142);
static_assert(WTSUserName == 5);
static_assert(WTSConnectState == 8);
static_assert(WTSClientProtocolType == 16);
static_assert(WTSActive == 0);
static_assert(DESKTOP_READOBJECTS == 1);
static_assert(UOI_NAME == 2);
static_assert(sizeof(XINPUT_STATE) == 16);
static_assert(offsetof(XINPUT_STATE, Gamepad.wButtons) == 4);
static_assert(XINPUT_GAMEPAD_A == 0x1000);
static_assert(XUSER_MAX_COUNT == 4);

// DisplayLease.AddRequest and the target returned by the driver.
static_assert(sizeof(SUDOVDA::VIRTUAL_DISPLAY_ADD_OUT) == 12);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_OUT, TargetId) == 8);
static_assert(sizeof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS) == 56);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS, DeviceName) == 28);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS, SerialNumber) == 42);
