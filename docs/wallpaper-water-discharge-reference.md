# Water-wheel discharge / reference profile — 2026-12-08

Owner: existing OPSIS wallpaper production pipeline. Scope: offline asset production and validation; no new runtime renderer, no PowerShell 7, no paid API. This is a prototype work package for the 3.6.0.3750 development branch, not a certified shipping effect.

## Existing technology inspected
- `src/Widgets/wallpaper/weather.js`: Canvas 2D weather, wind, ripples, splashes and specular light paths.
- `src/Widgets/wallpaper/studio-landscapes.js`: shared `waterBands` GLSL optics for water surfaces.
- Those are retained as the existing runtime owners. Neither inspected file supplies a rotating wheel discharge model. Do not fork either renderer.

## Reference registry
| Reference | Author | License | Purpose |
|---|---|---|---|
| https://commons.wikimedia.org/wiki/File:Storckensohn_water_wheel.ogv | Tangopaso | Public domain / PD-self | Overshot mill, wheel and actual falling water |
| https://commons.wikimedia.org/wiki/File:Oberschlaechtiges_Wasserrad.ogv | Panoramafotos.net | CC BY 3.0, https://creativecommons.org/licenses/by/3.0/ | Overshot wheel in operation, Deutsches Museum |
| https://commons.wikimedia.org/wiki/File:Overshot_water_wheel_schematic.svg | See source page | Reference only; verify license before reuse | Direction of rotation and discharge geometry |
| https://docs.blender.org/manual/sl/4.4/physics/fluid/type/domain/liquid/particles.html | Blender documentation | Reference only | Liquid, foam and spray separation |

Reference pages verified; original video download was blocked by the current network. No media from those sources was embedded or redistributed. Any future reuse of CC BY media must include attribution and modifications; prefer PD/CC0 or original assets.

## Model / acceptance contract
- Match the wheel class to the actual scene. For an overshot wheel, water enters at the top, rotates with buckets and releases on the descending side; falling water accelerates downward under gravity.
- Connect the discharge, spray, impact and downstream foam. No static baked waterfall behind a separately moving one; no periodic diagonal line overlay, no unrelated scene pixels in fluid textures.
- Wheel rims, spokes and paddles must rotate together about a single stable horizontal axle.
- Use masks separating solid foreground (including stone stair edges, quay, post, lantern) from river flow; zero geometry displacement outside liquid.
- Waterline and vessel reflection must follow the actual hull; collision must deflect the hull downstream without penetrating the post. Use subpixel transforms and continuous yaw; no quantized pose jumps.
- Reference-guided analytic water is a production approximation, not a full liquid solver. For higher fidelity, use a baked liquid/foam/spray simulation from an existing tool and composite into WebM through the existing pipeline. Do not add a competing runtime engine.
- Final acceptance: review actual encoded motion (not just frame count or sparse frames), visible geometry, water continuity, boat contact, 30–60 s loop; 1920x1080 native or explicitly labeled upscale, 60 calculated frames/s, AMD runtime QA. No promotion without approval.
- AC03 Rome V20 uses the new offline water prototype, prior V19 upper-layer motion, and a restored rigid stair boundary. Still requires optical QA; full hydrodynamics and seamless boat-loop are not claimed. AC01 V7 and AC02 V8 must remain unchanged.
