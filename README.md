# Network & System Monitor

Windows 10/11 application for network diagnostics, latency testing, RAM monitoring, hardware usage and storage health, plus reviewed temporary-file cleanup. The current source version is **2.3.5**.

## Downloads

- **Installable:** [NetworkSystemMonitor-Setup-2.3.5.exe](https://github.com/Lexod24/network-monitor-diagnostic/releases/latest) installs for the current Windows user and creates Start menu and desktop shortcuts. It does not require administrator rights.
- **Portable:** [NetworkMonitor-Portable.zip](https://github.com/Lexod24/network-monitor-diagnostic/releases/latest) contains `NetworkMonitor.exe`; extract it and run it without installing.

Both editions check for updates while the application is open. The app asks before downloading and installing an update. The portable edition still uses the current Windows user's AppData for settings and logs. WebView2 Runtime is required for embedded provider speed tests and latency-under-load tests.

## Features

- Network monitoring, IPv4/IPv6 reachability, DNS and HTTPS probes, route trace, connection history, and local diagnosis.
- Optional provider speed tests and Cloudflare latency-under-load measurements.
- CPU/GPU utilization, drive space alerts, hardware details, RAM monitoring, and optional memory optimization.
- Preview-first cleanup for selected temporary files and supported browser cache, cookies, or history categories.
- Automatic cleanup of eligible user temporary files and browser cache on exit when enabled in Settings.
- English, Romanian, French, Spanish, Italian, German, and Portuguese interface translations.
- Optional AI explanations via local Ollama or the user's own Gemini/Groq key, with ChatGPT integration where eligible.
- Compact, draggable desktop usage widget for CPU, GPU, RAM, network rates, and battery on supported laptops.
- Responsive anchored layouts with debounced font scaling to keep window resizing smooth.
- Premium product icon shown in the sidebar and window branding.

Temperature readings and sensor drivers are not included. HDMI and USB-C connector counts are not reliably exposed by Windows, so the app does not guess. Browser cache cleanup is skipped while a supported browser is open; automatic cleanup never deletes cookies or browsing history.

See [README.txt](README.txt) for detailed behavior, privacy notes, and provider limitations. Source code is released under the MIT license.

