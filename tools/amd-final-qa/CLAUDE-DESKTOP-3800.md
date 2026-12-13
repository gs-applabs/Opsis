# Claude Desktop — OPSIS 3800 physical QA

1. Use successful exact-commit CI artifact `opsis-3800-physical-qa-development`; extract to a fresh local fixed disk directory. Verify the trusted CI run and source SHA independently. Do not run installer or replace the everyday OPSIS.
2. From physical-qa run `powershell -NoProfile -File Verify-3800Payload.ps1`. Stop on any mismatch. The report is unsigned CI evidence, not Authenticode certification.
3. Run START-AMD-QA.bat without elevation. Inventory, isolated selftest, sample and record are separate modes. Physical cases use synthetic data only. Return each report ZIP after review. Do not run destructive VM cases on the host. No private captures or account data.
4. Review every row in module-3800-matrix.json against its corresponding gate and record specific observations, exact commit and actual binary SHA. A gate may cover multiple modules; never infer a pass for all modules from one observation. Missing capability, hardware or consent = NOT_TESTED. Include actual measured performance, failures, safe restoration and unavailable counters.
5. Windhawk remains HOLD until the separate Claude implementation is published, reviewed and tested. If the code changes, obtain a fresh exact build and repeat affected gates. Keep 3.0 unchanged.
