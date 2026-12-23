# Known limitations

The application is under development and the complete master specification is not yet implemented.

- Physical gaming benchmarks and hardware-specific gains are unverified.
- The tweak count is far below the requested 685. Two policy candidates have not matched the installed hosted ADMX and are disabled if their mapping is unsupported.
- WPF shell and panels are partial implementations of the reference design; consistent custom controls, complete dashboard features and broad accessibility testing remain.
- Windows policy effects can require refresh/sign-out/restart and organization policy can override current-user settings. Actual client shell effects require validation.
- Some power-policy settings are overridden by the hardware, power overlays, OEM control or Modern Standby. Native saved values do not establish effective CPU performance.
- Display mode changes require a unique monitor identity and matching live/registered mode; monitor clones and unsupported modes are excluded. Physical brightness, HDR, VRR, color, custom timings and arrangement writes remain.
- XInput is a monitor and preview. The exact physical model, remapping, virtual output, onboard profiles and independent curves are outstanding.
- GPU driver controls, advanced memory diagnostics, gaming and network controls, storage health/cleanup, audio and background processes remain incomplete.
- No comprehensive system restore point, profile/backup import/export, session history, emergency tool or privileged helper exists yet.
- Installer is unsigned x64. No formal public release or completed representative client compatibility matrix exists.
