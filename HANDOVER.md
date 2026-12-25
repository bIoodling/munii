# munii tweaks

## Fortnite frame pacing

Preview 52 was published successfully. The Games panel now previews explicit Fortnite performance targets and lists changed values before applying them. Benchmark compares the percentage of intervals over the 60, 120 and 165 FPS budgets and counts stalls of at least 50 ms. The local read-only configuration test passed all three cap previews and native metric sampling. Run Smoke with --inspect-fortnite on a machine with an existing configuration to repeat it. External high-refresh output, actual Fortnite frame rates and stutter behavior remain unverified. The first local SDK invocation reported installing a development certificate.

The first native Windows desktop shell is in `src/Munii`. The original design images remain in `docs/design`. Follow the branding section in `MASTER_SPEC.md` whenever the images differ from the current requirement.

## What works in this milestone

- The dashboard reads a snapshot on launch and on Refresh. It uses Windows memory status, processor information, system drive capacity, process count and uptime. There is no background service or continuous monitoring.
- The sidebar opens About. Escape, Home and Back to dashboard return to the overview. Release metadata is read on entry to About. The dashboard never receives a version field.
- The theme preference lives in the current user's local application data under `munii/theme.txt`. If a write fails, the theme remains active for the session.

## Build and verification

Use the Windows desktop SDK targeted by `src/Munii/Munii.csproj`. Run `dotnet run --project src/Munii` to launch. Run `./build/ci.ps1` from the repository root in PowerShell on Windows to build, test and publish the framework-dependent application. The existing GitHub workflow uploads `out/app` and the logs and screenshots in `out/ci` as the munii-build artifact.

The Windows smoke test inspects the rendered visual tree, tooltips and explicit accessibility labels on navigation. It disables preference writes. Check the workflow for the result on each commit. Manual inspection with a screen reader, mixed DPI displays and physical hardware remains outstanding.

## Remaining work

The app currently has twenty implemented reversible settings (eighteen verified by writes on the hosted runner; two maximum CPU policies need a constrained alternative test), a native hardware overview, and a hosted-tested self-contained x64 installer. Presets, comprehensive hardware detection, controller remapping, Windows restore points and the full tweak catalog remain outstanding. Keep the design images as references and avoid exposing controls until their actions work.

## Transactional engine checkpoint

ChangeJournal records an original and desired value before a setting write, verifies writes, and can restore after an interrupted session. It serializes access with an exclusive file lock. An external value change is treated as a conflict and leaves recovery data intact. The engine currently supports one pending change per journal and is connected to all ten currently supported settings. Hosted tests exercise the journal with an isolated fake setting. Next implement supported Windows adapters and the confirmation and restore UI.

## Power plan checkpoint

The Power plans sidebar action enumerates existing Windows schemes, displays the active plan, applies a user-selected plan after confirmation and remembers the original until explicitly restored. No plan is created or assumed compatible. A journal conflict retains recovery data. This is one actual setting, and the alternative plans are values of that setting. Power changes may affect consumption and thermals. Native API references: [Power Scheme Management](https://learn.microsoft.com/en-us/windows/win32/power/managing-power-schemes) and [Power Policy Settings](https://learn.microsoft.com/en-us/windows/win32/power/power-policy-settings). CI checks enumeration and activation/restoration if the hosted machine has an alternate plan. Next expand reversible setting adapters and improve the dashboard and category UI.

## Hardware overview checkpoint

The dashboard refresh now samples CPU utilisation over 250 ms on its background task, displays the process-visible logical processor count and enumerates graphics adapters using EnumDisplayDevices. Display adapter enumeration can include virtual devices, so GPU memory, architecture and utilisation are still outstanding. No hardware benchmark or driver recommendations are implemented. Next expand hardware capability checks and build the category navigation around genuine settings.

## Keyboard and mouse checkpoint

Three distinct user settings use documented SystemParametersInfo operations: pointer speed, keyboard repeat rate and keyboard repeat delay. Each has its own durable journal and explicit change and restoration confirmation. Values are read directly from Windows. Tests change and restore each value on the hosted runner. These are desktop input preferences, and games using raw input may bypass pointer speed. See [SystemParametersInfo](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow). Controller polling, remapping, raw-input curves and other settings remain outstanding.

## Installer checkpoint

The build publishes a self-contained Windows x64 directory and compiles a per-user installer with Inno Setup. Installation and uninstall are tested in a temporary runner directory, including launching the installed application. Theme and recovery records are preserved in the separate local application data directory to avoid losing originals. The installer is unsigned and physical Windows 11 and Windows 10 client testing remain outstanding. No release tag is created until release requirements are satisfied. Next expand the setting catalog, improve the main UI, and implement controller and display management.

## Controller monitor checkpoint

The Controller sidebar action displays native XInput button, stick and trigger values for up to four slots. A radial deadzone slider changes only the preview. Polling stops on close. The hosted test exercises enumeration and endpoint math, and physical controller verification remains outstanding. Device-wide mappings and virtual controller output are not implemented. See [XInput documentation](https://learn.microsoft.com/en-us/windows/win32/xinput/getting-started-with-xinput).

## Desktop effects checkpoint

Six independently reversible native desktop preferences cover menu and combo box animation, list box scrolling, menu selection fade, tooltip animation and cursor shadow. They change Windows presentation behavior and have no demonstrated game FPS benefit. They are excluded from automatic performance presets until evidence and compatibility rules exist. Next improve catalog metadata and grouping and add display information.

## Recovery center checkpoint

The catalog identifies all supported settings, categories, journal directories, documentation and benefit limitations. The Recovery window reads actual values and saved originals, detects external changes, and supports individual and multi-setting restoration. It retains records for conflicts and confirms the journal still matches the preview while holding its exclusive lock. Tests use isolated fixtures for multi-setting recovery; native write/restore tests cover the underlying adapters. Backup import/export, session history, system restore points and emergency recovery remain outstanding.

## Display detection checkpoint

The Display panel uses native display-device and graphics-mode enumeration and draws the detected desktop arrangement at relative pixel scale. Users can select a reported graphics mode and perform the documented CDS_TEST compatibility query without changing the display. Mode changes, timed rollback, physical monitor dimensions, scaling, HDR and vendor controls are outstanding. CI checks the native structure size and queries devices; actual multi-monitor hardware validation remains outstanding. Next implement timed mode changes and a durable recovery path.

## CPU and power policy checkpoint

Ten distinct documented policies expose separate AC and DC values on a selected installed power plan. They cover minimum/maximum processor state, energy preference, minimum/maximum unparked cores, boost policy, display and sleep timeout, disk idle timeout and PCIe link power saving. Supported ranges and paired min/max constraints are checked, Windows failures are surfaced, and recovery records include the plan and source. AC and DC values are different configuration scopes of a single policy, not counted as extra tweaks. Hosted tests duplicate a plan, write and restore both available scopes, then remove the inactive duplicate. Physical CPU efficiency/boost and OEM support or performance gains remain unverified. Next add hardware capability discovery, broader validated policies and preset planning.

## Hardware inventory checkpoint

The Hardware page collects documented WMI properties, Windows power status and network interface information on demand in a background task. Includes CPU sockets, reported cores/thread counts and caches, RAM module capacity/type/reported speed, board and computer model, GPU names, disk capacities, adapter link status, battery status, audio and USB/input device names. Serial numbers, IP addresses and version information are omitted from the panel. No driver or firmware version data is displayed outside About. Provider errors are explicit. GPU VRAM, precise storage bus, CPU hybrid/cache topology, thermal monitoring and physical compatibility testing remain outstanding. Microsoft System.Management provides WMI access. Next add native topology and accurate adapter-memory data, then use verified capabilities in presets.

## Preset planning checkpoint

The Power presets dialog previews and activates installed balanced, saver and high-performance plans. High performance requires known AC power; missing standard plans are excluded. Switching between munii-applied plans preserves the original before the first change. The journal persists the previous applied value during replacement to support interruption recovery, and failed replacements roll back to the prior applied value. Tests simulate source compatibility and replacement failures. This is a power-only preset scope; full global/category/per-game profiles, locks and import/export remain outstanding.

## Timed display mode checkpoint

A driver-reported mode can be temporarily applied through a separate short-lived munii process. That process validates the exact monitor interface identity, checks the live mode matches the saved Windows mode, runs CDS_TEST, holds the restoration journal lock, and automatically restores the temporary mode after 20 seconds unless the user confirms. Confirmation persists and reads back the new mode; Recovery can restore the original against the same identified monitor. Shared display sources or monitors without an identity cannot use mode changes. Failed/conflicting operations retain recovery data. The hosted branch passed both transaction simulations and the independent native timeout rollback on an eligible virtual monitor. Physical alternate-mode changes, multi-monitor arrangement writes and independent guard crash scenarios need further hardware validation. Next expand the native display support and test the worker on an available virtual or physical monitor.

## Display brightness and native confirmation checkpoint

Active WMI brightness-capable monitors expose actual provider-supported levels. Brightness uses the same independent timed confirmation worker and the Recovery journal; new values below 10% are excluded to preserve readability. Adaptive policy, hardware and drivers may override brightness later, and this implementation does not claim persistence across reboot where the WMI provider does not guarantee it. External DDC/CI, contrast and color management remain outstanding. Hosted CI passed explicit virtual-monitor mode confirmation, registry verification and restoration. Physical brightness hardware remains unverified.

## Native processor and graphics topology checkpoint

GetLogicalProcessorInformationEx reports core/thread affinities, efficiency classes, caches, package/die/module counts when available. Higher efficiency-class values indicate higher reported performance tradeoffs; the code does not invent vendor-specific P/E or CCD labels. The processor instruction list uses .NET hardware-intrinsic capability flags. DXGI adapter enumeration includes dedicated video memory and shared memory limits as full-width values, with software renderer labels. It does not infer integrated/discrete GPU type solely from memory size. Tests exercise a simulated heterogeneous topology, malformed data, and actual Windows query APIs. Next add Windows performance counters for GPU/VRAM use and measurable diagnostic benchmarking.

## Windows policy and batch checkpoint

Added fifteen documented user-policy definitions for Explorer, taskbar, privacy and notifications. Only supported client editions and builds with an exact matching installed simple DWORD ADMX mapping permit new changes; settings with additional parameters or unavailable templates are excluded. The UI supports search, category filtering, staged choices and a themed risk/preview confirmation. A batch preflights all selected values and restores earlier completed changes if a later operation fails, retaining any failed restoration records. The registry adapter preserves absent versus zero and existing DWORD values, refuses unexpected value types and may leave empty registry containers. Tests use isolated real HKCU fixture values, validate installed templates where available, and exercise rollback. Effective shell behavior is not yet validated on physical supported client editions; sign-out/restart or policy refresh may be required. No unrelated security or update policies are changed. Next broaden native adapters and add the required full catalog metadata and backup/history workflows.

## Specification documentation checkpoint

The repository now contains the requested research, architecture, roadmap, progress, tweak inventory, compatibility, testing, limitations, design, changelog and security documents. They distinguish hosted native writes, isolated fixtures, candidate policies and unverified hardware effects. PR #17 matched 13 of 15 installed registry policy templates; the Start tracking and taskbar thumbnails candidates did not qualify on the hosted installation and remain guarded. The full target remains 685 distinct, meaningful and verified tweaks. Next implement measured GPU/VRAM and system diagnostics, close the policy/CPU pair verification gaps, add process/startup controls and continue the remaining feature modules.

## Portable distribution checkpoint

The build now includes the project license and third-party notice file in the payload, compiles setup, creates an x64 portable ZIP, launches the extracted ZIP in CI, and generates SHA256SUMS.txt for both distributables. The Actions artifact contains out/release and out/ci rather than a second copy of the unpacked app. User data remains in local application data in both install modes. ARM64, complete runtime notice auditing, signing and formal release remain unfinished.

## Process controls checkpoint

The Processes panel samples CPU utilization and working/private memory for accessible running processes. It exposes four lifetime-scoped controls: priority class (idle/below normal/normal/above normal), single-processor-group affinity, dynamic priority boost and memory priority. Native setters validate current-user ownership, reject critical/protected processes and verify the process creation time against the same native handle, preventing PID reuse. Recovery entries are keyed to the exact PID and creation time; changes end with the process and do not create launch rules. CI starts a disposable child process, applies and restores supported values, and checks stale identity rejection. Startup/service/task management, durable per-executable rules, expired record archival, publisher verification and EcoQoS are still outstanding.

## Measured benchmarks checkpoint

Windows PDH counters now provide actual CPU, memory, GPU-engine, GPU-adapter-memory and disk transfer-latency samples when providers expose valid instances. GPU utilization is the busiest engine after summing matching process-engine instances, and unknown cases remain unavailable. Dashboard adds GPU/VRAM measurements and live journal-derived applied count. Benchmark captures before/after 10, 30 or 60-second system samples, plots CPU history and exports raw JSON. PresentMon CSV analysis keeps application, presented and displayed intervals separate by application/PID/swap chain, computes average FPS and explicitly defined 1%/0.1% lows, frame-time percentiles and standard deviation, and exports raw streams plus statistics. The application does not launch PresentMon capture yet; users import an existing capture. CI tests synthetic math and CSV streams and native CPU/memory counters; GPU counters may be unavailable on hosted graphics. Network latency, boot timing, thermals, game workload automation, live chart dashboards and physical performance comparisons remain outstanding.

## Network diagnostics checkpoint

The Network page reads actual link speed, configured DNS and gateway addresses, IPv4/IPv6 MTU, sampled interface throughput and native Wi-Fi connection quality where permitted. Explicit user tests capture 12 ICMP RTT samples, loss and consecutive-reply jitter, compare the same resolved target before/while the user generates network load, probe IPv4 DF packet bounds without interpreting timeouts as packet-too-big, and send direct DNS queries to user-selected resolver IPs with transaction/question validation and TCP fallback. Reports preserve raw measurements. Hosted tests use loopback and a controlled local DNS responder only. The application does not yet change DNS or adapter offload/power settings, automate saturating load, or implement network reset. Next add narrowly scoped elevation for supported configuration and recovery.

## Privileged IPv4 DNS checkpoint

The app has a separate manifest-elevated munii-admin executable. Its sole supported operation validates an interface GUID, canonical IPv4 address list or automatic mode, and the expected current source/list. The normal process captures durable originals and the helper rechecks live state before using the native DNS interface API. No arbitrary file writes, shells, remote scripts, services or broad privileged UI are exposed. The Network dialog shows and confirms the exact before/after state; Recovery restores the original source/list for the same adapter. Profile-controlled DNS configurations, unsupported interfaces and invalid IPs are rejected. Hosted tests validate arguments, query native settings, reject an unsupported helper operation and attempt an inactive no-gateway adapter round-trip. Physical client UAC behavior, managed network behavior, IPv6 DNS, DNS encryption and adapter advanced properties remain outstanding.

## Accelerated implementation batch (in progress)

This branch expands the application horizontally across the master specification. Changes are delivered via the remote GitHub repository; all compilation and execution occur in hosted Windows CI. The default PR/main workflow runs established smoke checks; packaging and hardware-dependent integration are grouped for release. New expanded native power/input write coverage is opt-in via the smoke executable's `--extended-native` argument. The new features below are implementation work pending the consolidated hosted build and physical-device validation.

- Dashboard: reference-inspired category grid, compact system hero, preset shortcuts and opt-in refresh while the shell is open. Release/build labels remain dedicated to About.
- Power/system: extended installed-alias power policy candidates with native metadata validation of values, additional documented SPI desktop/input controls, and extra installed-ADMX policies constrained to simple user DWORD mappings. Compatibility varies by plan, driver, edition, installed template and hardware. Candidate counts are not a claim of measured performance.
- Memory: pressure/commit/paging/working-set diagnostics and five conditional memory agent policies with allowlisted elevated application and verified restoration.
- Network: driver-reported numeric settings for documented offload, coalescing, wake, interrupt, flow-control, jumbo frame and power properties. The helper checks exact current state and installed supported choices. It writes without immediately restarting the adapter; effect can require a restart.
- Storage: per-volume free space and usage, physical-disk health and reliability counter queries, and user-selected old top-level temporary file quarantine with SHA-256 verification, same-volume moves and recovery. Quarantine retains disk usage; permanent deletion and broader cache cleaning remain unavailable.
- Startup/services: current-user Run entry disabling and exact string-kind restoration, current-user scheduled task enable/disable outside the Windows task tree, optional service startup mode changes through a fixed allowlist, inventory and access to Windows tools. No automatic task execution or service stopping.
- Gaming: 13 game discovery profiles, Steam/Epic/Riot/Roblox/Minecraft/uninstall metadata, guarded Fortnite and Minecraft configuration controls with exact byte restoration, local per-game configuration and profile preferences; other game-specific writes and launch integration remain incomplete.
- Graphics/audio/display: live endpoint and session volume/mute, NVIDIA DRS profile controls where available, driver-reported display modes and rotation, independent rollback for eligible scaling and DDC brightness/contrast, EDID dimensions and CCD path diagnostics. Direct AMD/Intel profiles and hardware validation remain incomplete.
- Controller: editable curves/deadzones/sensitivities/inversion, trigger processing, preview mappings, saved profiles/import/export, foreground raw-HID discovery, 3D procedural controller family illustrations and live highlighting, XInput battery/vibration and drift/range diagnostics. Optional foreground-limited desktop controller-to-keyboard runtime is packaged separately and requires explicit opt-in. Retail-accurate model assets, native onboard configuration, gamepad virtual output, adaptive triggers, gyro, paddles, and physical validation remain outstanding.
- Presets: custom scoped profile capture, validated local import/export, preview, category/tweak selection, first-application batch and recovery.
- Recovery: new setting families register saved records centrally; user can export recovery records and explicitly request and verify a Windows restore point where protection and frequency policy permit.

### Unfinished after this implementation batch

The full 685 genuinely distinct, verified tweak target and uniform metadata/benchmark evidence remain outstanding. Finish device-specific driver support across GPU vendors, advanced display color/HDR/VRR and custom resolutions, monitor arrangement/cursor geometry, complete controller mapping and real models, additional per-game adapters, persistent process rules, IPv6 DNS/encryption/routing, dynamic hardware presets and locks, diagnostic reports, restore-archive import and full history, installer signing/ARM64 and all physical/compatibility/benchmark/resource/accessibility validation. All unsupported mechanisms must remain capability-gated; do not infer improvements from changing a registry or provider value alone.

## Preview integration

Added global preset intents with scoped replacement, process profile capture and manual application, CPU and thermal recommendations, configurable manual page file sizes, raw mouse diagnostics, native desktop preferences and restricted recovery archive import. The import accepts matching live values for input, supported installed policies and power settings only. Automated process reapplication and multi-display layout editing are unfinished. The first combined build found a nullable intent in the sidebar route, corrected to Balanced. Physical hardware coverage and the complete catalog remain outstanding.

## Preview build checkpoint

PR #23 merged at 46284ae after [Windows build and smoke checks](https://github.com/bIoodling/munii/actions/runs/51476927567) passed, including dashboard and About navigation in both themes, recovery import checks and compilation of the app, administrator helper and controller runtime. Release packaging must additionally pass the native integration, installation and portable launch checks. The expanded device-specific write matrix is deferred.
