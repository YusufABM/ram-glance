<p align="center"><img src="docs/logo.svg" alt="RamGlance logo" width="96"></p>

<h1 align="center">RamGlance</h1>

<p align="center">RAM, Commit, CPU and your Claude plan limits, at a glance on the Windows taskbar.</p>

<p align="center"><img src="docs/pills.svg" alt="The system pill and the Claude pill" width="100%"></p>

## Download

Get **RamGlance.exe** from the [latest release](https://github.com/YusufABM/ram-glance/releases/latest) and run it. There is no installer.

The exe is not code-signed, so Windows may warn the first time: click **More info**, then **Run anyway**.

## Requirements

- Windows 10 or 11, with .NET Framework 4.8 (built in)
- For the Claude pill only: [Claude Code](https://claude.com/claude-code) logged in on a Pro or Max plan

## Use

- **Drag** a pill to move it. **Right-click** for the menu:
  - choose what to show: RAM, Commit, CPU, and each Claude limit
  - lock the position
  - start with Windows
- **Hover** for details. **Double-click** opens Task Manager or your Claude usage page.

**Commit** is memory Windows has promised to apps (RAM + page file). When it reaches 100%, apps crash or the PC hangs, even if RAM isn't full.

Bars turn yellow at 75% and red at 90%:

<img src="docs/levels.svg" alt="The pill at 30%, 70%, 80% and 90%" width="430">

One or two metrics are stacked as rows, three are shown side by side:

<img src="docs/layouts.svg" alt="One, two and three metrics" width="570">

## Hover cards

The system card shows how much memory is left and which apps use the most: what each holds in RAM, and what it has reserved (counts toward Commit).

<img src="docs/hover-ram.svg" alt="System hover card: relaxed, getting tight, critical" width="100%">

The Claude card shows when each limit resets, and whether you'll run out before then at your current pace.

<img src="docs/hover-claude.svg" alt="Claude hover card: on track, will run out, offline" width="520">

## Resource use

About **0.1–0.3% CPU** and **50 MB RAM**, measured on an Intel i5-1135G7 laptop.

## Privacy

The Claude pill reads the login token Claude Code stores on your PC and sends it only to Anthropic's usage endpoint, once a minute. It never changes or refreshes the token. Settings are stored in `%LOCALAPPDATA%\RamGlance`.

## Build from source

```cmd
git clone https://github.com/YusufABM/ram-glance.git
cd ram-glance
build.cmd
```

This uses the C# compiler that ships with Windows; no SDK is needed.
