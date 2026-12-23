# Compatibility

## Verified scope

Hosted Windows runners build and exercise the x64 application, native API adapters, test fixtures, installed administrative templates, virtual display modes and setup/uninstall. These are virtual environments, not the representative physical client systems required by the master spec.

| Capability | Selection rule | Evidence / gap |
| --- | --- | --- |
| CPU topology | Native OS query | Hosted x64, synthetic heterogeneous parser; physical hybrid/X3D validation pending |
| Graphics | DXGI adapters and software flag | Hosted adapter descriptors; no inference of vendor topology from memory |
| Display mode | Exactly identified monitor, matching current/registered mode and driver-reported mode | Hosted virtual native timeout and persistent confirmation/restoration; real monitors and clone/arrangement cases pending |
| Brightness | Active WMI provider with reported level and monitor identity | Provider query passed; physical brightness writes and policy interactions unverified |
| Power plans | Actual installed plan, known AC source for performance preset | Native hosted writes; OEM and Modern Standby evaluation pending |
| CPU/power policies | Read succeeds, documented range, min/max pair | Inactive duplicate plan tests; effective hardware behavior not verified |
| User registry policies | Supported Pro/Enterprise/Education/IoT client scope, minimum build and matching installed ADMX | Hosted mapping/fixture tests; Windows client behavior requires representative validation |
| XInput | Reported slots | Native enumeration and simulated deadzone math; hardware mapping and exact device identity pending |

Unknown hardware gets no guessed optimization. The current installer targets x64; ARM64 is outstanding. Exact support for Windows 10/11 client builds must be established in the compatibility matrix through testing rather than relying on a successful Windows Server build.
