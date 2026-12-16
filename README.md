# RamGlance

Small always-on-top pills for the Windows taskbar that show, at a glance:

- **RAM**, **Commit** and **CPU** usage
- your **Claude plan limits**: the 5-hour session, the weekly limit and the model-scoped weekly limit (for example Fable)

They are styled to sit next to a dark, pill-style taskbar, and their colours follow thresholds: **green** below 75%, **yellow** from 75%, **red** from 90%.

<img src="docs/hero.svg" alt="The system pill (RAM, Commit, CPU) and the Claude pill on a taskbar" width="820">

*Illustrations use example values and the same sizes and colours as the program.*

It is a single C# file with no dependencies beyond Windows itself. It was built after a machine hung because it ran out of *commit* memory while RAM still looked fine, so the pill shows Commit next to RAM.

## Prerequisites

| Requirement | Why |
|---|---|
| **Windows 10 or 11** (64-bit) | Uses Win32 APIs (layered windows, `GlobalMemoryStatusEx`, `GetSystemTimes`). Built and tested on Windows 11. |
| **.NET Framework 4.8** | Ships with Windows 10 (1903+) and Windows 11. The C# compiler `csc.exe` that `build.cmd` uses comes with it, so no Visual Studio or SDK is needed. |
| **Segoe UI Variable** font | Ships with Windows 11. On Windows 10 Windows substitutes another font, so text may look slightly different. |
| **Claude Code, logged in** with a Claude Pro or Max plan *(only for the Claude pill)* | The Claude pill reads the login Claude Code keeps in `%USERPROFILE%\.claude\.credentials.json`. Without it, the pill shows "Unavailable" and the RAM pill works as normal. |
| Internet access *(only for the Claude pill)* | Limits are fetched from Anthropic once a minute. |

## Download

Get **RamGlance.exe** from the [latest release](https://github.com/YusufABM/ram-glance/releases/latest) and run it. There is no installer: it is a single 45 KB file, and Windows itself supplies everything it needs (see Prerequisites).

The exe is not code-signed, so the first time Windows SmartScreen may say *"Windows protected your PC"*. Click **More info**, then **Run anyway**. If you'd rather not trust a downloaded exe, build it yourself from the source below; it takes a few seconds.

## Build from source

```cmd
git clone https://github.com/YusufABM/ram-glance.git
cd ram-glance
build.cmd
RamGlance.exe
```

Both pills appear on the taskbar. Drag them where you want them, then right-click and choose **Lock position**. Turn on **Start with Windows** in the same menu to start them with Windows.

Only one copy runs at a time; starting it again does nothing. To quit, right-click a pill and choose **Exit RamGlance**.

## What it shows

### The system pill

| Metric | Meaning | Detail on the right |
|---|---|---|
| **RAM** | Physical memory in use | used / total GB |
| **Commit** | Memory Windows has *promised* to apps (RAM + page file). At 100% Windows runs out of memory and apps crash or the PC hangs, even if RAM is not full. | used / limit GB |
| **CPU** | Total processor use | the busiest app right now |

#### Colour levels

Bars and percentages change colour as usage rises: green below 75%, yellow from 75%, red from 90%.

<img src="docs/levels.svg" alt="The pill at 30%, 70%, 80% and 90%" width="430">

#### Choose what to show

Each metric can be switched on or off in the right-click menu (**Show RAM**, **Show Commit**, **Show CPU**). The last one shown can't be switched off. One or two metrics are stacked as rows, three are shown as columns:

<img src="docs/layouts.svg" alt="One, two and three metrics" width="570">

Double-click opens Task Manager.

### The Claude pill

One column per limit with the reset time (the exact clock time for the 5-hour limit, the day and time for weekly ones) and the percentage used. Each limit can be switched on or off in the right-click menu (**Show 5h**, **Show Week**, **Show Fable**), with the same rows/columns rule as above.

<img src="docs/claude-levels.svg" alt="The Claude pill at different levels" width="530">

A small yellow dot in the corner means the numbers are not fresh: it is showing the last known values (for example right after a start, or when offline or rate limited). Double-click opens the usage page on claude.ai.

### Hover cards

Hovering a pill shows a card with more detail.

**System pill:** how much memory is left before Windows runs out, then the apps using the most, with what each holds **in RAM** and what it has **reserved** (counts toward Commit). With CPU shown, it also lists the busiest apps. The headline turns yellow or red as Commit fills up.

<img src="docs/hover-ram.svg" alt="The system hover card when relaxed, getting tight and critical" width="100%">

**Claude pill:** each limit with how much is used and when it resets, plus a straight-line forecast. The forecast is either roughly where you'll be at the reset, or, in yellow, when you'll hit the limit at the current pace. A warning line appears only when something is wrong.

<img src="docs/hover-claude.svg" alt="The Claude hover card on track, about to run out, and offline" width="520">

## How it works

- **Windows.** Each pill is a borderless, always-on-top *layered window* drawn with per-pixel alpha (`UpdateLayeredWindow`). This gives rounded, slightly translucent pills without a frame. They are tool windows, so they stay out of Alt-Tab and the taskbar, and they never take focus.
- **RAM and Commit** come from `GlobalMemoryStatusEx` once a second.
- **CPU** comes from `GetSystemTimes` once a second. The busiest-app detail compares each process's processor time every 2 seconds, and only while CPU is shown.
- **Hover card apps** are read from the process list when you hover: working set (*in RAM*) and private bytes (*reserved*), grouped by app name.
- **Claude limits** come from Anthropic's OAuth usage endpoint (`/api/oauth/usage`), using the access token Claude Code already keeps fresh. RamGlance only **reads** the token: it never refreshes it, writes it or sends it anywhere else.
  - It polls once a minute and backs off to 5 minutes after a rate limit.
  - The last good response is cached, so numbers show straight away after a restart.

### Files it keeps

Everything lives in `%LOCALAPPDATA%\RamGlance\`:

| File | Contents |
|---|---|
| `position.txt`, `position-claude.txt` | Where each pill sits |
| `locked`, `locked-claude` | Present when the position is locked |
| `rows.txt` | Which system metrics are shown |
| `claude-hidden.txt` | Which Claude limits are hidden |
| `claude-limits.json` | Last usage response (percentages and reset times only) |

**Start with Windows** adds a `RamGlance` value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`.

## Resource use

Measured on a ThinkPad X1 Carbon Gen 9 (Intel i5-1135G7, 8 threads, 16 GB RAM, Windows 11), over 1–2 minutes of normal running, with both pills visible:

| Setup | CPU (whole machine) | RAM (working set) | Private memory |
|---|---|---|---|
| RAM + Commit | **~0.06%** | ~46 MB | ~29 MB |
| RAM + Commit + CPU | **~0.26%** | ~51 MB | ~33 MB |

CPU costs a little more because it looks up the busiest app. The Claude pill adds one small HTTPS request a minute. The program uses 12 threads and about 480 handles.

