# Explorer Studio — clipboard cut/paste R4.1

18/12/2026 — develop/3.6.0.3800.

- Reuses the existing local file browser, clipboard batch planner, same-volume transfer and no-overwrite publication. Ctrl+X/C/V are local to the file list (no global hooks). Native FileDrop and Preferred DropEffect are written together. Paste reads both from one clipboard object, never treats an ambiguous effect as a move, and requires explicit confirmation for every paste.
- Move preflight validates all 1–32 sources, collisions, overlap and same drive root before beginning. Folder inventories reject linked content and are rechecked before each move. Retain prior successful moves on partial failure; no automatic deletion rollback. Cross-volume cut/paste is deliberately left to native Explorer; existing explicit single-item native move is unchanged.
- Clipboard is not automatically cleared or rewritten after paste, even for partial success. Repeated cut-paste requires a fresh valid source. No claim of atomic multi-file move or complete native OLE drag/drop parity.
- 15 deterministic clipboard policy checks; actual native clipboard interoperability, UI and real filesystem/NTFS operations still require exact Windows acceptance. No installer/release authorization.
