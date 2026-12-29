GearShift 2.7.7 - Optimizer, cleanup and GPU control for Windows 10/11
======================================================================

WHAT IT DOES
------------
Brings together performance and low-latency tweaks, cleanup, memory freeing,
process and startup control, and NVIDIA GPU tuning. Most tweaks save the
previous state so they can be reverted.

The guided setup on Home offers three levels (Daily, Gamer and Enthusiast)
that combine safe tweaks and Debloat cleanup in a single step, with automatic
backups and an option to start the engine when it finishes.

INSTALLATION
------------
The installer copies GearShift to Program Files\GearShift and lets you enable
the background engine and startup with Windows. Configuration lives in
%AppData%\GearShift and backups in %ProgramData%\GearShift.

When uninstalling you can choose:
  * Full Remove: stops the engine, removes startup, restores tweaks that have a
    backup (including fan, clocks and V/F curve) and deletes the configuration.
    If something fails, you can retry or cancel without losing the backups.
  * Keep tweaks: removes the program and stops the engine, but keeps settings
    and backups as they are.

PORTABLE VERSION
----------------
Extract the ZIP to any folder and open GearShift.exe as administrator.
Do not separate the EXE from its DLLs. Configuration is saved in the same
folder and no tasks or resident engine are installed.

REQUIREMENTS
------------
- Windows 10 or 11 (64-bit).
- To control an NVIDIA GPU: a driver with NVAPI and administrator permissions.
- Compatible with GeForce GTX 900, GTX 10, GTX 16 series and RTX: the fan-control
  interface is selected automatically per generation, and features the driver does
  not expose (voltage rails, V/F curve) are skipped with a clear message instead
  of blocking the rest of the settings.
- On laptops, manual fan control is locked for safety.

LICENSE
-------
See the LICENSE file included with the application.

