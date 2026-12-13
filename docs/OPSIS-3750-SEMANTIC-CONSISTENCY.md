# 3750 semantic consistency follow-up

Baseline ee56e0739cd8b7f564b99ef78f9d71a68ca5e3c3: CI whole-tree scan reported 1011 tracked files, 619 scanned text files, 295 active C# files, zero gate errors. Review markers were 591 version literals, 56 legacy build/OS references, 72 empty catches and 30 unfinished markers; these are not individually proven defects. This pass supplements that scan; it does not assert every marker is reviewed or that the physical desktop is certified.

Confirmed inconsistencies fixed:
- Core compatibility UI validated a saved plan rather than actual preferences of its six supported feature adapters. Read-only effective configuration overlays current adapter preferences and includes host, review hold and discovered external tool advisory results.
- Core copy incorrectly said confirmed module switches cannot change Windows settings, despite the existing context-menu adapter. Copy now states the actual behavior. Explorer Studio, Rainmeter and marketplace labels reflect partial implementation, not absence of implementation; activation/full-acceptance flags unchanged.
- Stable updater stripped release-candidate suffixes and compared missing zero revisions as distinct. Stable release admission now requires canonical 3/4-part tags and compares four-component product identity; exact filename matching remains.
- CI consistency gate also compares preview IDs and adapter IDs against canonical registry, and checks runtime compatibility/update wiring. Experience smoke includes semantic regression assertions.

Scope: development 3750 only. No cancellation of previous CI, no physical QA or package certification claim. Four core completion requirements remain open. No change to OPSIS 3.0 or family repos.
