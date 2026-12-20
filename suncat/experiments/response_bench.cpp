/**
 * @file response_bench.cpp
 * @brief Out-of-sample tests on randomized, synthetic horizontal camera trajectories.
 * @details Each strategy sees the same input and frames. Results report angular
 *          errors for a ray at 70% width in a rotating scene, never network savings.
 */
#include "late_view.hpp"
#include "timing.hpp"

#include <cassert>
#include <iomanip>
#include <iostream>
#include <limits>
#include <numeric>
#include <random>
#include <vector>

namespace {
  using namespace suncat;
  constexpr int lengthMs = 16000;
  constexpr int trials = 384;

  /** @brief Deterministic uniform sampling without a platform-specific distribution implementation. */
  struct Random {
    std::mt19937 engine {0x448a7f39u};  ///< Independent test seed.

    /** @brief Draw a value within the half-open interval. */
    double draw(double low, double high) {
      return low + (high - low) * static_cast<double>(engine()) / 4294967296.;
    }
  };

  /** @brief Model the same source-ray lookup as the actual GLSL for 90 degree horizontal field of view. */
  double shift(double degrees) {
    constexpr double radians = 3.141592653589793 / 180.;
    const double source = std::atan(.4);
    const double desired = std::tan(source + degrees * radians);
    return (std::atan(.4 + std::clamp(desired - .4, -.05, .05)) - source) / radians;
  }

  /** @brief One session's observations for one calibration and timing strategy. */
  struct Simulation {
    const char *name;  ///< Report identifier.
    Calibration calibration;  ///< Immutable game response assumption except for frame age.
    bool adaptive;  ///< Consume per-frame age observations.
    LateView view;  ///< Production camera estimator.
    double error = 0.;  ///< Sum of absolute visual errors, degrees.
    unsigned worse = 0;  ///< Corrected frames with >0.05 degrees more error.
    unsigned changed = 0;  ///< Frames with >0.01 degrees of visual correction.

    /** @brief Simulate holding preview for this trial only. */
    Simulation(const char *name, Calibration calibration, bool adaptive):
        name(name),
        calibration(calibration),
        adaptive(adaptive) {
      view.hold(true);
    }

    /** @brief Evaluate every frame including any intervals when the camera has stopped. */
    void measure(int t, double actual, double age) {
      if (adaptive) {
        calibration.ageMs = age;
      }
      const double delta = shift(view.estimate(t, calibration).yaw);
      const double difference = std::abs(actual - delta);
      error += difference;
      if (std::abs(delta) > .01) {
        ++changed;
        if (difference > std::abs(actual) + .05) {
          ++worse;
        }
      }
    }
  };

  /** @brief Equal-weight summaries per synthetic session and adverse frames across all samples. */
  struct Summary {
    const char *name = "";  ///< Stable output label.
    std::vector<double> reductions;  ///< Fraction of original total absolute angular error removed.
    unsigned frames = 0;  ///< Total displayed frames.
    unsigned changed = 0;  ///< Corrected frames.
    unsigned worse = 0;  ///< Harmful corrections.
    double total = 0;  ///< Accumulated absolute error, degrees.

    /** @brief Aggregate exactly one independent game profile. */
    void add(const Simulation &sim, double original, unsigned count) {
      name = sim.name;
      assert(original > 0. && std::isfinite(sim.error));
      reductions.push_back(100. * (1. - sim.error / original));
      frames += count;
      changed += sim.changed;
      worse += sim.worse;
      total += sim.error;
    }

    /** @brief Write session and frame diagnostics to CSV. */
    void print() {
      assert(reductions.size() == trials && changed > 0 && frames >= changed);
      std::sort(reductions.begin(), reductions.end());
      const double avg = std::accumulate(reductions.begin(), reductions.end(), 0.) / trials;
      const auto failures = std::count_if(reductions.begin(), reductions.end(), [](double r) {
        return r < 0.;
      });
      std::cout << name << ',' << trials << ',' << frames << ',' << total / frames << ',' << avg
                << ',' << reductions[(trials - 1) / 20] << ',' << failures << ',' << changed << ','
                << 100. * worse / changed << '\n';
    }
  };

  /** @brief Compare fixed settings to a per-frame estimate, with an optimistic calibration as a reference. */
  void simulate(Random &rng, std::array<Summary, 6> &summaries) {
    const int fps = rng.draw(0, 1) < .5 ? 60 : 120;
    const double rtt = rng.draw(40, 100);
    const double gameMs = rng.draw(5, 34);
    const double encode = rng.draw(2, 8);
    const double decode = rng.draw(3, 12);
    const double thumbTime = rng.draw(4, 48);
    Calibration game;
    game.turnRate = rng.draw(75, 225);
    game.deadzone = rng.draw(.08, .21);
    game.response = rng.draw(.95, 2.1);
    game.smoothingMs = rng.draw(0., 40.);
    Calibration fixed;
    Calibration direct = fixed;
    direct.ageMs = rtt + 16.;
    Calibration gentle = direct;
    gentle.turnRate = 96.;
    gentle.smoothingMs = 16.;
    game.ageMs = direct.ageMs;
    std::array<Simulation, 6> modes {{{"default_65ms", fixed, false}, {"direct_route", direct, false}, {"direct_auto", direct, true}, {"gentle_route", gentle, false}, {"gentle_auto", gentle, true}, {"ideal_response_auto", game, true}}};
    std::array<double, 512> angle {};
    const double stickGain = 1. - std::exp(-1. / thumbTime);
    const double gameGain = 1. - std::exp(-1. / game.smoothingMs);
    double stick = 0, target = 0, velocity = 0, desired = 0, smoothedRtt = rtt, original = 0;
    int end = 0, n = 0, last = 0, shown = 0;
    for (int t = 0; t < lengthMs; ++t) {
      if (t == end) {
        target = rng.draw(0, 1) < .20 ? 0. : rng.draw(-.95, .95);
        end = t + static_cast<int>(rng.draw(55, 340));
      }
      stick += stickGain * (target - stick);
      if (t % 4 == 0) {
        desired = LateView::rate(stick, 0, game).yaw;
        for (auto &sim : modes) {
          sim.view.observe(t, stick, 0, false, sim.calibration);
        }
      }
      velocity += (desired - velocity) * gameGain;
      angle[(t + 1) % angle.size()] = angle[t % angle.size()] + velocity * .001;
      if (t < static_cast<int>(n * 1000. / fps)) {
        continue;
      }
      ++n;
      const double load = 9. * std::sin(.0013 * t) + (t % 5100 > 4120 ? 14. : 0.);
      const double path = rtt + load + rng.draw(-3.5, 3.5);
      smoothedRtt += (path - smoothedRtt) / 8.;
      const auto localUs = static_cast<std::uint64_t>(1000. * (decode + rng.draw(-2, 3) + (n % (fps * 3) == 0 ? 26. : 0.)));
      const auto host = static_cast<unsigned>(std::lround(10. * (encode + rng.draw(-1., 1.))));
      const double actual = path + gameMs + rng.draw(-4, 4) + host * .1 + localUs * .001;
      const int next = t - static_cast<int>(std::lround(actual));
      // A stalled or out-of-order picture is not a new render opportunity.
      if (next <= last) {
        continue;
      }
      last = next;
      ++shown;
      assert(t - last < static_cast<int>(angle.size()));
      const double delta = angle[t % angle.size()] - angle[last % angle.size()];
      original += std::abs(delta);
      FrameSample hint {0, 1000000, host, static_cast<unsigned>(std::lround(smoothedRtt))};
      const double age = hint.estimate(1000000 + localUs, 12.);
      for (auto &sim : modes) {
        sim.measure(t, delta, age);
      }
    }
    for (unsigned i = 0; i < modes.size(); ++i) {
      summaries[i].add(modes[i], original, shown);
    }
  }

  /** @brief Guard timestamp matching, rollover, invalid values, full history and stream boundaries. */
  void tests() {
    FrameAges ages;
    assert(ages.estimate(1, 12000, 12.) == 0.);
    ages.note({UINT32_MAX, 10000, 23, 50});
    ages.note({0, 12700, 41, 51});
    assert(std::abs(ages.estimate(UINT32_MAX, 13700, 12.) - 68.) < 1.e-8);
    assert(std::abs(ages.estimate(0, 13700, 12.) - 68.1) < 1.e-8);
    assert(ages.estimate(0, 12699, 12.) == 0.);
    assert(ages.estimate(-1, 12701, 12.) == 0.);
    assert(ages.estimate(0, 167000, 12.) == 0.);
    assert(ages.estimate(0, 13000, std::numeric_limits<double>::infinity()) == 0.);
    ages.note({0, 12700, 0, 51});
    assert(ages.estimate(0, 13700, 12.) == 0.);
    ages.note({4, 12700, 60, 500});
    assert(ages.estimate(4, 13700, 12.) == 0.);
    ages.note({5, 12700, 60, 138});
    assert(ages.estimate(5, 13700, 12.) == 140.);
    for (unsigned i = 6; i < 70; ++i) {
      ages.note({i, 12700, 60, 60});
    }
    assert(ages.estimate(5, 13700, 12.) == 0.);
    assert(ages.estimate(69, 13700, 12.) == 79.);
    ages.reset();
    assert(ages.estimate(69, 13700, 12.) == 0.);
  }
}  // namespace

/** @brief Run the deterministic tests and report model comparisons. */
int main() {
  tests();
  Random rng;
  std::array<Summary, 6> summaries;
  for (int i = 0; i < trials; ++i) {
    simulate(rng, summaries);
  }
  std::cout << std::fixed << std::setprecision(3)
            << "strategy,sessions,frames,mean_error_deg,mean_reduction_pct,p05_reduction_pct,sessions_worse,corrected_frames,corrected_frames_worse_pct\n";
  for (auto &summary : summaries) {
    summary.print();
  }
}
