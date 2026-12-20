/**
 * @file turn_bench.cpp
 * @brief Deterministic closed-loop tests of late_view.hpp on synthetic controller turns.
 *
 * Compares the orientation of one off-centre image ray at 70% width. The
 * central reticle and border pixels are intentionally unchanged. This models
 * a rotating camera, never the game simulation or the arrival time of events.
 */
#include "late_view.hpp"

#include <cassert>
#include <iomanip>
#include <iostream>
#include <numeric>
#include <string_view>
#include <vector>

namespace {
  using namespace suncat;
  constexpr double rad = 3.141592653589793 / 180.0;

  /** @brief Smooth sweeps, tiny corrections, sudden reversals and a snap stop. */
  double stick(int timeMs) {
    const int t = timeMs % 8000;
    if (t < 600) {
      return 0;
    }
    if (t < 2150) {
      return .48 * std::sin((t - 600) * .006);
    }
    if (t < 2400) {
      return 0;
    }
    if (t < 5000) {
      return ((t - 2400) / 190) % 2 ? -.72 : .72;
    }
    if (t < 5500) {
      return 0;
    }
    if (t < 7000) {
      return .27 + .105 * std::sin(t * .012);
    }
    if (t < 7430) {
      return .95;
    }
    return 0;
  }

  /** @brief Reproduce the shader displacement for an unguarded ray with a 90 degree horizontal FOV. */
  double shaderShift(double degrees) {
    const double old = std::atan(.4);
    const double wanted = std::tan(old + degrees * rad);
    return (std::atan(.4 + std::clamp(wanted - .4, -.05, .05)) - old) / rad;
  }

  /** @brief Estimate error over a stream with network jitter, a variable frame cadence and held frames. */
  void run(int rtt, int fps, double speed, double lag, bool inverted, std::string_view preset) {
    const int length = 32000;
    Calibration app;
    app.ageMs = rtt + 16.;
    Calibration game = app;
    game.turnRate = speed;
    game.response = speed == 140. ? 1.45 : 1.7;
    if (preset == "gentle") {
      app.turnRate = 96.;
      app.smoothingMs = 16.;
    } else if (preset == "tuned") {
      app.turnRate = speed;
      app.smoothingMs = lag;
      app.response = game.response;
    }
    LateView view;
    view.hold(true);
    std::vector<double> positions(length + 1);
    std::vector<double> before, after, naive;
    double rate = 0., velocity = 0., target = 0.;
    int lastFrame = 0, n = 0, worsened = 0, moving = 0;
    for (int t = 0; t < length; ++t) {
      if (t % 4 == 0) {
        const double x = stick(t);
        target = LateView::rate(x, 0, game).yaw * (inverted ? -1 : 1);
        velocity = LateView::rate(x, 0, app).yaw;
        view.observe(t, x, 0, false, app);
      }
      if (lag > 0) {
        rate += (target - rate) * (1. - std::exp(-1. / lag));
      } else {
        rate = target;
      }
      positions[t + 1] = positions[t] + rate * .001;
      if (t < int(n * 1000.0 / fps)) {
        continue;
      }
      ++n;
      const double jitter = std::sin(n * .737) * 3.2 + std::cos(n * .149) * 1.8;
      const double spike = n % (fps * 3) <= 1 ? 32. : 0.;
      // A view can never display an older frame after a newer one.
      lastFrame = std::max(lastFrame, t - int(std::lround(rtt + 16. + jitter + spike)));
      const double expected = positions[t] - positions[lastFrame];
      const double shift = shaderShift(view.estimate(t, app).yaw);
      const double instant = shaderShift(std::clamp(velocity * app.ageMs * .001, -app.maxAngle, app.maxAngle));
      if (std::abs(expected) < .01 && std::abs(shift) < .01 && std::abs(instant) < .01) {
        continue;
      }
      before.push_back(std::abs(expected));
      after.push_back(std::abs(expected - shift));
      naive.push_back(std::abs(expected - instant));
      if (std::abs(shift) > .01) {
        ++moving;
        if (after.back() > before.back() + .05) {
          ++worsened;
        }
      }
    }
    const auto mean = [](const std::vector<double> &values) {
      return std::accumulate(values.begin(), values.end(), 0.) / values.size();
    };
    const auto p95 = [](std::vector<double> values) {
      std::sort(values.begin(), values.end());
      return values[static_cast<unsigned>(.95 * (values.size() - 1))];
    };
    std::cout << rtt << ',' << fps << ',' << speed << ',' << lag << ',' << inverted << ',' << before.size()
              << ',' << mean(before) << ',' << mean(naive) << ',' << mean(after) << ',' << p95(before) << ',' << p95(after)
              << ',' << 100. * (1. - mean(after) / mean(before)) << ',' << 100. * worsened / std::max(1, moving) << '\n';
  }

  /** @brief Verify caps, neutral controls, discontinuities, precision suppression and stale state. */
  void tests() {
    LateView view;
    Calibration c;
    view.observe(0, 1, 0, false, c);
    assert(view.estimate(60, c).yaw == 0.);
    view.hold(true);
    view.observe(10, .025, .008, false, c);
    assert(view.estimate(30, c).yaw == 0.);
    view.observe(30, 1, 0, false, c);
    assert(std::abs(view.estimate(40, c).yaw - 1.4) < 1e-8);
    assert(std::abs(view.estimate(60, c).yaw - c.maxAngle) < 1e-8);
    view.observe(60, -1, 0, false, c);
    assert(std::abs(view.estimate(90, c).yaw) < 1e-8);
    assert(view.estimate(124, c).yaw < 0);
    view.observe(125, 1, 1, true, c);
    assert(view.estimate(130, c).pitch == 0);
    view.observe(140, 1, 1, false, c);
    assert(view.estimate(250, c).yaw == 0.);
    Turn d = view.estimate(270, c);
    assert(d.pitch > 0 && std::hypot(d.yaw, d.pitch) <= c.maxAngle + 1e-8);
    assert(view.estimate(593, c).yaw == 0.);
    for (int i = 0; i < 3000; ++i) {
      view.observe(600 + i, -.4, .25, false, c);
    }
    assert(view.estimate(3600, c).yaw < 0);
    view.observe(10, 1, 0, false, c);
    assert(view.estimate(12, c).yaw == 0.);
    view.hold(true);
    view.observe(15, 1, 0, false, c);
    view.hold(false);
    assert(view.estimate(25, c).yaw == 0.);

    // Exact step response and partial integration, even across simultaneous axis events.
    view.hold(true);
    c.turnRate = 10.;
    c.smoothingMs = 20.;
    c.ageMs = 25.;
    view.observe(100, -1, 0, false, c);
    view.observe(100, 1, 0, false, c);
    assert(std::abs(view.estimate(110, c).yaw - .01 * (10. - 20. * (1. - std::exp(-.5)))) < 1e-10);
    const double expected = .01 * (25. - 20. * (std::exp(-.75) - std::exp(-2.)));
    assert(std::abs(view.estimate(140, c).yaw - expected) < 1e-10);
    for (int t = 101; t <= 140; ++t) {
      view.observe(t, 1, 0, false, c);
    }
    assert(std::abs(view.estimate(140, c).yaw - expected) < 1e-10);
    view.observe(140, 0, 0, false, c);
    assert(view.estimate(166, c).yaw > 0.);
    view.observe(650, -1, 0, false, c);
    assert(view.estimate(650, c).yaw == 0.);
    assert(view.estimate(660, c).yaw < 0.);
    view.observe(661, -1, 0, true, c);
    assert(view.estimate(662, c).yaw == 0.);
    view.observe(663, 0, 0, false, c);
    assert(view.estimate(795, c).yaw == 0.);
    view.reset();
    assert(view.estimate(800, c).pitch == 0.);
  }
}  // namespace

/** @brief Write one CSV row per simulated route and game response. */
int main(int argc, char **argv) {
  const std::string_view preset = argc == 1 ? "basic" : argv[1];
  if (argc > 2 || (preset != "basic" && preset != "gentle" && preset != "tuned")) {
    std::cerr << "Usage: turn_bench [basic|gentle|tuned]\n";
    return 2;
  }
  tests();
  std::cout << std::fixed << std::setprecision(3)
            << "rtt_ms,fps,game_speed_dps,smoothing_ms,inverted,samples,mean_original_deg,mean_last_input_deg,mean_history_deg,p95_original_deg,p95_history_deg,mean_reduction_pct,corrected_frames_worse_pct\n";
  for (const int rtt : {40, 60, 80, 100}) {
    for (const int fps : {60, 120}) {
      run(rtt, fps, 140., 12., false, preset);
    }
  }
  run(60, 60, 140., 0., false, preset);
  run(60, 60, 80., 38., false, preset);
  run(60, 60, 220., 5., false, preset);
  run(60, 60, 140., 12., true, preset);
}
