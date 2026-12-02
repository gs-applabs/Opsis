# OPSIS Cinematic Rendering Engine — R1
Offline proof-of-concept, not a production-ready photorealistic engine. No paid services, network access, API keys, or externally downloaded models used.

## Run
Python 3.11+ with NumPy, OpenCV, trimesh and FFmpeg/FFprobe on PATH. `python -m pip install -r requirements.txt` in an environment with network or local wheels. `python backend.py` reports actual availability. `python test_engine.py` runs the automated unit tests. `python batch.py --scene all --output output` renders the three available technical prototype scenes; `--preview` creates preview frames only. For a manually authored source-image/mask recipe: `python batch.py --recipe path/to/scene.json --output output`.

## Shared core
- alpha-premultiplied sprite resampling, focal projection, static mesh import and simple CPU triangle rasterizer with per-pixel depth, periodic timing, explicit masks, WebM encode and decode checks, WebP poster, SHA256.
- `plate.py`: explicit hashed source images, source/license validation, water/heat/cloud displacement, perspective sprite paths, optional occlusion masks, periodic rain/snow/sparks/petals. The author must supply clean photographic plates, accurate masks and actual object assets. These are image effects, not true fluid simulation or AI synthesis. No automated background reconstruction or skeletal animation yet.
- `backend.py`: optional Blender executable bridge; Blender was not present and the bridge was not exercised. No GPU or installed local AI generation pipeline; no claim of working AI video.
- Three rendered original procedural prototypes: 03 Aurora Borealis, 11 Saturn Beyond the Rings, 14 Mechanical Time. These are engineering tests, not approved photorealistic assets. All 15 requested scenes remain in `production-queue.json` with status. Do not ship prototypes as final or integrate into installer without review.
- 1920x1080 native, 60 FPS, 30 seconds, 1800 verified frames per rendered prototype; generated timeline periodic at 0/T. Exact decoded first/last frames are not necessarily identical (the last frame precedes T by 1/60s).

## Blocking tasks
Real high-quality source plates and assets, import/retarget skeletal animations, PBR rendering and lighting, volumetric smoke/fire/liquid simulation, real local AI backend with suitable GPU, 4K performance, automatic visual-defect detection and Windows playback/install validation. Direct HTTP requests in this runtime failed DNS resolution; Blender absent; CUDA unavailable. `trimesh` static geometry import tested only with a locally generated GLB; external asset licenses and file content not yet verified. No official game assets copied. Existing Christmas V6, Volos V7 and Cyberpunk 01 V5 are untouched.
