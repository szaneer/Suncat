/**
 * @file controller_fixture.hpp
 * @brief Virtual SDL test gamepad for the disposable, software-rendered loopback client.
 * @details This file is not included by the product or by apply.py. Test builds only.
 */
#pragma once

#include <cmath>
#include <SDL.h>

/** @brief Simulate free camera sweeps and trigger holds on SDL's own virtual device. */
class TestController {
  SDL_Joystick *stick = nullptr;  ///< Closed with the lab input system.
  int index = -1;  ///< SDL virtual device index.
  Uint32 last = 0;  ///< Time of the most recent test sample.

  /** @brief A right-stick sine wave and a periodic trigger press, with default centered controls. */
  static void SDLCALL update(void *instance) {
    auto &self = *static_cast<TestController *>(instance);
    const Uint32 now = SDL_GetTicks();
    if (!self.stick || now - self.last < 8) {
      return;
    }
    self.last = now;
    SDL_JoystickSetVirtualAxis(self.stick, SDL_CONTROLLER_AXIS_RIGHTX, Sint16(18000 * std::sin(now * .004)));
    SDL_JoystickSetVirtualAxis(self.stick, SDL_CONTROLLER_AXIS_RIGHTY, Sint16(7200 * std::cos(now * .006)));
    SDL_JoystickSetVirtualAxis(self.stick, SDL_CONTROLLER_AXIS_TRIGGERLEFT, now % 5000 < 600 ? 32767 : -32768);
    SDL_JoystickSetVirtualAxis(self.stick, SDL_CONTROLLER_AXIS_TRIGGERRIGHT, -32768);
  }

public:
  /** @brief Add one game controller inside the local test process only. */
  void begin() {
    SDL_VirtualJoystickDesc desc {};
    desc.version = SDL_VIRTUAL_JOYSTICK_DESC_VERSION;
    desc.type = SDL_JOYSTICK_TYPE_GAMECONTROLLER;
    desc.naxes = SDL_CONTROLLER_AXIS_MAX;
    desc.nbuttons = SDL_CONTROLLER_BUTTON_MAX;
    desc.button_mask = (1u << desc.nbuttons) - 1;
    desc.axis_mask = (1u << desc.naxes) - 1;
    desc.name = "Suncat lab gamepad";
    desc.userdata = this;
    desc.Update = update;
    index = SDL_JoystickAttachVirtualEx(&desc);
    if (index >= 0) {
      stick = SDL_JoystickOpen(index);
    }
    SDL_Log("Test gamepad ready: %d", stick != nullptr);
  }

  /** @brief Remove the test device before SDL shuts down. */
  void stop() {
    if (stick) {
      SDL_JoystickClose(stick);
    }
    stick = nullptr;
    if (index >= 0) {
      SDL_JoystickDetachVirtual(index);
    }
    index = -1;
  }
};
