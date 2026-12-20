/**
 * @file postprocess.hpp
 * @brief Optional experiments for Moonlight Qt's existing libplacebo Vulkan path.
 * @details Only the two shaders compiled into the binary are ever parsed.
 */
#pragma once

#include "budget.hpp"
#include "controller.hpp"
#include "shaders.hpp"

#include <libplacebo/renderer.h>

namespace suncat {

  /** @brief Track the decisions for the current render call, without persisting game data. */
  struct Effects {
    bool view = false;  ///< A nonzero angle is being applied to the scene.
    bool upscale = false;  ///< Exact 2x reconstruction is active.
    bool warming = false;  ///< A single neutral pass compiles the view hook at startup.
  };

  /** @brief A renderer owns its own hooks. Stream state remains separate from network input. */
  class Postprocess {
    const pl_hook *view = nullptr;  ///< Camera reprojection.
    const pl_hook *upscale = nullptr;  ///< Single-frame reconstruction.
    const pl_hook *active[2] {};  ///< Storage lives through pl_render_image().
    bool warm = false;  ///< Do not compile a shader for the first time during a turn.

    /** @brief Validate each dynamic uniform before writing through the libplacebo union. */
    bool set(const char *name, float value) {
      for (int i = 0; i < view->num_parameters; ++i) {
        const auto &p = view->parameters[i];
        if (!p.name || std::strcmp(p.name, name) != 0) {
          continue;
        }
        if (!p.data || p.type != PL_VAR_FLOAT || p.mode != PL_HOOK_PAR_DYNAMIC) {
          return false;
        }
        p.data->f = std::clamp(value, p.minimum.f, p.maximum.f);
        return true;
      }
      return false;
    }

  public:
    Budget budget;  ///< Nonblocking timings and automatic reversion to unmodified frames.
    /** @brief The libplacebo GPU must outlive this object or an explicit close(). */
    Postprocess() = default;
    Postprocess(const Postprocess &) = delete;
    Postprocess &operator=(const Postprocess &) = delete;

    /** @brief No resources are left if close() was called before GPU disposal. */
    ~Postprocess() {
      close();
    }

    /** @brief Release before destroying the Moonlight Vulkan device. */
    void close() {
      if (view) {
        pl_mpv_user_shader_destroy(&view);
      }
      if (upscale) {
        pl_mpv_user_shader_destroy(&upscale);
      }
      warm = false;
    }

    /** @brief Initialize only explicitly requested effects. Failed hooks remain disabled. */
    bool init(pl_gpu gpu, int fps = 60) {
      close();
      budget = {};
      budget.limitUs = option("SUNCAT_BUDGET_US", Budget::recommended(fps), 0, 10000);
      if (settings().view) {
        view = pl_mpv_user_shader_parse(gpu, shaders::turn, sizeof(shaders::turn) - 1);
        if (view && (!set("sc_yaw", 0) || !set("sc_pitch", 0) ||
                     !set("sc_half_tan", static_cast<float>(std::tan(settings().fov * .00872664626))))) {
          pl_mpv_user_shader_destroy(&view);
        }
      }
      if (settings().upscale && gpu->glsl.compute && gpu->glsl.max_group_threads >= 64 &&
          gpu->glsl.max_group_size[0] >= 8 && gpu->glsl.max_group_size[1] >= 8) {
        upscale = pl_mpv_user_shader_parse(gpu, shaders::upscale, sizeof(shaders::upscale) - 1);
      }
      return (!settings().view || view) && (!settings().upscale || upscale);
    }

    /** @brief Keep the original fast path for normal Moonlight sessions. */
    bool enabled() const {
      return !budget.bypass && (view || upscale);
    }

    /** @brief Append opt-in hooks only on compatible SDR frames. No frame is buffered. */
    Effects attach(pl_render_params &params, const pl_frame &input, int srcW, int srcH, int dstW, int dstH, Turn turn) {
      Effects effects;
      budget.begin();
      if (!enabled() || params.num_hooks != 0 || srcW <= 0 || srcH <= 0 ||
          dstW <= 0 || dstH <= 0 || pl_color_space_is_hdr(&input.color)) {
        return effects;
      }
      int count = 0;
      const auto &y = input.planes[0];
      if (upscale && input.num_planes >= 2 && y.texture && !y.flipped && y.components == 1 &&
          y.component_mapping[0] == 0 && pl_color_system_is_ycbcr_like(input.repr.sys) &&
          input.repr.bits.color_depth <= 8 && input.repr.bits.sample_depth <= 8 &&
          y.texture->params.w == srcW && y.texture->params.h == srcH &&
          dstW == 2LL * srcW && dstH == 2LL * srcH) {
        active[count++] = upscale;
        effects.upscale = true;
      }
      if (view && std::isfinite(turn.yaw) && std::isfinite(turn.pitch)) {
        effects.view = std::abs(turn.yaw) > .00001 || std::abs(turn.pitch) > .00001;
        effects.warming = !warm && !effects.view;
        if (effects.view || effects.warming) {
          set("sc_yaw", static_cast<float>(turn.yaw * .01745329252));
          set("sc_pitch", static_cast<float>(turn.pitch * .01745329252));
          active[count++] = view;
          warm = true;
        }
      }
      if (count) {
        params.hooks = active;
        params.num_hooks = count;
        if (!params.info_callback) {
          params.info_priv = &budget;
          params.info_callback = Budget::count;
        }
      }
      return effects;
    }

    /** @brief Fall back to the stock path after any error in our hooks. */
    bool healthy(pl_renderer renderer) {
      if (enabled() && (pl_renderer_get_errors(renderer).errors & PL_RENDER_ERR_HOOKS)) {
        close();
        return false;
      }
      return true;
    }
  };

}  // namespace suncat
