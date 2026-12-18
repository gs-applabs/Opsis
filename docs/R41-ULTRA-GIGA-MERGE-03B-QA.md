# R4.1 MERGE 03B — isolated historical QA fixtures

All 13 listed branches are isolated miniature test/installer fixtures (2–18 files each), not alternative complete product trees. Git compare reports mass deletions because their original commits replaced the full source tree with a fixture; those deletions must never be replayed. Full recursive tree inventories and unique commit descriptions were inspected. The current native Explorer C++ code already includes the MSVC name resolution, IUnknown construction and COM export fixes from 2ada5b57; current UI smoke/UiAudit exercises Help, DeskFlip and caption/layout; newer installer pipeline handles numeric PE versions and exact upgrade integrity. No historical test fixture supersedes current implementation or authorizes a release.

Preserve all original fixture trees through real additional Git parents and an exact indexed manifest; no duplicate source copies in active tree, no older workflow triggers, no execution of old check.zip or installer. These are historical QA artifacts, not evidence that the current product passes all their tests. Original branches remain intact. Distinguish historical test consolidation from current functional certification.

- [opsis-275-wallpaper-check](https://github.com/gs-applabs/Opsis/tree/fad6f90092c751b0afbd40e1f986ef06ada4cba5): 18 exact files
- [opsis-276-native-check](https://github.com/gs-applabs/Opsis/tree/a5e98bb240b5f98acdb27cc1a2c9999b79e8d1ac): 13 exact files
- [opsis-277-audit-installer](https://github.com/gs-applabs/Opsis/tree/5ff61aabca4264bdd19c6ca31575e070b304225c): 11 exact files
- [opsis-277-explorer-check](https://github.com/gs-applabs/Opsis/tree/54f62d57f10d392160488a1c7b397bd089a47714): 11 exact files
- [opsis-277-layout-audit](https://github.com/gs-applabs/Opsis/tree/b0a5e3f7ac6609d103b664645edb9a0b27872e31): 8 exact files
- [opsis-278-ui-check](https://github.com/gs-applabs/Opsis/tree/67835df9539b36793dd430af0944939b349d7c31): 18 exact files
- [opsis-studio19-taskbar-audit](https://github.com/gs-applabs/Opsis/tree/992ffc730e0707ce13fbe03944fc360cea5bec13): 7 exact files
- [opsis-studio21-inno-build](https://github.com/gs-applabs/Opsis/tree/e476b0fbcf32188bc81ddc850a3c94b023ec006c): 6 exact files
- [opsis-studio22-gallery-check](https://github.com/gs-applabs/Opsis/tree/6f02fd2df5e7f5f74b6252aab9b60c9fccbd80b7): 11 exact files
- [opsis-studio22-help-check](https://github.com/gs-applabs/Opsis/tree/d8a87394b13d2dd6ef149194fd8403d08ab81fd1): 2 exact files
- [opsis-studio22-inno-build](https://github.com/gs-applabs/Opsis/tree/e3783e691130c3d6016e5475d8071848eb6c5712): 10 exact files
- [opsis-studio22-islands-inno](https://github.com/gs-applabs/Opsis/tree/6b114094626093b6bb4417b673bcbc2eb2b073cb): 6 exact files
- [opsis-studio23-weather-check](https://github.com/gs-applabs/Opsis/tree/d0c415cf0a233acbb107651926b625f69cc8787d): 11 exact files
