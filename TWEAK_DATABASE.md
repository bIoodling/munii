# Supported and candidate setting inventory

A distinct tweak is one setting that affects a distinct behavior. Different plan sources, devices and allowed slider values are configuration scopes. The total target of 685 remains outstanding.

| Identifier | Category | Function | Verification |
| --- | --- | --- | --- |
| power.active-plan | Power | Select installed active scheme | Hosted native write and restore |
| mouse-speed | Input | Desktop pointer speed | Hosted native write and restore |
| keyboard-speed | Input | Repeat speed | Hosted native write and restore |
| keyboard-delay | Input | Repeat delay | Hosted native write and restore |
| menu-animation | Desktop | Native menu animation | Hosted native write and restore |
| combo-animation | Desktop | Native combo opening animation | Hosted native write and restore |
| list-scroll | Desktop | List box smooth scrolling | Hosted native write and restore |
| selection-fade | Desktop | Menu selection fade | Hosted native write and restore |
| tooltip-animation | Desktop | Native tooltip animation | Hosted native write and restore |
| cursor-shadow | Desktop | Pointer shadow | Hosted native write and restore |
| cpu-min | CPU | Minimum performance state | Hosted duplicate-plan AC/DC |
| cpu-max | CPU | Maximum performance state | Read and constraints checked; alternate compatible test required |
| cpu-epp | CPU | Energy preference | Hosted duplicate-plan AC/DC |
| cpu-park-min | CPU | Minimum unparked cores | Hosted duplicate-plan AC/DC |
| cpu-park-max | CPU | Maximum unparked cores | Read and constraints checked; alternate compatible test required |
| cpu-boost | CPU | Processor boost policy | Hosted duplicate-plan AC/DC |
| display-idle | Power | Display idle timeout | Hosted duplicate-plan AC/DC |
| sleep-idle | Power | Sleep idle timeout | Hosted duplicate-plan AC/DC |
| disk-idle | Storage | Disk idle timeout | Hosted duplicate-plan AC/DC |
| pcie-aspm | Power | PCIe link power saving | Hosted duplicate-plan AC/DC |
| display-mode | Display | Driver-reported resolution and refresh mode | Hosted real temporary, confirmed persistence and restoration |
| brightness | Display | WMI brightness | Capability query; physical write test pending |
| policy-search-history | Privacy | Explorer query history | Installed ADMX mapping and isolated DWORD adapter |
| policy-literal-sort | Explorer | Literal filename sorting | Installed ADMX mapping and isolated DWORD adapter |
| policy-recent-programs | Privacy | Start tracking | Candidate; template unsupported on hosted runner |
| policy-remote-jumps | Privacy | Remote Jump List tracking | Installed ADMX mapping and isolated DWORD adapter |
| policy-feature-ads | Notifications | Feature ads | Installed ADMX mapping and isolated DWORD adapter |
| policy-single-taskbar | Taskbar | Single display taskbar | Installed ADMX mapping and isolated DWORD adapter |
| policy-taskbar-thumbnails | Taskbar | Thumbnail previews | Candidate; installed mapping differed on hosted runner |
| policy-lock-toast | Notifications | Lock-screen app toasts | Installed ADMX mapping and isolated DWORD adapter |
| policy-app-toast | Notifications | Application toasts | Installed ADMX mapping and isolated DWORD adapter |
| policy-tailored | Privacy | Diagnostic-based personalization | Installed ADMX mapping and isolated DWORD adapter |
| policy-third-party | Privacy | Third-party Spotlight | Installed ADMX mapping and isolated DWORD adapter |
| policy-spotlight-settings | Privacy | Settings spotlight | Installed ADMX mapping and isolated DWORD adapter |
| policy-spotlight-welcome | Privacy | Welcome experience | Installed ADMX mapping and isolated DWORD adapter |
| policy-spotlight-desktop | Privacy | Spotlight desktop collection | Installed ADMX mapping and isolated DWORD adapter |
| policy-spotlight-notifications | Privacy | Spotlight notifications | Installed ADMX mapping and isolated DWORD adapter |
| process-priority | Processes | Lifetime priority class | Hosted isolated process integration test |
| process-affinity | Processes | Lifetime logical processor mask, single-group only | Hosted isolated process integration test |
| process-boost | Processes | Dynamic priority boost | Hosted isolated process integration test |
| process-memorypriority | Processes | Memory priority | Hosted isolated process integration test |
| ipv4-dns | Network | Persistent automatic or static IPv4 resolver list | Native read and isolated helper test where available |

There are 42 distinct candidate mechanisms here, including display mode and brightness. This is an inventory, not a claim that all candidates work on every Windows edition or produce measurable performance improvements.

Definitions currently live in `InputSetting`, `PowerPolicy.Definitions`, `WindowsPolicyCatalog.Definitions` and the display/power adapters. Every production write uses a known adapter and a journal. Actual baseline and current values are read at runtime. Native sources are linked in the definitions or [RESEARCH.md](RESEARCH.md). Full per-mechanism metadata, dependency rules, hardware compatibility, benchmark data and unified catalog rendering are still being developed.
