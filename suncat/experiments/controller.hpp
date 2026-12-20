/**
 * @file controller.hpp
 * @brief Client-only bridge between Moonlight's SDL thread and its video thread.
 * @details The host receives exactly the original gamepad state. This file has no networking.
 */
#pragma once

#include "late_view.hpp"
#include "timing.hpp"

#include <charconv>
#include <chrono>
#include <cstdlib>
#include <cstring>
#include <mutex>

namespace suncat {

  /** @brief Enable experimental options only for an exact value of 1. */
  inline bool flag(const char *name) {
    const char *text = std::getenv(name);
    return text && std::strcmp(text, "1") == 0;
  }

  /** @brief Parse a whole, bounded decimal value or use the documented default. */
  inline int option(const char *name, int fallback, int low, int high) {
    const char *text = std::getenv(name);
    if (!text || !*text) {
      return fallback;
    }
    const char *end = text + std::strlen(text);
    int value = 0;
    const auto result = std::from_chars(text, end, value);
    return result.ec == std::errc {} && result.ptr == end && value >= low && value <= high ? value : fallback;
  }

  /** @brief Read options once per process. No client settings, game files or credentials are changed. */
  struct Settings {
    bool view = flag("SUNCAT_VIEW");  ///< Reserve F8 as a local hold key and enable the Vulkan view experiment.
    bool upscale = flag("SUNCAT_UPSCALE");  ///< Allow optional single-frame 2x luma reconstruction.
    bool adaptive = view && flag("SUNCAT_AUTO_AGE") && !std::getenv("SUNCAT_AGE_MS");  ///< Match decoder timing if requested.
    int gameMs = option("SUNCAT_GAME_MS", 12, 0, 60);  ///< Assumed input sampling, simulation and game render time.
    bool invertedY = flag("SUNCAT_INVERT_Y");  ///< Match an inverted vertical camera.
    int fov = option("SUNCAT_FOV", 90, 55, 120);  ///< Horizontal field of view in degrees.
    Calibration calibration;  ///< Parameters are independent of transport and do not affect the game.

    /** @brief Use conservative caps even if the game or route is unusually fast or slow. */
    Settings() {
      if (!view) {
        return;
      }
      calibration.ageMs = option("SUNCAT_AGE_MS", 65, 20, 140);
      calibration.turnRate = option("SUNCAT_TURN_DPS", 140, 0, 360);
      calibration.smoothingMs = option("SUNCAT_SMOOTH_MS", 0, 0, 60);
      calibration.response = option("SUNCAT_CURVE_PCT", 145, 60, 300) * .01;
      calibration.deadzone = option("SUNCAT_DEADZONE_PCT", 14, 0, 50) * .01;
      calibration.pitchRate = option("SUNCAT_PITCH_DPS", 100, 0, 360);
      calibration.maxAngle = option("SUNCAT_CAP_TENTHS", 24, 1, 30) / 10.;
    }
  };

  /** @brief Shared across translation units in this single-stream client. */
  inline const Settings &settings() {
    static const Settings options;
    return options;
  }

  /** @brief Measure time without wall-clock adjustments. */
  inline double monotonicMs() {
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now().time_since_epoch()).count();
  }

  /** @brief Do not hold the input lock during rendering or call transport code while locked. */
  class Controller {
    std::mutex mutex;  ///< Held only to copy or update the ring buffer.
    LateView history;  ///< Never written to disk.

  public:
    /** @brief Dispose of held status on device removal, stream changes and focus loss. */
    void reset() {
      if (!settings().view) {
        return;
      }
      const std::lock_guard<std::mutex> lock(mutex);
      history.reset();
    }

    /** @brief Press and release the local momentary key. */
    void hold(bool down) {
      if (!settings().view) {
        return;
      }
      const std::lock_guard<std::mutex> lock(mutex);
      history.hold(down);
    }

    /** @brief Consume already-sent normalized gamepad axes with positive Y pointing up. */
    void sample(int index, short x, short y, unsigned char left, unsigned char right, double now) {
      if (!settings().view || index != 0) {
        return;
      }
      const std::lock_guard<std::mutex> lock(mutex);
      history.observe(now, x / 32768., y / (settings().invertedY ? 32768. : -32768.), left > 10 || right > 10, settings().calibration);
    }

    /** @brief Drop correction for one frame if the input thread is busy. */
    Turn read(double now, double estimatedAge = 0.) {
      if (!settings().view) {
        return {};
      }
      Calibration c = settings().calibration;
      if (settings().adaptive) {
        if (!(estimatedAge > 0.) || !std::isfinite(estimatedAge)) {
          return {};
        }
        c.ageMs = estimatedAge;
      }
      LateView local;
      {
        const std::unique_lock<std::mutex> lock(mutex, std::try_to_lock);
        if (!lock) {
          return {};
        }
        local = history;
      }
      return local.estimate(now, c);
    }
  };

  /** @brief Use one shared controller history for the active session. */
  inline Controller &controller() {
    static Controller state;
    return state;
  }

}  // namespace suncat
