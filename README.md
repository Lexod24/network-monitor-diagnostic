# Network & System Monitor

Windows 10/11 application for network diagnostics, latency testing, RAM monitoring, hardware usage and storage health, reviewed temporary-file cleanup, and a safe game-session booster. The current source version is **2.3.21**.

## Downloads

- **Installable:** [NetworkSystemMonitor-Setup-2.3.21.exe](https://github.com/Lexod24/network-monitor-diagnostic/releases/download/v2.3.21/NetworkSystemMonitor-Setup-2.3.21.exe) installs for the current Windows user and creates Start menu and desktop shortcuts. It does not require administrator rights.
- **Portable:** [NetworkMonitor-Portable.zip](https://github.com/Lexod24/network-monitor-diagnostic/releases/latest) contains `NetworkMonitor.exe`; extract it and run it without installing.

Both editions check for updates while the application is open. The app asks before downloading and installing an update. The portable edition still uses the current Windows user's AppData for settings and logs. WebView2 Runtime is required for embedded provider speed tests and latency-under-load tests.

## Features

- Network monitoring, IPv4/IPv6 reachability, DNS and HTTPS probes, route trace, connection history, and local diagnosis.
- Optional provider speed tests and Cloudflare latency-under-load measurements.
- CPU/GPU utilization, drive space alerts, hardware details, RAM monitoring, and optional memory optimization.
- Preview-first cleanup for selected temporary files and supported browser cache, cookies, or history categories.
- Automatic cleanup of eligible browser cache on exit when enabled in Settings.
- English, Romanian, French, Spanish, Italian, German, and Portuguese interface translations.
- Optional AI explanations via local Ollama or the user's own Gemini/Groq key, with ChatGPT integration where eligible.
- Compact, draggable desktop usage widget for CPU, GPU, RAM, network rates, and battery on supported laptops.
- Game Booster saves multiple game profiles, can launch the selected game, detects any saved game automatically (including elevated processes where Windows exposes the image path), pauses this app's RAM optimizer during play, and reports system peaks plus average Present rate and 95th-percentile Present interval for the most active captured swap chain when PresentMon capture is available. Boosts enabled by default for new configurations can temporarily raise a verified game's priority from Normal or BelowNormal to AboveNormal and switch to Windows' built-in High performance power plan, restoring the original priority and plan when the session ends. The temporary plan requires AC power. The app attempts to restore the previous plan on unplug, at session end, and on next startup after an interruption. If a different plan is active, it preserves that choice. Plan availability varies by PC; High performance can increase power use, heat, and fan noise. The module does not terminate background processes, inject code, set High/Realtime priority, or require a kernel driver. Windows or anti-cheat software can deny changes, and no FPS gain is guaranteed.
- Responsive anchored layouts with debounced font scaling to keep window resizing smooth.
- Premium product icon shown in the sidebar and window branding.

Temperature readings and sensor drivers are not included. HDMI and USB-C connector counts are not reliably exposed by Windows, so the app does not guess. Browser cache cleanup is skipped while a supported browser is open; automatic cleanup never deletes cookies or browsing history.

## Add a game profile

Select **Add game** in Game Booster to find locally installed Steam, Epic, GOG, Xbox PC, Battle.net, and Wargaming games. If the library provides a usable executable, confirm it and save the profile. For titles whose library gives only the installation folder, open the game, use **Detect running game**, and switch back into the game within 12 seconds. The same action works for games outside the supported libraries. You can also choose an executable manually. Game Booster activates only after the executable is confirmed and the saved game is running. Existing choices for temporary game priority and the AC power plan are preserved.

The bundled frame capture helper is x64. On Windows systems without support for x64 applications, detection and boost settings remain available and the benchmark is disabled.

## Compare Game Booster settings

Open Game Booster with a saved game running. Use **Capture 60 s** and return to the game within five seconds. Repeat the same scene with the same graphics settings, first with both boosts off and then with each boost individually. The comparison requires at least three valid runs in each mode and shows median displayed FPS and p99 displayed frame time. If the measured ranges overlap, the corresponding metric does not count as a clear change. Run summaries are local to the game profile. Reset them when you change the test scene, graphics settings, or drivers.

See [README.txt](README.txt) for detailed behavior, privacy notes, and provider limitations. Source code is released under the MIT license.

