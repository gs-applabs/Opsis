# OPSIS SDK2 — headless package contract
Target: OPSIS 3.0.0.3600 development. SDK2 is a same-user child process with bounded IPC and Job Object lifecycle, not an OS capability sandbox. The existing provider ABI remains unchanged.

Create a local package directory containing one declared managed entrypoint ending in Plugin.dll, optionally private managed dependency DLLs, and opsis-sdk.json (maximum 4096 bytes). Example (replace the digest with the actual SHA-256, versions with actual assembly versions):

```json
{
  "schemaVersion": 2, "minApi": 2, "maxApi": 2,
  "execution": "isolated-worker", "surface": "headless",
  "id": "example.provider", "name": "Example provider",
  "version": "1.0.0", "entrypoint": "ExamplePlugin.dll",
  "minHostVersion": "3.0.0.3600",
  "dependencies": [{
    "file": "Example.Dependency.dll",
    "minAssemblyVersion": "1.0.0.0",
    "maxAssemblyVersion": "1.0.0.0",
    "sha256": "<64 hexadecimal characters>",
    "requires": []
  }]
}
```

Dependency entries are optional; at most 32 managed local DLLs, 100 MiB per file, 256 MiB total. Inclusive four-part assembly version ranges and exact simple assembly names are checked. Requires lists point to other declared file names, not plugin IDs. Cycles, missing edges, duplicates (case insensitive), links, reserved filenames and invalid hashes are rejected. The graph describes package-local metadata; it is not an exhaustive CLR dependency resolver, cross-plugin start order or allowlist of every loaded assembly. SDK1 declarations retain their previous exact assemblyVersion syntax.

Use Get-FileHash -Algorithm SHA256 and [Reflection.AssemblyName]::GetAssemblyName(path) to prepare the declaration. The existing package audit (OpsisPluginPackageAudit.InspectFolder) uses the same manifest and permissions validator as PluginHost, and reports only the declared worker entrypoint for SDK2. A successful audit still requires explicit package SHA-bound approval; package changes invalidate approval. The worker independently verifies the declaration and package hash before activation. Optional opsis-permissions.json declares network/audio/localFiles booleans; these are consent metadata, not OS-enforced restrictions. Do not copy secrets into manifests.

See the canonical roadmap for current CI status; this document specifies the contract, not release acceptance.

## Candidate resource ceiling (U48)
The existing Windows Job Object now requests a 1 GiB (1,073,741,824-byte) per-worker committed virtual memory limit, reads it back before launching the child, retains one active process and kill-on-close, and refuses launch on failed configuration/readback. This is a conservative candidate engineering default for headless plugins; provider workload compatibility and exact Windows CI remain to be verified. It is not a physical RAM limit, total suite budget, or filesystem/network/audio sandbox. The worker independently validates declared consent metadata before loading. See Microsoft Learn JOBOBJECT_BASIC_LIMIT_INFORMATION and JOBOBJECT_EXTENDED_LIMIT_INFORMATION.


## 3750 candidate: internal protocol and opt-in diagnostics

After job assignment and named-pipe client PID verification, the host sends hello byte 8 and internal protocol version 1. The worker verifies both and replies with version 1. Only then does the host send the existing activation command 1; old or incompatible host/worker pairs fail closed before plugin loading. This internal wire version does not change the public provider ABI or SDK2 manifest schema. Negotiation uses the existing bounded startup deadline and release path.

Set `OPSIS_SDK2_DIAGNOSTICS=1` before starting OPSIS to enable correlated lifecycle entries in the existing rotating `plugins.log`. Each start attempt receives a fresh ID; records contain lifecycle stage and optional exception type, not payloads, package paths, or exception messages. Diagnostics are off by default. Existing fault logging remains intact. Windows exact-candidate CI is required before certification.
