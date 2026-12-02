# OPSIS Cinematic Rendering Engine R3
Original offline engineering renderer. R2 develops the common engine before mass production. 03 Aurora and 11 Saturn are rejected by the user; retained in R1 history only and not selectable in R2 batch. Mechanical Time R2 was approved by the user and packaged unchanged in the REVIEW overlay. No generated image requests, paid APIs, downloaded models, or game asset extraction in this pass.

## Run
Python 3.11+ / NumPy / OpenCV / trimesh / FFmpeg. `python -m unittest -v test_engine test_r2 test_r3` runs 22 tests. `python backend.py` reports actual runtime availability. `python batch.py --scene 14-mechanical-time-r2 --output output --preview` creates one review frame. `python render_parallel.py --scene 14-mechanical-time-r2 --output output/Mechanical-Time.webm --workers 3` renders independent frame chunks in chronological order, then validates the resulting file. `python batch.py --recipe path/to/recipe.json --output output` renders an authored plate recipe.

## R2 additions
- `materials.py`: normal maps from relief, bevel shading, metal/environment lighting independent of object rotation; display-space approximation, not physical PBR or path tracing.
- `mechanical.py`: 48/24/36/24 involute spur gear teeth, common module, 20-degree pressure angle, approximate root transition, fixed shafts and jewels. Analytically synchronized at +3/-6/+4/-6 revolutions per 30s. Tests check center distances, gear phase, tooth dimensions and non-neighbour clearance. Artistic skeleton-watch-inspired mechanism, not a fully functioning mechanical timepiece or a manufactured CAD model.
- `gltf_motion.py`: local GLB2 animation subset (LINEAR/STEP translation, rotation, scale, quaternion slerp, hierarchy, four-weight linear skinning). Synthetic triangle/joint fixture validated and integrated into `plate.py` with explicit hashed asset, clip duration, node, scale, position, focal, optional occlusion mask. Unsupported morph/sparse/cubic/external buffers rejected. No PBR materials, texture loading, retargeting or external rig library tested; per-model depth, not shared 3D depth across all layers.
- `render_parallel.py`: ordered independent encoding chunks and native endpoint validation. Periodicity check at t=0/T is not itself proof of a smooth source clip seam. Report final decoded frame count separately.
- `production-queue.json` and `addon-inventory-audit.json`: 112 recovered add-on entries reviewed; 2 explicit rejections, 6 additional overlap holds pending redesign, Mechanical Time exception. Standard and separate weather preview inventories still need separate inspection. Mechanical Time R2 is user-approved; its installer is not yet certified.

## Remaining gates
Complete asset acquisition/license validation; external rig import/render compatibility; full PBR backend and near-plane/shared scene depth; fluid/fire/smoke simulations; local AI model backend and hardware; visual defect detection and 4K full-length certification; originality check against all installed collections; native Windows playback and installer certification. Blender, CUDA and diffusers unavailable here. No claim that the engine is complete. Existing Christmas V6, Volos V7, Cyberpunk V5 unchanged.

## R3 additions
- `depth_scene.py`: shared camera-space depth across consecutive opted-in opaque meshes; near-plane polygon clipping; binary foreground holdouts. Static local meshes and animated GLB can share a camera by setting `shared_depth: true`; identical `focal` and `near` required. Legacy 2.5D layer behavior retained. Not a transparent volumetric or full PBR renderer.
- `quality.py`: decoded frame cadence checks and first/last adjacent MAE diagnostic, included in normal batch and parallel output. Manual visual review remains mandatory; MAE is not an aesthetic or seamless-loop certification.
- `smoke_4k.py`: one-second 3840x2160/60fps shared-depth fixture; 60 frames decoded; 4k-smoke-validation.json records measured results. Full-length complex 4K certification pending.
- `production-queue.json`: Mechanical Time R2 approved and packaged with stable ID; 03 and 11 remain rejected; no new scene production.
- No new generated images or paid APIs; Blender/CUDA not available in current environment. External animated asset acquisition, textured PBR, fluid/volumetric simulation, local AI, and Windows playback remain outstanding.
