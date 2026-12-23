# PROJECT: munii tweaks

## Primary objective

Build a complete, production-ready Windows desktop application called **munii tweaks**, designed to become one of the most comprehensive, intelligent and effective Windows optimisation utilities available.

GitHub owner: `bIoodling` — the character after the lowercase b is a capital I, not an L.

Repository name: `munii-tweaks`

The application must be freely downloadable through GitHub Releases as a standalone installer.

You are acting as a senior Windows systems engineer, software architect, UI/UX designer, performance optimisation specialist, hardware engineer and QA engineer.

Do not simply create a prototype, demonstration, website or non-functional interface. Build a real, functional Windows desktop application.

Make independent engineering decisions where appropriate. Do not repeatedly ask me to approve minor design or implementation choices.

## 1. Research phase

Before implementing the application, conduct extensive research into existing free, paid, open-source and lesser-known Windows optimisation utilities.

Research projects and products including, but not limited to:

- Aphrodite Tweaks
- Crimson Tweaks
- Zenn Tweaks
- Hone
- ExitLag
- GearUP Booster
- Razer Cortex
- AtlasOS
- ReviOS
- Chris Titus Tech WinUtil
- Winaero Tweaker
- Wintoys
- Process Lasso
- Quick CPU
- ParkControl
- ISLC
- MSI Afterburner
- NVIDIA Profile Inspector
- NVIDIA App
- AMD Adrenalin
- Intel Graphics Software
- Custom Resolution Utility
- DisplayFusion
- Little Big Mouse
- Lossless Scaling
- Special K
- Raw Accel
- HidHide
- DS4Windows
- DualSenseX
- reWASD
- Steam Input
- Xbox Accessories
- TCP Optimizer
- O&O ShutUp10++
- Autoruns
- Microsoft Sysinternals
- NTLite
- Optimizer
- Win11Debloat
- LatencyMon
- CapFrameX
- PresentMon

Find additional projects independently. Investigate GitHub repositories, technical documentation, Windows APIs, hardware documentation, community discussions and reproducible benchmarks.

Create a research document identifying:

- Features offered by each competitor.
- How those features work.
- Whether they provide measurable improvements.
- Supported hardware and Windows versions.
- Potential risks and compatibility issues.
- Whether a persistent native implementation is possible.
- Licensing restrictions.
- Features that can be improved or combined.
- Unsupported claims and placebo tweaks that should be excluded.

Do not copy proprietary code or reverse-engineer protected paid functionality unlawfully.

## 2. Design philosophy

The interface must be exceptionally minimalistic, premium, modern and responsive.

Use the attached reference image as inspiration, but simplify it substantially.

Only two themes:

- Pure black.
- Pure white.

Both themes must persist across restarts and reinstallations.

Design requirements:

- Monochrome interface.
- No RGB accents.
- No unnecessary gradients.
- No excessive glow effects.
- No advertisements.
- No subscriptions.
- No unnecessary illustrations.
- Thin, consistent borders.
- Carefully balanced spacing.
- Compact typography.
- Custom window controls.
- Minimalistic navigation.
- Collapsible sidebar.
- Smooth scrolling.
- Smooth toggle animations.
- Subtle page transitions.
- Responsive resizing.
- High-DPI support.
- Consistent custom dialogs.
- Consistent custom notifications.
- Search across all settings.
- Keyboard navigation.
- Reduced-motion accessibility option.

Every element should look intentional and professionally designed.

Avoid a generic Electron dashboard appearance.

Evaluate native Windows technologies such as WinUI 3, WPF with a custom rendering system, and other lightweight native approaches. Select the most appropriate architecture based on performance, reliability and maintainability.

The interface must never freeze while detecting hardware, applying tweaks, scanning games or performing background operations.

## 3. Intelligent hardware detection

Create a comprehensive hardware and software detection engine.

Detect:

- CPU manufacturer, model, architecture and generation.
- Physical and logical cores.
- P-cores and E-cores.
- AMD CCD and X3D topology.
- CPU cache configuration.
- Supported instruction sets.
- CPU temperatures and frequencies where available.
- Integrated and dedicated GPUs.
- Multiple GPUs.
- GPU architecture and driver version.
- VRAM capacity.
- RAM capacity, speed and configuration.
- Motherboard manufacturer and model.
- BIOS version.
- Storage devices and controllers.
- NVMe, SATA, SSD and HDD configurations.
- Network adapters.
- Wi-Fi capabilities.
- Ethernet capabilities.
- Connected monitors and EDID information.
- Monitor resolutions and refresh rates.
- HDR and VRR support.
- Connected keyboards, mice and controllers.
- USB controllers.
- Audio devices.
- Laptop battery and AC power status.
- Hybrid graphics configurations.
- Windows edition, version and build.
- Installed drivers.
- Installed games.
- Virtualisation and security capabilities.
- OEM-specific power and thermal restrictions.

Never assume every computer benefits from the same configuration.

A Ryzen 9 7900X3D with an RTX 4060 and 32 GB DDR5 must receive different recommendations from an older AMD laptop with integrated graphics.

Support Intel, AMD, NVIDIA, Qualcomm and other supported Windows hardware where technically possible.

Unknown hardware must use conservative compatibility rules rather than guessed optimisations.

## 4. Intelligent optimisation engine

Target at least 685 genuinely distinct, researched and functional tweaks.

Expand beyond 685 wherever meaningful functionality exists.

Do not inflate the number using duplicate settings, individual slider values, fake optimisations or unsupported registry entries.

Each tweak must contain:

- Unique identifier.
- Name.
- Category.
- Short explanation.
- Technical explanation.
- Expected benefit.
- Supported hardware.
- Supported Windows builds.
- Required privileges.
- Dependencies.
- Conflicting settings.
- Original value.
- Current system value.
- Recommended value.
- Apply method.
- Verification method.
- Restore method.
- Risk classification.
- Restart requirements.
- Persistence information.
- Research references.
- Benchmark evidence where available.

Risk classifications:

- Safe.
- Advanced.
- Extreme.
- Experimental.

Extreme and experimental options must never be silently applied.

Implement a data-driven tweak engine so new verified tweaks can be added without redesigning the application.

## 5. Preset system

Global presets:

- Default Windows.
- Battery Saver.
- Ultra Battery Saver.
- Balanced.
- Performance.
- Ultra Performance.
- Competitive Gaming.
- Minimum Latency.
- Quality.
- Ultra Quality.
- Low-End PC.
- Workstation.
- Streaming.
- Custom.

Every major category must also have independent presets.

Presets must be generated using hardware compatibility rules rather than identical hardcoded settings.

When switching a preset, only replace settings within its declared scope.

For example, selecting the global Performance preset must not overwrite a manually configured controller aiming curve or keyboard and mouse configuration.

Implement:

- Category locking.
- Individual tweak locking.
- Custom presets.
- Preset duplication.
- Preset import and export.
- Preset comparison.
- Per-game presets.
- Hardware-specific recommendations.
- Preview of every pending change.
- Conflict detection.
- Automatic compatibility filtering.

Switching presets must correctly restore or replace settings from the previous preset rather than accumulating conflicting configurations.

## 6. Dashboard

Create a compact dashboard containing:

- Hardware overview.
- Current optimisation profile.
- Applied tweak count.
- Available compatible tweak count.
- Pending changes.
- System health.
- CPU utilisation.
- GPU utilisation.
- RAM utilisation.
- VRAM utilisation.
- Process count.
- System uptime.
- Boot performance.
- Storage information.
- Driver information.
- Restart status.
- Recommended optimisations.

Provide optional real-time monitoring while the application is open.

Do not require continuous monitoring after the application closes.

## 7. Display panel

Build an advanced display management suite.

Include:

- Monitor detection.
- Monitor identification.
- Monitor arrangement.
- Primary monitor selection.
- Resolution management.
- Refresh rate management.
- Custom resolutions.
- Aspect ratio presets.
- GPU scaling.
- Display scaling.
- Integer scaling.
- Fullscreen scaling.
- Stretched resolutions.
- Resolution testing.
- Multi-monitor configuration.
- Orientation.
- HDR configuration.
- VRR configuration.
- G-SYNC and FreeSync settings where supported.
- Colour depth.
- Pixel format.
- RGB range.
- Colour profiles.
- Gamma.
- Brightness.
- Contrast.
- Saturation.
- Hue.
- Individual RGB channels.
- Colour temperature.
- Digital vibrance.
- Black level.
- Night light.
- Per-monitor colour presets.

Provide stretched resolution presets including:

- 1920×1080.
- 1728×1080.
- 1680×1050.
- 1600×1080.
- 1440×1080.
- 1350×1080.
- 1280×960.
- 1280×1024.
- 1024×768.

Allow users to create their own resolutions.

Implement persistent system-level stretched resolution configurations using supported Windows and GPU driver functionality.

For Valorant and other competitive games, use supported display configuration methods without bypassing anti-cheat protections or modifying protected game memory.

Support unusually high saturation values, potentially up to 1000%, when technically achievable. Clearly distinguish actual driver-supported ranges from software colour transformations.

Investigate whether colour settings can persist on the Windows login screen. Implement only supported methods and disclose hardware or Windows limitations.

Create a visual monitor arrangement editor with accurate physical monitor dimensions, resolution scaling and cursor transition mapping.

The objective is to make the cursor transition naturally between monitors with different sizes, resolutions and scaling percentages.

If continuous cursor correction requires a running component, disclose this and make it optional.

Every risky display change must include an automatic timed rollback if the user cannot confirm that the display is working.

## 8. CPU panel

Research and implement verified CPU optimisations covering:

- CPU scheduling.
- Processor power management.
- Core parking.
- Minimum and maximum processor states.
- CPU boost policies.
- Energy performance preference.
- Thread scheduling.
- Hybrid CPU scheduling.
- AMD X3D scheduling.
- CCD awareness.
- Game-specific CPU affinity.
- Process priorities.
- Idle policies.
- Background workload management.
- CPU frequency behaviour.
- Power throttling.
- Foreground responsiveness.
- Supported vendor-specific performance settings.

Never blindly disable SMT, CPU security mitigations, thermal protection or essential scheduling mechanisms.

Avoid undocumented scheduler tweaks unless independently validated and clearly classified.

## 9. GPU panel

Support NVIDIA, AMD and Intel GPU configurations.

Include:

- GPU-specific presets.
- Global driver profiles.
- Per-game driver profiles.
- Texture filtering.
- Texture quality.
- Anisotropic filtering.
- Anti-aliasing.
- Shader cache.
- Shader cache size.
- Power management.
- Frame rate limits.
- V-Sync.
- Low-latency features.
- NVIDIA Reflex configuration where supported.
- AMD Anti-Lag configuration where supported.
- GPU scheduling.
- Scaling.
- Display output configuration.
- Hybrid GPU selection.
- Dedicated GPU preference.
- GPU memory reporting.
- Supported upscaling configurations.
- Driver version recommendations.

Create multiple graphics profiles ranging from Ultra Quality to Ultra Performance.

Include a carefully designed low-end graphics mode that reduces unnecessary visual effects without destroying map visibility or essential game geometry.

Never use unsupported game modifications that provide unfair competitive visibility advantages.

## 10. RAM and memory panel

Include researched memory management options covering:

- Memory compression.
- Paging file configuration.
- Standby memory diagnostics.
- Working set diagnostics.
- Memory pressure monitoring.
- Application memory usage.
- Background application management.
- Startup application management.
- Browser background processes.
- Virtual memory.
- Cache management.
- Game-specific memory diagnostics.
- Memory leak detection assistance.

Optimise for actual memory pressure and responsiveness rather than artificially low idle RAM numbers.

Do not continuously clear useful cached memory merely to make RAM usage appear lower.

## 11. Power and thermal panel

Include:

- Windows power plan management.
- Custom power plans.
- AC and battery-specific configurations.
- CPU power policies.
- GPU power preferences.
- USB power management.
- PCIe power management.
- Storage power management.
- Sleep configuration.
- Hibernation.
- Modern Standby diagnostics.
- Laptop battery optimisation.
- Battery health reporting.
- Thermal monitoring.
- Supported OEM power profiles.

Automatically differentiate desktops, laptops and handheld gaming PCs.

Never override hardware thermal limits or battery safety protections.

## 12. Keyboard and mouse panel

Include:

- Mouse sensitivity.
- Pointer speed.
- Mouse acceleration.
- Enhanced pointer precision.
- Supported polling rate detection.
- Polling rate stability testing.
- Raw input diagnostics.
- Mouse movement visualisation.
- Custom acceleration curves.
- DPI information where available.
- Sensitivity conversion.
- cm/360 calculator.
- Keyboard repeat delay.
- Keyboard repeat rate.
- Accessibility shortcut configuration.
- Key remapping.
- USB input power settings.
- Device-specific profiles.
- Input latency measurement tools.

Support custom acceleration curve presets such as linear, natural, precision and competitive.

Distinguish hardware-configurable settings from software-based transformations.

Do not claim that arbitrary registry values can change a peripheral's physical polling rate.

## 13. Controller panel

This is one of the most important features of munii.

Support:

- Xbox One controllers.
- Xbox Series controllers.
- Xbox Elite Series 1.
- Xbox Elite Series 2.
- DualShock 4.
- DualSense.
- DualSense Edge.
- Nintendo Switch Pro controllers.
- Supported third-party controllers.
- Generic XInput controllers.
- Generic HID controllers.

Automatically detect the exact controller model where possible.

Create an interactive, accurately modelled 3D representation of the connected controller.

The user must be able to:

- Rotate the controller smoothly.
- Zoom in and out.
- Select individual buttons.
- See physical button presses reflected in real time.
- View joystick movement.
- View trigger movement.
- Configure supported controls directly from the model.
- Inspect supported rear paddles.
- View battery and connection information.

Include advanced configuration for:

- Button remapping.
- Left joystick deadzone.
- Right joystick deadzone.
- Inner deadzone.
- Outer deadzone.
- Anti-deadzone.
- Axial deadzone.
- Radial deadzone.
- Circularity.
- Joystick sensitivity.
- X/Y sensitivity.
- Response curves.
- Trigger deadzones.
- Trigger activation thresholds.
- Trigger sensitivity.
- Vibration intensity.
- Supported adaptive trigger settings.
- Gyroscope configuration.
- Motion input.
- Stick inversion.
- Supported paddle mappings.
- Controller profiles.
- Connection diagnostics.
- Input report rate testing.
- Stick drift diagnostics.
- Trigger calibration diagnostics.
- Button latency diagnostics.

Create an interactive response curve editor with draggable control points and a live input/output visualisation.

Curve presets:

- Default.
- Linear.
- Precision.
- Smooth.
- Instant.
- Aggressive.
- Delayed.
- Acceleration.
- Dynamic.
- Custom.

Investigate native controller onboard profile storage and supported manufacturer interfaces.

Prioritise writing settings directly to controller hardware whenever supported, particularly for Xbox Elite Series 2.

Where software-based remapping or response curves require a running component, clearly identify that limitation.

Include optional macros for accessibility, desktop productivity, offline games and other permitted environments.

Do not implement rapid-fire cheating, recoil automation, aim assistance manipulation or competitive game automation that violates game rules.

Never claim to eliminate physical input latency or guarantee zero delay.

## 14. Gaming panel

Automatically detect installed games and their locations.

Create individual game-specific optimisation profiles for:

- Fortnite.
- Valorant.
- Roblox.
- Call of Duty.
- Warzone.
- Counter-Strike 2.
- Apex Legends.
- Overwatch.
- Rainbow Six Siege.
- Minecraft.
- GTA.
- Rocket League.
- Battlefield.
- Additional popular games.

Each game profile should include supported:

- Graphics settings.
- Configuration file management.
- Configuration backups.
- CPU affinity.
- GPU driver profiles.
- Power profiles.
- Frame rate limits.
- Resolution profiles.
- Rendering API recommendations.
- Shader cache management.
- Background process recommendations.
- Input settings.
- Latency settings.
- Performance benchmarking.

For Fortnite, investigate official Build Immediately settings, permitted input configurations and native building options.

Where a requested feature such as single-press keyboard building is not natively supported, clearly explain the limitation rather than implementing prohibited competitive automation.

For Roblox, research supported rendering settings, frame rate configuration and legitimate performance improvements.

For Valorant, focus on supported display scaling, frame pacing, input latency and hardware-specific performance.

Do not modify game memory, bypass anti-cheat, inject into protected games, spoof hardware identifiers or disable security mechanisms required by games.

## 15. Network panel

Research and implement legitimate network optimisations covering:

- Network adapter detection.
- Ethernet and Wi-Fi profiles.
- DNS configuration.
- DNS benchmarking.
- Network latency testing.
- Packet loss testing.
- Jitter testing.
- Bufferbloat diagnostics.
- MTU diagnostics.
- TCP configuration.
- Receive Side Scaling.
- Supported interrupt moderation.
- Network adapter power saving.
- Supported offload settings.
- Connection stability.
- Wi-Fi signal information.
- Network bandwidth monitoring.
- Network reset and repair.

Do not promise lower internet latency when the limiting factor is physical distance, routing or the user's ISP.

Avoid blindly applying TCP tweaks to games that primarily use UDP.

## 16. Windows system panel

Include:

- Windows visual effects.
- Transparency.
- Animations.
- Explorer configuration.
- Taskbar configuration.
- Start menu configuration.
- Search indexing.
- Background applications.
- Startup applications.
- Scheduled tasks.
- Optional Windows features.
- Notifications.
- Widgets.
- Consumer suggestions.
- Telemetry preferences.
- Privacy controls.
- Optional bundled application removal.
- Temporary file management.
- Storage Sense.
- Windows Update preferences.
- Delivery Optimisation.
- Error reporting preferences.
- Application permissions.
- Accessibility settings.

Every debloating operation must explain what functionality may be lost.

Preserve essential Windows services, Windows Update, Microsoft Defender, recovery functionality, networking, audio, authentication and accessibility.

## 17. Storage panel

Include:

- Drive health.
- SMART information.
- SSD and HDD detection.
- NVMe information.
- TRIM status.
- Storage optimisation.
- Disk usage analysis.
- Temporary file cleanup.
- Shader cache cleanup.
- Duplicate file detection.
- Startup storage performance.
- Supported write caching policies.
- Storage controller information.
- Game installation detection.
- Large file identification.

Never automatically delete personal files.

Avoid unnecessary SSD writes and repeated destructive cleanup operations.

## 18. Services and processes panel

Create an intelligent service and process manager.

Include:

- Running processes.
- CPU and RAM usage.
- Process descriptions.
- Publisher verification.
- Startup impact.
- Windows service dependencies.
- Optional third-party services.
- Startup entries.
- Scheduled startup tasks.
- Process priority.
- Process affinity.
- Background process restrictions.
- Recommended safe reductions.

The goal is to minimise unnecessary resource consumption without breaking Windows functionality.

Never disable services solely to achieve an artificially low process count.

## 19. Audio panel

Include:

- Audio device detection.
- Default device selection.
- Input and output configuration.
- Sample rate.
- Bit depth.
- Supported exclusive mode settings.
- Audio enhancements.
- Spatial audio configuration.
- Equaliser where supported.
- Microphone configuration.
- Audio latency diagnostics.
- Per-application audio settings.
- Audio device power management where supported.

## 20. Advanced and kernel panel

Research advanced Windows internals and implement only verifiable, justified configurations.

Potential areas:

- Documented scheduler configuration.
- DPC and ISR diagnostics.
- Interrupt affinity where supported.
- Timer behaviour diagnostics.
- Boot configuration diagnostics.
- Driver diagnostics.
- Kernel power management.
- System responsiveness.
- Hardware interrupt analysis.
- System event diagnostics.

Do not create a kernel driver simply for marketing purposes.

Do not use vulnerable drivers, disable driver signature enforcement, bypass Secure Boot or patch the Windows kernel.

Do not assign realtime priority indiscriminately.

If a kernel-level feature is genuinely necessary, evaluate documented APIs, proper driver signing, security implications and maintenance requirements.

## 21. Backup and restoration

Before applying changes, display a custom confirmation dialog matching the application theme.

Show:

- Number of changes.
- Affected categories.
- Advanced changes.
- Extreme changes.
- Expected restart requirements.
- Potential functionality changes.

Prominently offer to create a Windows restore point.

Also implement independent transactional backups because Windows restore points may be unavailable or insufficient.

Include:

- Individual tweak restoration.
- Category restoration.
- Restore all changes.
- Restore original values.
- Restore session.
- Backup export.
- Backup import.
- Change history.
- Failed operation rollback.
- Interrupted operation recovery.
- Emergency recovery utility.

Never assume that a missing registry value is equivalent to a value of zero.

Preserve the exact original state, including whether values originally existed.

Verify every operation after applying it.

## 22. Persistent configuration

All settings must persist across:

- Application restarts.
- Computer restarts.
- Application updates.
- Application uninstallation and reinstallation.

Store configuration and backups in appropriate persistent Windows directories outside the installation directory.

The uninstaller should offer:

- Remove application only.
- Restore tweaks and remove application.
- Remove application and all saved data.

On reinstall, automatically detect previously applied tweaks by reading actual system state.

Do not rely solely on saved toggle states.

If another application or Windows Update changes a setting, detect the difference and update the interface accordingly.

## 23. No unnecessary background processes

One of the core principles of munii is that it should not need to run continuously.

Prioritise:

- Native Windows settings.
- Documented registry configuration.
- Supported driver profiles.
- Persistent power plans.
- Hardware onboard memory.
- Supported system policies.
- Native configuration files.

After applying persistent tweaks, the application must be able to close completely.

No hidden monitoring processes, mandatory startup applications or unnecessary background services.

For features that inherently require continuous processing, such as software-based controller remapping or live cursor correction, use a separate optional lightweight component.

Clearly disclose which features require it and allow the user to disable it.

## 24. Performance benchmarking

Build a benchmarking system that measures actual improvements.

Measure where possible:

- Average FPS.
- 1% lows.
- 0.1% lows.
- Frame times.
- Frame-time consistency.
- CPU utilisation.
- GPU utilisation.
- RAM usage.
- VRAM usage.
- Boot time.
- Application startup time.
- Process count.
- DPC latency.
- Network latency.
- Power consumption.
- Temperatures.

Include before-and-after comparisons.

Support repeatable tests and exportable benchmark reports.

Do not invent performance gains or display fake percentage improvements.

An optimisation that provides no reproducible benefit should not be promoted as a performance improvement.

## 25. Additional intelligent features

Independently expand the application with useful features such as:

- Hardware bottleneck diagnostics.
- Driver compatibility diagnostics.
- Windows corruption diagnostics.
- Supported system repair tools.
- Crash analysis.
- Blue-screen event summaries.
- Performance troubleshooting.
- Automatic hardware compatibility reports.
- Searchable tweak database.
- Favourite tweaks.
- Recently used tweaks.
- Custom profile sharing.
- Portable diagnostic reports.
- Windows update change detection.
- Configuration conflict detection.
- Recommended settings explanations.
- Hardware upgrade suggestions based on measured bottlenecks.
- Offline documentation.
- Optional update checking.

Avoid features that add unnecessary resource usage or complexity without genuine value.

## 26. Performance targets for munii itself

Aim for:

- Under 100 MB idle RAM usage where practical.
- Near-zero idle CPU usage.
- Zero background resource usage after fully closing persistent-only mode.
- Fast cold startup.
- Smooth 60 FPS interface animations on supported hardware.
- Higher refresh rate animations where supported.
- No UI thread blocking.
- Minimal installation size.
- Minimal dependencies.
- Fast category switching.
- Efficient hardware detection.
- Lazy loading of complex 3D controller assets.
- No unnecessary network requests.

Measure these targets rather than claiming they have been achieved.

## 27. Security and privacy

The application must be trustworthy.

Requirements:

- No advertisements.
- No mandatory account.
- No tracking.
- No telemetry by default.
- No collection of personal files.
- No unnecessary internet access.
- No hidden scripts.
- No obfuscated commands.
- No arbitrary remote script execution.
- No undocumented destructive operations.
- No unnecessary administrator privileges.

Run the normal interface without elevation where possible.

Use a narrowly scoped privileged helper for operations requiring administrator access.

Validate all privileged requests.

Make the source code transparent and auditable.

## 28. GitHub and distribution

Use the connected GitHub account.

Repository: `bIoodling/munii-tweaks`

Create a professional repository structure containing:

- Application source code.
- Hardware detection engine.
- Tweak engine.
- Controller engine.
- Display engine.
- Benchmark engine.
- Privileged operation helper.
- Recovery system.
- UI components.
- Tests.
- Research documentation.
- Compatibility database.
- Build instructions.
- README.
- Changelog.
- Security policy.
- Appropriate licence.
- GitHub Actions workflows.

Configure automated builds and testing.

Provide downloadable releases containing:

- Windows x64 installer.
- ARM64 build where supported.
- Portable version where practical.
- SHA-256 checksums.
- Release notes.
- Known limitations.

Do not expose credentials or secrets.

Do not claim the application is digitally signed unless valid signing has actually been completed.

## 29. Testing requirements

Test across representative configurations including:

- Low-end laptops.
- AMD integrated graphics.
- Intel integrated graphics.
- NVIDIA dedicated graphics.
- AMD dedicated graphics.
- Intel dedicated graphics.
- AMD X3D processors.
- Intel hybrid processors.
- Systems with limited RAM.
- High-end gaming desktops.
- Multiple monitors.
- Different display scaling percentages.
- Windows 10 supported builds.
- Windows 11 supported builds.
- Xbox Elite Series 2.
- DualSense.
- DualShock 4.
- Generic controllers.

Where physical hardware is unavailable, use mocked hardware detection and automated compatibility tests, but clearly distinguish simulated testing from real hardware validation.

Test applying, verifying, restoring and reapplying every tweak.

Test interrupted operations, failed operations, permissions, Windows updates, reinstallation and incompatible hardware.

Never mark untested features as verified.

## 30. Development execution

Do not attempt to generate the entire application as one enormous unstructured code file.

Work systematically:

Phase 1: Research and architecture.

Phase 2: Repository structure and core application.

Phase 3: UI design system and navigation.

Phase 4: Hardware detection.

Phase 5: Transactional tweak engine and recovery.

Phase 6: Display, CPU, GPU, memory and power modules.

Phase 7: Keyboard, mouse and controller modules.

Phase 8: Gaming, network, Windows, storage and audio modules.

Phase 9: Advanced functionality and benchmarking.

Phase 10: Testing, optimisation, documentation and release packaging.

Maintain persistent project documentation so development can continue across context limits.

Create and continuously update:

- `MASTER_SPEC.md`
- `RESEARCH.md`
- `ARCHITECTURE.md`
- `ROADMAP.md`
- `PROGRESS.md`
- `TWEAK_DATABASE.md`
- `COMPATIBILITY.md`
- `TEST_RESULTS.md`
- `KNOWN_LIMITATIONS.md`
- `DESIGN_SYSTEM.md`

Commit completed, tested milestones regularly.

Do not replace unfinished functionality with fake buttons, placeholder toggles or simulated success notifications.

If something is technically impossible, unsupported or requires additional hardware, explain exactly why and implement the closest legitimate alternative.

The final objective is not simply to have the highest number of tweaks. It is to create the most comprehensive, reliable, intelligent, lightweight and beautifully designed Windows optimisation application possible.

Begin by researching competitors, selecting the architecture, creating the implementation roadmap and inspecting the connected GitHub account. Then proceed with actual development.

---

# ADDITIONAL INSTRUCTIONS (received 23 December 2026; these override the above where they differ)

## Repository
Use the exact existing GitHub repository `https://github.com/bIoodling/munii`. Do not create another repository.
(This replaces `bIoodling/munii-tweaks` in the original specification.)

## Design consistency
Treat the original munii dashboard image (`docs/design/reference-dashboard.png`, plus `reference-screens.png`) as the primary design reference. Every page must preserve its logo, typography, monochrome palette, sidebar, window controls, rounded cards, subtle borders, selected-state glow and bottom action bar. All pages must feel like part of the same application. Both black and white themes keep the same layout, proportions and design language.

## Branding and About

Use **munii tweaks** as the complete wordmark. Centre it vertically alongside the logo. Omit the version line and its spacing everywhere, including the screenshots’ dimmed dialog backgrounds. This rule overrides version labels in the reference artwork.

Only the dedicated **About** view may show software versions or build numbers. Read the app release from application metadata when About opens. Keep the dashboard, sidebar, header, footer, logo, window title, tooltips, notifications and accessibility labels free of release information. On the system card, show the OS family and edition, such as “Windows Pro”. Keep hardware model names and measurements intact.

Verify both themes and all window sizes. Open About, confirm the release matches the build, then return to the dashboard and verify the release is absent from the visual and accessibility trees.

## Tweak grid
No vertical list. Responsive grid with 3-4 equally sized cards per row, consistent spacing, perfect alignment. Each card: small icon, tweak name, concise description, compact toggle, optional information button. Search, category filters, independent presets.

## Risk indicators
Safe tweaks have no label. Advanced: subtle amber warning indicator. Extreme: muted red warning indicator. Both open custom confirmation dialogs explaining risks, compatibility, restart requirements and restoration options. Offer a restore point before applying.

## Controller studio
Automatically detect the exact connected controller and display an accurate, premium, realistic 3D model of that specific controller. Xbox Elite Series 2 must look like an actual Elite Series 2 (metallic circular D-pad, textured grips, interchangeable thumbsticks, profile indicator, rear paddles). DualShock 4, DualSense, DualSense Edge, Xbox Series and other recognised controllers have their own accurate models. Unknown/custom controllers use a generic PS5-style model, clearly labelled generic. Only show controls and capabilities the detected hardware supports.
Model: draggable, 360-degree rotation, zoomable, individually clickable; live presses, triggers, sticks; clicking a button opens a compact contextual panel.
Include: button and paddle remapping; press/hold/release behaviour; per-button activation delays where supported; macro recording, editing, timing, assignment for permitted uses; independent L/R response curves; inner/outer/axial/radial deadzones; trigger thresholds and deadzones; sensitivity and acceleration presets; input diagnostics and calibration; front and rear views; onboard profile management where supported; profile import/export/switching. Graphical curve editor with draggable control points and live input/output feedback.
Prioritise native controller hardware configuration. Clearly identify features needing an optional background component. Lazy-load 3D assets.
Do not implement decorative controls or fake functionality. Every supported control must actually work.

## Usage limit and continuity
If usage or context is running out: save, commit and push everything to the repository; update all docs with completed features, unfinished work, bugs, architecture decisions, test results and exact remaining tasks; produce a standalone continuation prompt for a new Claude account (latest commit hash, branch, build instructions, phase, next task, remaining roadmap; distinguish completed / partial / untested / unimplemented). Do not wait for the limit. Keep regular GitHub checkpoints and an up-to-date `HANDOVER.md`.
