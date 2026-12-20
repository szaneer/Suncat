/**
 * @file DisplayLayout.cpp
 * @brief Compile-only checks for the x64 Windows display and SudoVDA 0.2 packet layouts.
 * @see https://github.com/SudoMaker/SudoVDA/blob/a4b09fa2aa731a964d0cb5d139cb1e6240e4da12/Common/Include/sudovda-ioctl.h
 */
#include <stddef.h>
#include <stdint.h>
#include <sudovda-ioctl.h>
#include <windows.h>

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

// DisplayLease.AddRequest and the target returned by the driver.
static_assert(sizeof(SUDOVDA::VIRTUAL_DISPLAY_ADD_OUT) == 12);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_OUT, TargetId) == 8);
static_assert(sizeof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS) == 56);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS, DeviceName) == 28);
static_assert(offsetof(SUDOVDA::VIRTUAL_DISPLAY_ADD_PARAMS, SerialNumber) == 42);
