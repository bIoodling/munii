# Progress against specification

Updated for the privileged IPv4 DNS checkpoint. See [HANDOVER.md](HANDOVER.md) for checkpoint details and [TEST_RESULTS.md](TEST_RESULTS.md) for hosted evidence.

| Specification section | Status |
| --- | --- |
| 1 Research | Initial competitor/API survey documented; individual mechanisms and reproducible performance evidence still incomplete |
| 2 UI/design | Partial: WPF two-theme shell; main layout, full grid system, custom dialogs and accessibility need work |
| 3 Hardware | Partial: native CPU and DXGI, WMI, display enumeration, power/network; more capabilities and physical devices remain |
| 4 Engine | Partial: native setting abstraction, journals, batch rollback, 42 distinct candidates; target and metadata incomplete |
| 5 Presets | Partial: installed power plan presets and durable switching |
| 6 Dashboard | Partial: CPU/memory/storage/process/uptime/graphics snapshot, GPU/VRAM counters, recovery summary |
| 7 Display | Partial: native layout read, tested modes, timed rollback/persistence, WMI brightness; arrangement writes, advanced colors, HDR/VRR remain |
| 8 CPU | Partial: processor power state, parking, boost, EPP and topology |
| 9 GPU | Partial: adapter inventory and memory capacity, measured utilization where counter instances exist; vendor profiles remain |
| 10 Memory | Partial: installed RAM and pressure signal; diagnostics and configuration remain |
| 11 Power | Partial: plan selection and ten distinct AC/DC policy settings; more settings and OEM support remain |
| 12 Input | Partial: pointer speed and keyboard repeat; raw input/device-specific configuration remains |
| 13 Controller | Partial: XInput monitoring and deadzone preview; mapping output, exact model and profiles remain |
| 14 Gaming | Outstanding |
| 15 Network | Partial: adapter details, Wi-Fi quality, throughput, RTT/loss/jitter, manual loaded comparison, IPv4 MTU and direct DNS benchmarks; IPv4 DNS configuration added; IPv6, encryption, adapter advanced properties and reset remain |
| 16 Windows | Partial: desktop effects and 15 documented ADMX candidates (13 matched hosted templates) |
| 17 Storage | Partial: capacity and disk timeout; health and cleanup remain |
| 18 Processes/services | Partial: live accessible process sampling and four selected-process controls; persistent rules, startup and services remain |
| 19 Audio | Partial: WMI device names; endpoint controls and diagnostics remain |
| 20 Advanced/kernel | Partial: native topology; diagnostics, justified settings remain |
| 21 Backup/restoration | Partial: individual, selected/all restoration, persistent records, failure and interrupted trial handling |
| 22 Persistence | Partial: data independent of installer; uninstall options, profiles and broader recovery remain |
| 23 Background | Implemented for current persistent features; optional remapping/cursor components not implemented |
| 24 Benchmarks | Partial: repeatable system sampling and local PresentMon CSV analysis; automated frame capture, network/DPC/power/thermal measurements and real workload validation remain |
| 25 Intelligence | Partial: detection, basic conflict handling; full search, diagnostics, reports and recommendations remain |
| 26 Resource targets | Unmeasured beyond hosted smoke; measure before claiming |
| 27 Security/privacy | Partial: user-scope only, allowlisted adapters, no telemetry; narrow DNS-only privileged helper added; broader helper actions and security testing remain |
| 28 Distribution | Partial: hosted x64 self-contained installer; release, ARM64, checksum and license/notice work remains |
| 29 Testing | Partial: hosted native and simulated checks; representative physical configurations and full UI/restart coverage outstanding |
| 30 Execution | Ongoing tested PRs and durable handoff; full product incomplete |
