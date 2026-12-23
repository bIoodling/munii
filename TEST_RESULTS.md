# Test results

The latest development checkpoint PR #17 passed [hosted Windows CI](https://github.com/bIoodling/munii/actions/runs/51375352867). This includes compile, native/API and isolated fixture tests, virtual display integration and installer smoke test. See the run artifact for screenshots/logs.

| Check | Result | Scope |
| --- | --- | --- |
| Dark/light dashboard and About | Passed | WPF visual and explicit accessibility label checks; version only in About |
| Durable journal and rollback | Passed | Simulated write, failure, stale and external state |
| Multi-setting restoration | Passed | Simulated multiple adapters and conflicts |
| Preset selection/replacement | Passed | Simulated hardware and rollback |
| Native active plan | Passed | Alternate hosted plan and restoration |
| CPU/power policy | Partial | 16 AC/DC scopes passed across eight distinct policies; four max-state/max-parking scopes skipped because no alternate compatible value was chosen |
| Input and desktop effects | Passed | Nine native Windows preference round trips |
| Hardware inventory and topology | Passed | Actual hosted WMI/native APIs plus synthetic hybrid topology parsing |
| Graphics adapter enumeration | Passed | Native DXGI hosted virtual adapters |
| Display mode | Passed | Hosted virtual mode timeout and independent guard, confirmation, registry persistence, original mode restoration |
| Brightness | Query passed | Available-provider discovery; no physical brightness write verified |
| XInput | Query/math passed | Native enumeration and normalization; no physical controller input verified |
| Registry policy | Partial | 13 of 15 installed template matches; isolated HKCU DWORD/missing/type tests passed |
| Staged batch | Passed | Preflight, duplicate and failure rollback fixtures |
| Installer | Passed | Self-contained x64 setup, launch and uninstall on hosted Windows |
| Portable archive and checksums | Passed in [PR #18](https://github.com/bIoodling/munii/actions/runs/51376915199) | Hosted launch check and generated SHA-256 hashes in packaging workflow |

[PR #19](https://github.com/bIoodling/munii/actions/runs/51378252959) passed all four isolated native process controls, restoration and stale lifetime identity tests. [PR #20](https://github.com/bIoodling/munii/actions/runs/51380110614) passed frame statistics, GPU counter aggregation and live PDH CPU/memory sampling with GPU counter instances available. Network checkpoint adds native loopback RTT/DF and controlled local DNS query coverage.

No game performance benchmark, physical GPU/CPU/controller validation, mixed-DPI screen-reader testing or supported client release matrix is complete.

[PR #21](https://github.com/bIoodling/munii/actions/runs/51381831360) passed native loopback ICMP/DF, validated local DNS packet handling and adapter enumeration. The privileged DNS checkpoint adds native source/list reads, helper argument rejection and an inactive adapter write/restore integration attempt.
