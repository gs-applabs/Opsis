# R4.1 MERGE 03D — maintenance inventory and CI isolation

Base b120dca08bacc77eed0bd2083471845e3aecf221; reviewed maintenance tip e9a95ead9b0f088e4e20d019809abf9779fd1a02; common ancestor 4a1a7f755d3e90d82466dde7967a0757ff824d44. Complete recursive trees (1261 / 1014 / 1051 entries, no truncation) show 42 identical changed blobs, 37 clean changed paths, 69 conflicting paths (counts to be reconciled against rename metadata), no branch deletions requiring replay. Preserve historical release and settings evidence below as original blobs, never as current release approval. Source conflicts and old provider pins remain open; no maintenance merge ancestry is claimed. Do not copy obsolete workflow triggers or downgrade version.

03C exact CI: core 50240716646 success, actual installer upgrade 50240716539 success, plugin 50240716636 failure (81/82 Node checks; one archived WeatherSkyMask fixture auto-discovered by bare node --test, missing relative module). Scope CI to explicit recursive active tests, fail on empty selection, preserve historical fixture, add regression. Actual plugin host acceptance pending new run.

Recovered evidence:
- RELEASE-NOTES-3.0.0.3620.md (0f30e0f16e80b329d8b38dea54fdd2765f0a1ccf)
- RELEASE-NOTES-3.0.0.3625.md (76489ebad75ce44ae117f2f6156a9d1d597de15d)
- RELEASE-NOTES-3.0.0.3630.md (847e55024d1d17a775e95199d5d3650fd5e01672)
- RELEASE-NOTES-3.0.1.3645.md (b6389a0d8623c575685ae0cf45f1ed5affe1bffd)
- docs/OPSIS-3.0.0.3625-SETTINGS-DELTA.json (6f649f8a9fb38ccbe9a879494e2f5e0b5e72b836)
- docs/OPSIS-3.0.0.3630-SETTINGS-DELTA.json (6f649f8a9fb38ccbe9a879494e2f5e0b5e72b836)
- docs/OPSIS-3.0.1.3645-SETTINGS-DELTA.json (76712b4dc503b4de9f1af1d64a14d049f33077ea)
- docs/OPSIS-APPROVED-SEASONAL-R5.json (1d49b555f482462ec9de036a07147be364c0dad6)
- release/3.0.0.3620-readiness.json (c7f87a51ec3b81c13615d72966e92c9522be216a)
- release/3.0.0.3625-readiness.json (4119b7fd2d27478e23bf27e087b4bc8f86e0832c)
- release/3.0.0.3630-readiness.json (f434cd3a515d7a07b25cb4e2f12bc96cb4862c15)
- release/3.0.1.3645-readiness.json (98a89ca1026bddb7ba8030939de5303bdaba334e)
