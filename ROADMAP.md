# Roadmap

The full scope is defined in [MASTER_SPEC.md](MASTER_SPEC.md). This roadmap tracks implementation, without replacing the original requirements.

| Phase | Current state | Next work |
| --- | --- | --- |
| Research and architecture | Initial documented competitor and API survey | Complete mechanism-by-mechanism license, compatibility and benchmark evidence |
| Native foundation and design | WPF shell, dark/light, About, scrolling navigation | Full reference-consistent responsive grids, accessible dialogs, page transitions, search and global dashboard management |
| Hardware detection | CPU/WMI/DXGI/native display and XInput | Driver/firmware and accurate thermal, storage, EDID/HDR, audio endpoints, game and controller identity |
| Transaction and recovery | Durable individual journals, staged batch, replacement, native display trial | History, category and session restore, import/export, emergency utility, system restore points, privileged helper |
| Display, CPU, GPU, memory and power | Mode apply/restore, WMI brightness, policy grid, native topology | Arrangement, colors/HDR/VRR, GPU driver controls, memory diagnostics, broader power policies, physical validation |
| Input and controller | Three input preferences and XInput preview | Device identification, profile files, curves, calibration, supported mapping output, model assets |
| Gaming, network, system, storage, audio | Fifteen gated Windows policy candidates | Game inventory/configuration, network diagnostics and configuration, process/startup controls, storage health/cleanup preview, audio |
| Advanced and benchmark | Native metrics foundation | Repeatable benchmark suite, ETW/frame capture analysis, event/DPC diagnostics, report export |
| Distribution and QA | Hosted build and tested unsigned x64 setup | Portable and ARM64, checksums, final packaging, support matrix and hardware-specific validation |

Prioritize real features and independently verified mechanisms. The requested 685 distinct tweak target remains open. Count one setting per distinct behavior, never each slider value, per-device instance, AC/DC scope or duplicate policy.
