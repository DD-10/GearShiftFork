# AGENTS.md

## Project
A Windows 11 all-in-one optimizer in an advanced state of development. Your job is to
audit, fix and refine it, **not** to rewrite it.

| Module | Purpose |
|---|---|
| Tweaks | Reduce background processes, improve network and system performance |
| Debloat | Remove unused or deprecated built-in apps |
| RAM & Storage cleanup | RAM: scheduled, or triggered by available RAM (% or MB). Storage: scheduled only |
| Process control | Per-process affinity and priority (bringing Process Lasso's most useful features) |
| Game Engine | Detect games, raise priority, switch power plan, suspend resource-heavy apps |
| GPU | Fan curve, V/F curve, core clock, voltage, memory clock, profiles |
| Network & Latency | Deeper network and system latency tweaks |
| Background Engine | Headless, service-like engine that runs all features, with or without the UI |

## Before changing anything
1. Read the codebase. Identify the language, UI framework, build and test commands, GPU
   libraries, how UI and engine communicate, and where settings are stored. Record these
   under "Project facts" at the bottom of this file.
2. Build and run the existing tests. Note what already fails.
3. Capture screenshots of every tab as a baseline, if your environment allows it.
4. Write a short plan and list any ambiguities. Ask only about those that change behavior
   or risk user data or hardware; decide the rest and report your choice.

## Hard rules
- The Background Engine is the only component that applies and enforces features. The UI
  configures it and displays its state. Do not duplicate logic in the UI.
- Never run tweaks, debloats, cleanup or GPU writes on the development machine without
  explicit permission. Use mocks, dry runs or a disposable VM.
- Every system change must record the previous value and be reversible. Revert restores
  the user's previous value, not an assumed Windows default. Where reversal is impossible,
  say so in the UI before applying.
- Never silently disable security features or Windows Update.
- Never report something as working or tested if you could not verify it. GPU behavior on
  real hardware goes into a manual test checklist for the owner.
- Preserve existing user settings and profiles. Migrate them if formats change.
- Do not add new features or dependencies beyond this file without asking.

## Work order
1. ~~GPU startup safety~~ ✅ DONE (guard, marker, incidents, safe mode, bypass, driver limit validation)
2. ~~GPU section~~ ✅ DONE (endpoints, shortcuts incl. undo/redo, hint/tooltip, tables, Delta, Reset styling, profiles)
3. ~~Tweaks and debloat audit~~ ✅ DONE (docs/tweak-audit.md)
4. ~~App-wide UX/UI pass~~ ✅ DONE (design tokens defined, applied to all 19 views)

Keep changes small and reviewable, one concern per commit.

---

## 1. GPU startup safety (highest priority)
**Problem:** if a saved GPU setting is unstable and "apply at startup" is on, the engine
reapplies it on every boot and can cause a crash loop.

Required behavior:
- Before applying at startup, durably write (atomic write, flushed to disk) an
  "apply in progress" marker with profile ID and timestamp.
- Clear it only after a stability window (start with 120 s) with no driver reset, engine
  crash or unexpected shutdown.
- If the marker is present at engine start, do not apply. Keep stock settings, disable
  apply-at-startup, keep the profile for editing, and tell the user what happened.
- Also catch delayed instability: track driver resets (TDR) and unexpected shutdowns while
  a profile is active. After two incidents, disable apply-at-startup.
- A profile can be enabled for startup only after it has been applied and survived the
  stability window in a normal session. Editing it requires revalidation.
- Revalidate if the GPU or driver version changes.
- Skip GPU writes in Safe Mode, and provide a documented manual bypass.
- Validate values against driver-reported limits before every apply.
- If the engine exits or fails, fan control must return to driver automatic mode where the
  API allows. Document cases where this cannot be guaranteed, such as a hard kill.

Test with a mock GPU backend: crash during apply, reboot during the window, delayed
crashes, corrupted marker file, changed GPU.

## 2. GPU section

### Startup option
Move "apply at startup" from Settings to the GPU tab. Show which profile will be applied
and its status (not validated / ready / disabled after a crash, with the reason).

### Fan curve
- Two permanent endpoints sit exactly at the graph's minimum and maximum temperatures.
  Their fan % is editable; their temperature is not. They cannot be deleted.
- Temperatures stay strictly ordered. Fan % never decreases as temperature rises.
- Respect the hardware's supported fan range.
- **Remove the "30% minimum from 55 °C" feature** entirely: logic, UI, text and settings.
- Remove the text box to the right of the graph. Text changes must never shift the layout.
- Show a live marker for current temperature and fan speed.
- Rename the revert button to **Reset**, keeping its current behavior.

### V/F curve
- Remove "reset point". Rename "restore factory curve" to **Reset**. It is the only reset
  control, and it also resets the memory offset.
- Integrate memory clock offset into the V/F panel: same visual group, pending/applied
  states, Apply, Reset and profiles. Keep voltage controls in the same group.
- Show factory, applied and pending curves distinctly, plus the live operating point.

### Curve interaction
Use MSI Afterburner as the reference. Check its current behavior before claiming parity.
Target behavior:

| Input | Action |
|---|---|
| Drag point | Move one point |
| Shift + drag point | Offset the whole curve |
| Shift + drag empty area | Select a range; drag it as a group |
| Ctrl + drag point | Tilt the curve around a fixed end |
| Arrow Left / Right | Select previous / next point |
| Arrow Up / Down | Move by one hardware step (Shift: ten steps) |
| Enter | Type a value for the point or selection |
| Shift + Enter | Type an offset for the whole curve |
| Space | Flatten everything right of the selected point to its clock |
| L | Lock / unlock the selected voltage point (if supported) |
| Ctrl + Z / Ctrl + Y | Undo / redo |
| Ctrl + Enter | Apply |
| Esc | Cancel the current drag |

Apply shared actions to the fan curve too, where they make sense.

Improve on Afterburner:
- A compact hint line under the graph that changes with the held modifier.
- A tooltip while dragging with voltage, clock and offset (or temperature and fan %).
- One undo step per drag, and hit targets larger than the visible points.
- Shortcuts act only when the graph has focus.

Editing never writes to hardware until Apply.

### Tables (fan and V/F)
- No inner scrollbars. Tables expand to full height; the tab's scroll is the only one.
- Compact rows, aligned numerals, clear units, consistent column widths, subtle row
  separators, and hover/selection synced with the graph.
- The V/F **Delta** column updates in real time while editing, always with a sign
  (+45 MHz). Use distinct styles for unchanged, pending and applied. Do not rely on color
  alone.
- Check scrolling and drag performance with the largest V/F point count.

### Buttons and profiles
- Reset buttons must clearly look like buttons: visible border or fill, plus hover, focus
  and disabled states, with sufficient contrast. Apply remains the primary action.
- **Bug:** after saving a profile, the dropdown does not show the typed name when selected.
  Fix the root cause. Test save, select, restart, overwrite, rename/delete if present,
  duplicate names, empty names, long names and non-ASCII characters.

## 3. Tweaks and debloat audit
Review **every** item, including Network & Latency. Produce `docs/tweak-audit.md` with:
name, exact change (registry, service, task, command, package), previous/default value,
supported builds and editions, real benefit and evidence, side effects, revert method,
risk level, and verdict (keep / fix / make opt-in / remove).

Consider at least:
- Desktop and laptop (battery, sleep, thermals); Intel, AMD, NVIDIA; hybrid CPUs
- Home and Pro; managed or domain devices; non-English Windows; multiple users
- Elevated code writing to the wrong user's HKCU
- Anti-cheat, Game Pass, Xbox services, HDR, VR, streaming and capture
- VPN, RDP, Wi-Fi, Bluetooth, printers, webcams, accessibility, WSL and Hyper-V
- Windows updates reverting changes, partial failures, applying twice, revert after reboot
- Debloat: current-user vs provisioned removal, shared dependencies (Store, WebView2,
  runtimes, identity components), and a working reinstall path

Fix clear bugs directly. For tweaks that are placebo, obsolete or harmful, propose removal
with evidence and wait for approval; meanwhile, make harmful ones opt-in with a warning.
The UI must show actual system state, not just what the app last wrote.

## 4. UX and UI
**Goal:** a first-time user understands what each control does, its current state and how
to undo it, without documentation. It should feel like a mature desktop utility, not a
generated template.

Avoid:
- Decorative gradients, glows, oversized hero headers, emoji as icons
- Cards inside cards, everything in a rounded box, large empty areas
- Marketing copy ("Supercharge your PC!") and vague labels ("Optimize", "Boost")
- Fake scores or unmeasured performance claims

Do:
- Define design tokens first (spacing, type scale, color roles, radius) and use them
  everywhere. One accent color; status colors only for status.
- Follow Windows 11 conventions, one icon set, sentence case.
- Give each setting a plain-language one-line description, with risk and restart
  requirements where relevant. Put technical detail behind "Details".
- Use the same patterns for toggles, Apply, Reset, errors and confirmations on every tab.
- Show engine status (running, stopped, paused) and what it is currently doing.
- Confirm only risky or irreversible actions.
- Support keyboard navigation, visible focus, 100–200% display scaling and narrow windows.

Also check for conflicts between modules (Game Engine, Process control, power plans,
tweaks). Define which rule wins, and ensure suspended processes and changed power plans
are restored when a game exits or the engine restarts after a crash.

Before restyling the whole app, redesign one tab and show it to the owner for approval.

## Definition of done
- Builds cleanly; no new test failures; new logic has tests.
- Every requirement above is marked done, not done, or needs hardware testing.
- Before/after screenshots for changed screens, if possible.
- Final report: changes, decisions made, open questions, risks and a manual test checklist.

## Project facts (agent fills this in)
- Stack: WPF (.NET 11, SDK 11.0.101), C#; Spanish-first UI with localization in `src/GearShift/Themes/Strings.{en,es}.xaml`; theme in `Themes/Theme.xaml`. Solution `GearShift.slnx` lists `src/GearShift` and `tests/GearShift.ModeTests` (AuditTests run separately via `dotnet run` from its folder).
- Build / run / test commands: `dotnet build GearShift.slnx -v q`; `dotnet run --project tests/GearShift.ModeTests`; `dotnet run` from `tests/GearShift.AuditTests`.
- UI ↔ engine communication: the engine (`EngineService`) is a separate headless process launched by `EngineLauncher` (named semaphore `Local\GearShiftEngine`). UI and engine do not share objects; they communicate via the settings file `AppDataPaths.UserDirectory/settings.json` plus durable state in `AppDataPaths.SharedDirectory` (marker `gpu-startup-pending.json`, incidents counter, engine status files). The engine is the only component that writes to hardware/GPU.
- GPU libraries and supported vendors: NVAPI (NVIDIA-only) via `GpuControlService`/`NvApi`; DXGI read-only fallback for non-NVIDIA/read-only GPUs. Laptops block manual fan control.
- Settings and profile locations: `AppDataPaths.UserDirectory/settings.json` (installed) or `<app>/settings.json` (portable). GPU profiles in `Settings.GpuProfiles` (each `GpuProfile` has a stable `Id`). GPU startup marker/incidents in `AppDataPaths.SharedDirectory`.