/**
 * @file timing.hpp
 * @brief Match a decoded frame with local timing data for the optional camera estimate.
 *
 * This approximates the age of the input reflected in the received image at
 * render time. There is no cross-host clock subtraction, no packet generation
 * and no use of presentation timestamps as wall-clock time.
 */
#pragma once

#include <algorithm>
#include <array>
#include <cmath>
#include <cstdint>
#include <mutex>

namespace suncat {

  /** @brief A bounded correlation between a picture and observations from Moonlight's own decoder. */
  struct FrameSample {
    std::uint32_t pts = 0;  ///< RTP timestamp used for equality only. Wrapping is normal.
    std::uint64_t receivedUs = 0;  ///< First video packet received, client monotonic time.
    unsigned hostTenths = 0;  ///< Capture to first packet send, units of 0.1 ms.
    unsigned rttMs = 0;  ///< Control channel round trip, including input and return paths.

    /** @brief Return zero for missing, stale or implausible data, suppressing that correction. */
    double estimate(std::uint64_t renderUs, double gameMs) const {
      if (!receivedUs || receivedUs > renderUs || renderUs - receivedUs > 140000 ||
          !hostTenths || hostTenths > 1000 || !rttMs || rttMs > 180 || !std::isfinite(gameMs)) {
        return 0.;
      }
      const double afterArrival = static_cast<double>(renderUs - receivedUs) / 1000.;
      const double model = rttMs + .1 * hostTenths + afterArrival + std::clamp(gameMs, 0., 60.);
      return std::min(140., model);
    }
  };

  /** @brief A small ring for simultaneous decode and render. Out-of-order or recycled frames cannot reuse old timing. */
  class FrameAges {
    std::mutex guard;  ///< Never block decode or render for optional statistics.
    std::array<FrameSample, 32> frames {};  ///< Entries contain only timing and the correlation key.
    unsigned next = 0;  ///< Next writable slot.
    unsigned size = 0;  ///< Number of valid slots.

  public:
    /** @brief Clear all hints when a new streaming session starts. */
    void reset() {
      const std::lock_guard<std::mutex> lock(guard);
      next = size = 0;
    }

    /** @brief Drop a sample instead of waiting for the video thread. */
    void note(FrameSample frame) {
      const std::unique_lock<std::mutex> lock(guard, std::try_to_lock);
      if (!lock) {
        return;
      }
      frames[next] = frame;
      next = (next + 1) % frames.size();
      if (size < frames.size()) {
        ++size;
      }
    }

    /** @brief Select the newest matching frame and include decode, assembly and pacing already elapsed. */
    double estimate(std::int64_t pts, std::uint64_t renderUs, double gameMs) {
      if (pts < 0 || pts > UINT32_MAX) {
        return 0.;
      }
      const std::unique_lock<std::mutex> lock(guard, std::try_to_lock);
      if (!lock) {
        return 0.;
      }
      for (unsigned i = 0; i < size; ++i) {
        const auto &item = frames[(next + frames.size() - 1 - i) % frames.size()];
        if (item.pts == pts) {
          return item.estimate(renderUs, gameMs);
        }
      }
      return 0.;
    }
  };

  /** @brief Per-process timing samples for Moonlight's one active stream. */
  inline FrameAges &frameAges() {
    static FrameAges timing;
    return timing;
  }

}  // namespace suncat
