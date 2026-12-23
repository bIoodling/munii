# Architecture

munii is a native .NET WPF desktop application. It runs without elevation for its current feature set and loads platform providers only when required. The repository's Windows GitHub Actions workflow is the build and test environment.

## Components

| Source | Responsibility |
| --- | --- |
| Shell.xaml / Shell.xaml.cs | Shared navigation, themes, dashboard and About-only version information |
| Snapshot, HardwareMetrics, HardwareInventory | Asynchronous snapshots and documented Windows/WMI data |
| ProcessorTopology / GraphicsInventory | Native efficiency classes, affinities, caches and DXGI graphics memory |
| ISetting / ChangeJournal | Native setting boundary, exact baseline capture, durable recovery, verification, replacement and display trial lock |
| SettingCatalog / RecoveryService | Known setting identities and recovery paths, inspection, external conflicts and restoration |
| BatchChanges | Preflight and reverse-order rollback of staged changes |
| PowerPlan / PowerPolicy / PowerPresets | Installed power plan and explicit AC/DC policies, limited compatible standard presets |
| InputSetting | Native keyboard, mouse and desktop preferences |
| WindowsPolicyCatalog / RegistryDwordSetting | Curated user-policy definitions checked against OS support and installed ADMX; typed DWORD and missing-value recovery |
| DisplayEngine / DisplaySetting / DisplayTrial / BrightnessSetting | Detected monitor modes, verified temporary/persistent operations, independently timed recovery process and WMI brightness |
| ControllerMonitor | XInput state and radial deadzone preview |
| tests/Smoke | Hosted native API, isolated registry, synthetic hardware, recovery and UI smoke tests |
| build | Self-contained x64 publish, installer compilation, install/launch/uninstall test |

## Constraints

Persistent setting adapters perform read, write and read-back. A journal writes the original before writing the system value, refuses stale previews and protects records using an exclusive file lock. Recovery uses known setting identities rather than accepting arbitrary registry paths or command lines. A failed or externally conflicted operation retains recovery information.

Native display trials start an independent short-lived process using a GUID token in the user's app data. The process acquires the journal lock, validates the exact monitor, applies a temporary mode and awaits confirmation with a monotonic deadline. It persists only explicitly confirmed changes. It exits on completion and is not a startup task.

Default application data resides at `%LOCALAPPDATA%\munii`, separate from the install directory. Theme and recovery records survive reinstall. No telemetry, account or background service is required by the implemented features.

## Next architectural work

Unify all supported setting metadata and compatibility reasons, add scoped and versioned profile documents, import/export with allowlisted validation, transactional multi-category replacement and history, and design narrowly scoped privileged actions for machine-level facilities. Add measured diagnostic and benchmark engines, vendor interfaces, and separately opt-in components for device-wide software mapping and physical cursor correction. Never execute imported arbitrary commands or invent performance gains.
