# Design system

Primary references are `docs/design/reference-dashboard.png` and `docs/design/reference-screens.png`. Brand in the main UI is always the single-line lowercase **munii tweaks** with the stylized M. Release and OS build information belongs exclusively in About.

## Foundations

- WPF resources Surface, Panel, Line, Ink, Muted and Hover define neutral black/white themes with identical layout.
- Use rounded panels, thin borders, clear selected states and consistent margins.
- Use Segoe UI for text and Segoe MDL2 Assets for native symbol icons.
- Main navigation is scrollable at compact sizes. Version text is absent in the shell title and navigation.
- Category grids should use three to four equal-size cards at ordinary widths and reduce columns responsively. Each card needs a clear label, purpose, current value and working control.
- Safe settings have no risk label. Advanced and extreme settings should follow the specific subtle amber/muted red indicators and show the exact confirmed changes before system writes.
- Do not show decorative controls as functional. Explicit limitation states and live data need to be distinguishable.

## Current deviations

Several legacy feature windows still use native dialog controls and lists rather than a fully unified responsive main-content page. The display monitor diagram is relative pixel geometry only. Controller visualization is currently text-based, and realistic model assets remain to be implemented. Complete keyboard, high DPI, screen-reader, reduced-motion and screenshot validation is outstanding.
