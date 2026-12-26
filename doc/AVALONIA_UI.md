# Bulk Crap Uninstaller — Avalonia Fluent (dark) UI

This repository contains a second frontend for Bulk Crap Uninstaller built with **Avalonia 11** in
**C# / XAML**, styled with Avalonia's **Fluent** theme in **dark** mode. It is a UI conversion: the
WinForms project (`source/BulkCrapUninstaller`) is kept as-is, and the non-UI logic is shared, so all
uninstall, junk removal, detection, filtering, settings, ratings, updates and tracking features are
retained.

## Project layout

| Path | Purpose |
| --- | --- |
| `source/BulkCrapUninstaller.Avalonia/` | New Avalonia frontend (assembly name `BCUninstaller`, output in `bin/<Config>/Avalonia/`) |
| `source/BulkCrapUninstaller/` | Original WinForms frontend (unchanged except `ClipboardCopyItem.cs` & settings/resource files reused by link) |
| `source/UninstallTools/` | Shared business logic (discovery, filtering, junk scanning, uninstall engine, startup manager, …) |

The Avalonia project shares code with the original app instead of duplicating it:

* **Linked unchanged:** `Properties/Settings.*`, `Properties/Localisable.*` (all translations are embedded as
  satellite resources), `CultureConfigurator`, `NBugConfigurator`, `CertificateCache`,
  `UninstallerListPostProcesser`, `UninstallerRatingManager`, `LocalizedX509Certificate`,
  `StartupArgumentTools`, `UsageManager`, `DatabaseStatSender`, `EventHook`, `AppPropertiesGatherer`,
  `ClipboardCopyItem`, `UninstallerListDoubleClickAction`.
* **Reused from `UninstallTools` / `KlocTools`:** application factories, `UninstallList`/`Filter`/`FilterCondition`,
  `JunkManager`, `UninstallManager`, `BulkUninstallTask`, `StartupManager`, `StoreAppFactory`, registry/path/process
  helpers, `SysRestore`, `SleepControls`, `DismTools`, etc.
* **Reimplemented in Avalonia (UI layer only):** main window, application table, tree map, filter editor, advanced
  uninstall-list editor, properties sidebar, settings window, uninstall progress window, junk removal window,
  begin-uninstall wizard, first-start wizard, startup manager, properties window, about window, debug window,
  target window, advanced clipboard copy, message/input/loading/rating/news/feedback/process-waiter dialogs,
  and the files that wire UI dialogs into the existing flows (`AppUninstallerService`, `MessageBoxes`,
  `UpdateService`, `OnlineSearchService`, `RatingService`, `SystemRestoreService`, `UrlOpener`).

### Small changes to shared projects

* `UninstallTools.csproj` — `COMReference` (Scripting) is only used with full MSBuild. When building with the
  .NET SDK (`dotnet build`), a late-bound shim (`Factory/InfoAdders/ScriptingComShim.cs`, same runtime behavior)
  is compiled instead, and `InternalsVisibleTo BCUninstaller` lets the Avalonia frontend reuse filter helper internals.
  No functional changes.
* `BulkCrapUninstaller.sln` — the new project was added.

## Building and running

Requirements: Windows 10/11 x64/ARM64, .NET SDK (tested with the .NET 11 SDK via `dotnet build`; .NET 8+ SDK works
with MSBuild/Visual Studio as before).

```powershell
# Build the Avalonia frontend
dotnet build source\BulkCrapUninstaller.Avalonia\BulkCrapUninstaller.Avalonia.csproj -c Release

# Run it
bin\Release\Avalonia\BCUninstaller.exe
```

The WinForms frontend is still built the same way as before (`BulkCrapUninstaller.csproj`), and the solution
contains both frontends.

## Feature parity

Everything the original main window offers is present in the Avalonia frontend:

* **Application list:** sortable columns, grouping, checkbox selection mode, icons, color highlighting
  (verified/unverified/invalid/unregistered/special + color-blind palette), user ratings (stars + rating popup),
  custom notes, column chooser / reordering / reset widths, persisted column state, persisted sorting.
* **Filtering:** search box (comparison methods + target properties + invert), basic filter checkboxes
  (Microsoft, Store apps, Windows features, updates, system components, protected, tweaks, orphans, highlighting),
  **Advanced filtering** with Uninstall Lists (`.bcul` open/save/save-as-default/delete-default, filters & conditions
  editor, include/exclude selected, import, "back to basic filters").
* **Storage map:** squarified treemap with click/Ctrl-click selection, hover info in the status bar, right-click
  context menu, show/hide toggle.
* **Quick filters:** Default, Basic, System components, Everything, Auto-start, Web browsers, Tweaks, Unregistered,
  Updates, Invalid, Windows Features, Store Apps, Search.
* **Operations:** Uninstall, Uninstall quietly, Modify, Properties, Uninstall manually, MsiExec install/uninstall/quiet,
  Rename, Disable autostart, Delete registry key, Create registry backup, Open in Regedit, Take ownership,
  Run executable (context menu), Target window (pick by window / file / folder), Uninstall from directory,
  Clean up "Program Files", Export to XML, batch uninstall script, PowerShell Store app script, copy to clipboard
  (advanced pattern, full info, name, GUID, registry path, uninstall string), open install/uninstaller/source location,
  open web page, online search providers, rate, edit custom note, self-uninstall, Startup Manager.
* **Tools/Help:** Program Files cleanup, disk cleanup, install .NET 3.5 feature, restore point, Programs and Features,
  System Recovery, settings, help, setup wizard, update check, feedback, reset settings, about, debug window.
* **Dialogs:** Begin uninstall wizard (related apps → confirmation with intelligent sort → close running apps →
  uninstallation settings → final summary), uninstall progress window (live status per item, run/skip/terminate/
  manual uninstall, properties, open folder, retry failed quiet as loud, sleep when done), junk removal window
  (confidence filtering/selection, details, open, copy, export, low-confidence confirmations, backup prompt flow),
  settings window (all seven tabs), first-start wizard with Fluent icons, startup manager, properties window with
  Overview / Uninstaller information / Registry / Certificate tabs.
* **Hotkeys:** F5, Ctrl+O, Ctrl+F / F3, Delete, Ctrl+Delete, Ctrl+Shift+Delete, Enter, Ctrl+C, Ctrl+B, Ctrl+R, Ctrl+P,
  F2, letter quick-select, context-menu key.
* **Persistence & localization:** the same `BCUninstaller.settings` file (PortableSettingsProvider), same translation
  resources for localized strings and unchanged messages.

## Intentional UI differences

* The application table is a custom, virtualized Avalonia table instead of ObjectListView. Column widths are reset
  from the header context menu ("Auto-resize all columns"); dragging column borders to resize is not implemented.
* The color legend is shown in the sidebar under the filter options. When the settings sidebar is hidden it becomes a
  compact overlay at the bottom-right of the list area that can be dragged anywhere over the list (clamped to the list
  area so it cannot get lost) and dismissed with the ✕ button (re-enable via View → Show color legend).
* "Use system theme" keeps its setting/toggle, but the Avalonia frontend is deliberately dark Fluent all the time.
* The target dialog picks a window by clicking it after starting the picker (no hover-highlight overlay).
* The `UninstallerAutomatizer` helper executable and `BCU-console` are unchanged (separate helper/console tools).
