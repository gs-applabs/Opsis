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
