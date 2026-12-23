# Opsis origins

Application foundation: Opsis 2.6.0 source and Windows x64 dependencies supplied with this project. See LICENSE, THIRD_PARTY_NOTICES.md and src/Widgets/wallpaper/landmarks/ATTRIBUTION.md for upstream notices.

Studio adds its main window layout, grouped navigation and overview, the revised zone and container editors, GIF frame preview and selection, and the in-wallpaper music renderer. The music renderer includes the canvas visualizations from the MIT-licensed Opsis Media Suite, adapted to system loopback audio and the desktop palette. The included Music Suite notice identifies that project's license.

The 12 landscape photographs are individually attributed and licensed in `src/Widgets/wallpaper/scenes/ATTRIBUTION.md` and the adjacent manifest. The other capital scenes are original stylized illustrations rendered in code.

Studio.4 adds an original AI-generated mountain-lake wallpaper and its runtime weather effects. The image is illustrative of an Epirus-style landscape, with no claim that it depicts a specific physical viewpoint.


The four Ancient Athens lighting images were supplied for this edition. They are an artistic reconstruction of the city.

The 52 city backgrounds in `widgets/wallpaper/scenes/greece/` were supplied for this edition.


## Cinematic Worlds — development review material (not yet distributed)

The following external sources are used in, or selected for, the development review pipeline. These entries are **not a statement that their media or models are installed**. Preserve all existing shipped credits above. Before any cinematic pack is distributed, its exact used assets and modifications must be registered with the pack and reflected in these in-app notices.

| Asset / use | Creator or source | License | Changes / state |
|---|---|---|---|
| Red Canyon rock_2 | [Poly Haven](https://polyhaven.com/a/rock_2) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | UV mapping, color tint and authored canyon geometry; review |
| Red Canyon coast_sand_rocks_02 | [Poly Haven](https://polyhaven.com/a/coast_sand_rocks_02) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Authored banks and riverbed; review |
| Firefly Hollow pine_bark | [Poly Haven](https://polyhaven.com/a/pine_bark) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | UV mapping on original review trunks |
| Firefly Hollow forrest_ground_01 | [Poly Haven](https://polyhaven.com/a/forrest_ground_01) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | UV mapping on authored terrain; review |
| Pine Sapling Small | [Poly Haven](https://polyhaven.com/a/pine_sapling_small) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Variant instancing, rooted foliage deformation; review |
| Fern 02 | [Poly Haven](https://polyhaven.com/a/fern_02) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Variant instancing and wind; review |
| Grass Medium 01 | [Poly Haven](https://polyhaven.com/a/grass_medium_01) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Scatter and rooted wind; review |
| Dandelion 01 | [Poly Haven](https://polyhaven.com/a/dandelion_01) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Scatter and rooted wind; review |
| Pine Roots | [Poly Haven](https://polyhaven.com/a/pine_roots) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Static instancing; review |
| Scots Pine | [tevy.dev](https://tevy.dev/models/scots-pine) | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) | Mature canopy candidate; acquisition/render pending |
| Barn Owl | [vinish.dev](https://vinish.dev/free-3d-models/birds) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Animated path and framing by GS App Labs; native review |
| Pigeon | [vinish.dev](https://vinish.dev/free-3d-models/birds) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Candidate; path/framing review pending |
| White Stork | [vinish.dev](https://vinish.dev/free-3d-models/water-birds) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Candidate; path/framing review pending |
| Golden Eagle | [vinish.dev](https://vinish.dev/free-3d-models/eagles-hawks-and-owls) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Candidate; path/framing review pending |
| Red Fox | [vinish.dev](https://vinish.dev/free-3d-models/wolves-and-foxes) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Candidate; gait/path review pending |
| Gray Wolf | [vinish.dev](https://vinish.dev/free-3d-models/wolves-and-foxes) | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | Candidate; gait/path review pending |

Powered by Poly Haven. See https://polyhaven.com/license. Individual source author names where supplied by providers must be retained in final pack receipts. Original scene composition, lighting, path logic and effects are by GS App Labs.


## Seasonal R5 — built-in installer review payload

Six owner-approved R5 reconstructions (Autumn, Carnival, Easter, Spring, Summer and Winter Spectrum) are recovered byte-for-byte from historical release `wallpapers-addon-v1.4.6` ([run 51290138147](https://github.com/gs-applabs/Opsis/actions/runs/51290138147)). The candidate main installer stages only those exact six videos; posters derive from the first frame; local playback wrappers and bilingual metadata are newly authored. Original source-asset creator/license and commercial distribution review remains pending; not production release authorization. No excluded Christmas/Heywood or unapproved review draft is included by this change. See `wallpapers/builtin-video/inventory.json` in the candidate payload for exact media and poster hashes.


## Fog Valley V2 — existing approved Weather video recovery candidate

The existing `opsis-100-066` adaptation is pinned by `addons/opsis-100/authoring/weather-2026-12-08/approved-videos.json`, not a new cinematic scene. Original: [Fog disappears over Koblenz (in Germany) in September 2016 (time laps).webm](https://commons.wikimedia.org/wiki/File:Fog_disappears_over_Koblenz_(in_Germany)_in_September_2016_(time_laps).webm), creator Renepick, [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/). Historical OPSIS adaptation: fixed crop, scaling, retiming, interpolation, loop attempt, muted VP9 encoding. The adapted video and derived poster retain CC BY-SA 4.0; the local per-wallpaper attribution and About notice are retained. Historical time-lapse, not a newly created real-time 3D scene. Exact recovery and installed verification are pending; no new publication.
