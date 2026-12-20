/**
 * @file late_view.hpp
 * @brief Bounded, client-only camera correction for a recent right-stick history.
 *
 * This is a visual experiment. It does not know the game's state or send input.
 * Only scrolling, freely rotating views can approximate this model. Never use it
 * as evidence about the true position of a target.
 */
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>

namespace suncat {

  /** @brief A horizontal and vertical displacement in degrees. Positive points right and down. */
  struct Turn {
    double yaw = 0;  ///< Horizontal angle, degrees.
    double pitch = 0;  ///< Vertical angle, degrees.
  };

  /** @brief Inputs to the local estimate, independent of the host or network implementation. */
  struct Calibration {
    double ageMs = 65;  ///< Estimated stick-to-photon time before compensation, not one-way ping.
    double turnRate = 140;  ///< Approximate full-stick horizontal rate in degrees per second.
    double pitchRate = 100;  ///< Approximate vertical rate in degrees per second.
    double deadzone = 0.14;  ///< Game's assumed radial deadzone.
    double response = 1.45;  ///< Exponent of the assumed sensitivity curve.
    double smoothingMs = 0;  ///< First-order game camera time constant, zero for immediate response.
    double maxAngle = 2.4;  ///< Conservative angular cap. The GPU applies a second pixel cap.
  };

  /** @brief Integrate only the portion of the measured control history likely absent from a frame. */
  class LateView {
    struct Sample {
      double ms = 0;  ///< Monotonic timestamp.
      Turn velocity;  ///< Raw stick target, degrees per second.
      Turn initial;  ///< Smoothed camera velocity at the moment the target changed.

      /** @brief Advance a first-order camera analytically while the target remains constant. */
      Turn filtered(double time, double tau) const {
        if (tau <= 0.) {
          return velocity;
        }
        const double weight = std::exp(-std::max(0., time - ms) / tau);
        return {velocity.yaw + (initial.yaw - velocity.yaw) * weight, velocity.pitch + (initial.pitch - velocity.pitch) * weight};
      }
    };

    std::array<Sample, 256> history {};  ///< Bounded even on very high polling rate controllers.
    unsigned next = 0;  ///< Next ring-buffer position.
    unsigned size = 0;  ///< Current valid history length.
    double inhibitUntil = -1;  ///< Give the real camera time to catch up after leaving precise aim.
    bool blocked = false;  ///< Triggers suppress the visual effect.
    bool held = false;  ///< Local momentary enable, never latched.

  public:
    /** @brief Reset on stream, controller or focus changes, including when the activation key is released. */
    void reset() {
      size = next = 0;
      held = false;
      blocked = false;
      inhibitUntil = -1;
    }

    /** @brief Hold a dedicated local key to allow view compensation. Release removes correction immediately. */
    void hold(bool active) {
      if (active == held) {
        return;
      }
      size = next = 0;
      held = active;
    }

    /** @brief Convert raw normalized axes to an estimated turn velocity. */
    static Turn rate(double x, double y, const Calibration &c) {
      if (!std::isfinite(x) || !std::isfinite(y)) {
        return {};
      }
      const double radius = std::hypot(x, y);
      const double dead = std::clamp(c.deadzone, 0., .5);
      if (radius <= dead || radius == 0) {
        return {};
      }
      const double level = (std::min(radius, 1.) - dead) / (1. - dead);
      const double gain = std::pow(level, std::clamp(c.response, .6, 3.)) / radius;
      return {x * gain * std::clamp(c.turnRate, 0., 360.), y * gain * std::clamp(c.pitchRate, 0., 360.)};
    }

    /** @brief Record an observed axis change. No extrapolation of button presses, movement or player position. */
    void observe(double now, double x, double y, bool precision, const Calibration &c) {
      if (!std::isfinite(now)) {
        return;
      }
      if (blocked || precision) {
        size = next = 0;
        inhibitUntil = now + 120.;
      }
      blocked = precision;
      if (!held || blocked) {
        return;
      }
      const double tau = std::clamp(c.smoothingMs, 0., 60.);
      Turn initial;
      if (size) {
        const auto &last = history[(next + history.size() - 1) % history.size()];
        if (now < last.ms) {
          reset();
          return;
        }
        if (now - last.ms >= 450.) {
          size = next = 0;
        } else {
          if (tau > 0.) {
            initial = last.filtered(now, tau);
          }
          if (now == last.ms) {
            // SDL may deliver the X and Y axes together. Preserve the initial velocity.
            next = (next + history.size() - 1) % history.size();
            --size;
          }
        }
      }
      history[next] = {now, rate(x, y, c), initial};
      next = (next + 1) % history.size();
      if (size < history.size()) {
        ++size;
      }
    }

    /** @brief Limit the combined yaw/pitch correction and fade stale input instead of drifting. */
    Turn estimate(double now, const Calibration &c) const {
      if (!held || blocked || size == 0 || now < inhibitUntil || !std::isfinite(now)) {
        return {};
      }
      const Sample &latest = history[(next + history.size() - 1) % history.size()];
      const double idle = now - latest.ms;
      if (idle < 0 || idle >= 450.) {
        return {};
      }
      const double horizon = std::clamp(c.ageMs, 0., 140.);
      const double start = now - horizon;
      double end = now;
      Turn turn;
      const Sample *earliest = &latest;
      for (unsigned count = 0; count < size && end > start; ++count) {
        const auto &s = history[(next + history.size() - count - 1) % history.size()];
        const double seconds = (end - std::max(start, s.ms)) * .001;
        turn.yaw += s.velocity.yaw * seconds;
        turn.pitch += s.velocity.pitch * seconds;
        earliest = &s;
        end = s.ms;
      }
      // Integrate dv/dt = (target - v) / tau over the entire available
      // interval. Only two additional exponentials are needed per render.
      const double tau = std::clamp(c.smoothingMs, 0., 60.);
      if (tau > 0.) {
        const Turn left = earliest->filtered(start, tau);
        const Turn right = latest.filtered(now, tau);
        turn.yaw += .001 * tau * (left.yaw - right.yaw);
        turn.pitch += .001 * tau * (left.pitch - right.pitch);
      }
      const double length = std::hypot(turn.yaw, turn.pitch);
      if (length < .00001) {
        return {};
      }
      const double cap = std::clamp(c.maxAngle, 0., 3.0);
      const double gain = std::min(1., cap / length) * std::clamp((450. - idle) / 200., 0., 1.);
      return {turn.yaw * gain, turn.pitch * gain};
    }
  };

}  // namespace suncat
