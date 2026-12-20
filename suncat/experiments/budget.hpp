/**
 * @file budget.hpp
 * @brief Check asynchronous GPU timestamps for the named experimental passes.
 */
#pragma once

#include <algorithm>
#include <cstdint>
#include <cstring>
#include <libplacebo/dispatch.h>
#include <libplacebo/renderer.h>

namespace suncat {

  /** @brief Counters for a single GPU pass. No camera or input values are logged. */
  struct Pass {
    unsigned long long frames = 0;  ///< Number of successful dispatch callbacks.
    int samples = 0;  ///< Asynchronous measurements available in the latest callback.
    std::uint64_t averageNs = 0;  ///< Rolling duration reported by libplacebo, nanoseconds.
    bool used = false;  ///< True only for frames in which this pass actually ran.

    /** @brief Read available results without waiting for the GPU or forcing synchronization. */
    void update(const pl_dispatch_info &info) {
      ++frames;
      used = true;
      if (info.num_samples > 0) {
        samples = info.num_samples;
        averageNs = info.average;
      }
    }
  };

  /** @brief Guard only GPU passes with known names. Host render time and network RTT are unrelated. */
  struct Budget {
    Pass neural, turn;  ///< Per-renderer measurements, discarded between sessions.
    unsigned long long valid = 0;  ///< Number of frames with usable automatic timing data.
    unsigned long long skipped = 0;  ///< Missing, stale or rejected automatic estimates.
    unsigned long long corrected = 0;  ///< Frames with a requested nonzero visual shift, excluding warmup.
    unsigned limitUs = 2000;  ///< Soft limit across both experimental passes, in microseconds.
    unsigned over = 0;  ///< Consecutive over-budget observations with enough timing data.
    unsigned severe = 0;  ///< Early protection against very slow software or overloaded GPUs.
    unsigned unknown = 0;  ///< Stop unmetered passes when timestamps never become available.
    bool bypass = false;  ///< Resume the original fast path until the renderer is recreated.

    /** @brief Target about one fifth of a frame at high refresh rates, capped at 2 ms. */
    static unsigned recommended(int fps) {
      return static_cast<unsigned>(std::min(2000, 200000 / std::clamp(fps, 30, 240)));
    }

    /** @brief Reset current frame markers without discarding rolling timing data. */
    void begin() {
      neural.used = turn.used = false;
    }

    /** @brief Consume only the explicitly named passes, ignoring unrelated renderer work. */
    static void count(void *context, const pl_render_info *render) {
      if (!context || !render || !render->pass || !render->pass->shader) {
        return;
      }
      const char *label = render->pass->shader->description;
      if (!label) {
        return;
      }
      auto &self = *static_cast<Budget *>(context);
      if (std::strstr(label, "Suncat 2x luma")) {
        self.neural.update(*render->pass);
      } else if (std::strstr(label, "Suncat bounded turn preview")) {
        self.turn.update(*render->pass);
      }
    }

    /** @brief Tell Moonlight once if the experiments have consistently exceeded their GPU budget. */
    bool finish() {
      if (!limitUs || bypass) {
        return false;
      }
      std::uint64_t measuredNs = 0;
      if (neural.used && neural.samples >= 30) {
        measuredNs += neural.averageNs;
      }
      if (turn.used && turn.samples >= 30) {
        measuredNs += turn.averageNs;
      }
      over = measuredNs > std::uint64_t(limitUs) * 1000 ? over + 1 : 0;
      const bool noTiming = (neural.used && !neural.samples) || (turn.used && !turn.samples);
      unknown = noTiming ? unknown + 1 : 0;
      std::uint64_t earlyNs = 0;
      if (neural.used && neural.samples >= 3) {
        earlyNs += neural.averageNs;
      }
      if (turn.used && turn.samples >= 3) {
        earlyNs += turn.averageNs;
      }
      const auto emergency = std::max<std::uint64_t>(8000000, std::uint64_t(limitUs) * 4000);
      severe = earlyNs > emergency ? severe + 1 : 0;
      if (over >= 12 || severe >= 4 || unknown >= 90) {
        bypass = true;
        return true;
      }
      return false;
    }
  };
}  // namespace suncat
