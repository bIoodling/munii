# munii tweaks

The first native Windows desktop shell is in `src/Munii`. The original design images remain in `docs/design`. Follow the branding section in `MASTER_SPEC.md` whenever the images differ from the current requirement.

## What works in this milestone

- The dashboard reads a snapshot on launch and on Refresh. It uses Windows memory status, processor information, system drive capacity, process count and uptime. There is no background service or continuous monitoring.
- The sidebar opens About. Escape, Home and Back to dashboard return to the overview. Release metadata is read on entry to About. The dashboard never receives a version field.
- The theme preference lives in the current user's local application data under `munii/theme.txt`. If a write fails, the theme remains active for the session.

## Build and verification

Use the Windows desktop SDK targeted by `src/Munii/Munii.csproj`. Run `dotnet run --project src/Munii` to launch. Run `./build/ci.ps1` from the repository root in PowerShell on Windows to build, test and publish the framework-dependent application. The existing GitHub workflow uploads `out/app` and the logs and screenshots in `out/ci` as the munii-build artifact.

The Windows smoke test inspects the rendered visual tree, tooltips and explicit accessibility labels on navigation. It disables preference writes. Check the workflow for the result on each commit. Manual inspection with a screen reader, mixed DPI displays and physical hardware remains outstanding.

## Remaining work

The app is read-only apart from its own theme preference. It has no tweak engine, presets, controller editor, restore system or installer. The next development step is a tested change model with explicit compatibility, preview, original-value capture, verification and rollback before enabling any system writes. Keep the design images as references and avoid exposing controls until their actions work.

## Transactional engine checkpoint

ChangeJournal records an original and desired value before a setting write, verifies writes, and can restore after an interrupted session. It serializes access with an exclusive file lock. An external value change is treated as a conflict and leaves recovery data intact. The engine currently supports one pending change per journal and is not connected to any Windows settings yet. Hosted tests exercise the journal with an isolated fake setting. Next implement supported Windows adapters and the confirmation and restore UI.
