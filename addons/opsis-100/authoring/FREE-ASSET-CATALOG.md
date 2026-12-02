# Free model sourcing — OPSIS Gaming and Cinematic
2026-12-02. Candidate catalog, not downloaded or render-tested.
No paid service, API key or subscription is a production dependency.
## CP01 priority
- NIXO, Sci-fi flying car cyberpunk edition, CC BY as displayed: https://sketchfab.com/3d-models/free-sci-fi-flying-car-cyberpunk-edition-283ea33db694496e9709752843bae9f8
- PolygonMBW, CyberPunk Flying Car Made in Blender, CC BY as displayed: https://sketchfab.com/3d-models/cyberpunk-flying-car-made-in-blender-615814bcca5b407687472d7f94df830e
- FlanCasero, animated low-poly koi fish, CC BY as displayed: https://sketchfab.com/3d-models/animated-low-poly-koi-fish-65fc24a235f64bf3b4951c0111d0e4d4
- Quaternius, Animated Cute Fish Pack: https://quaternius.com/packs/cutefish.html ; CC0 koi alternative: https://poly.pizza/bundle/Animated-Fish-Bundle-44zhHN1UbT
- Quaternius, Cyberpunk Game Kit: https://quaternius.com/packs/cyberpunkgamekit.html ; CC0 low-poly geometry, not photoreal finished art.
## Shared asset libraries
- Quaternius animated fish: https://quaternius.com/packs/animatedfish.html ; CC0. Ocean Life.
- Quaternius animated animals: https://poly.pizza/bundle/Animated-Animal-Pack-ILAPXeUYiS ; CC0.
- Poly Haven: https://polyhaven.com/ ; CC0 HDRI, models, textures.
- ambientCG: https://ambientcg.com/ ; CC0 PBR.
- Gobkit: https://gobkit.com/freebies ; CC0 glTF candidates, low poly.
- Mixamo: https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html ; optional free account, rendered output use subject to terms; do not redistribute raw files.
## Open rendering tools
- Blender (Cycles/Eevee, rigging, ocean, geometry nodes); https://www.blender.org/
- Mantaflow: https://www.mantaflow.com/ ; fluid and smoke.
- OpenBillow: https://github.com/LittleRags/openbillow-public ; GPL-3.0-or-later, optional NVIDIA GPU, verify compatibility.
- Wan2.1: https://github.com/Wan-Video/Wan2.1 ; Apache 2.0 models, local image-to-video requires compatible resources, optional and untested. Do not equate 1.3B text-to-video with image-to-video.
## Acquisition gate
Record original asset URL, author, exact license/version, timestamp, archive SHA256, required attribution, derivative changes, third-party IP checks. No unlicensed game rips or commercial logos without review. Prefer CC0; CC BY credit in installer and gallery. Verify actual binary, geometry, animation, formats, and license before acceptance. Sketchfab may require a free account. Low-poly assets are acceptable as distant silhouettes or holograms, not automatically for close photorealistic subjects.
## CP01 workflow
Keep existing city plate. Remove original static fish and vehicle cleanly; reconstruct occluded background. Use animated koi geometry, emission/transparency, periodic swimming and depth ordering. Use flying-car geometry, controlled spline with perspective and lighting, building occlusion masks; avoid duplicating original static vehicles. Render transparent passes, composite with rain and smoke, test 30s seam and decode 1800 FHD frames. No claim of current implementation.
