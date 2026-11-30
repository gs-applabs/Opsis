# SDK2 asynchronous lifecycle candidate

Based on frozen worker certification snapshot 08c25d40dfc57097815b760c43bf5f9ac4d72ddf. Existing PR 25 VM runs are not superseded.

Only headless SDK2 proxy startup and ordinary host stop are dispatched off the UI thread, using an existing lifecycle reservation and a maximum of four simultaneous starts. Legacy WinForms plugins retain UI-thread ownership. Stop requests during startup close admission to callbacks and cause cleanup after the bounded operation. UI notifications post to the captured synchronization context when available. Re-enable while stopping is refused; uninstall and replacement retain verified synchronous stop admission. The existing IPC command methods still have bounded synchronous waits; full async protocol/event bus and security sandbox are not complete.

Two independent Windows runners must exercise all five scenarios including a real delayed-start PluginHost test. The additional installer job is skipped for this follow-on PR to avoid duplicating the frozen candidate's installer check. No production merge until all gates pass.
