# Tidy11 module

*[Version française](Tidy11.fr.md)*

`modules/Tidy11.ps1` keeps Windows 11 workstations free of Copilot, Recall and the other consumer
features an organization does not want. It carries the baseline of the
[Tidy11](https://github.com/svtica/Tidy11) project (same keys as its GUI presets and its Intune
remediation), checked against Windows 11 24H2 (build 26100), 25H2 (26200), 26H2 (26300) and
26H1 (28000).

The baseline is inside the module: nothing to put in the shared installer cache, nothing to
download. Like every shipped module, it is signed with the release and run as SYSTEM by the worker
(see [modules.md](../modules.md)).

## What it does

| Action | |
|---|---|
| *Check* | Compares the machine policies (HKLM), the services, the user values of the users logged on, the packages to remove and the Recall feature with the selected settings. `uptodate` when everything matches; `outdated` with the number of differences and the first ones (`AllowTelemetry`, `user:BingSearchEnabled`, `service:DiagTrack`, `package:Microsoft.BingNews`...). |
| *Update* | Applies the selected settings: HKLM, every loaded user hive, the Default profile (new profiles), services, scheduled tasks, package removal, Recall feature. Then checks again: `uptodate`, or `error` with what still differs. Exit code 3010 when the Recall feature asks for a restart. |
| *Install* | Not offered: there is nothing to install. |

No process is closed and the computer is never restarted. Some changes take effect after a
restart (Recall, agent policies) or at the next sign-in (taskbar, context menu).

Servers are refused by the worker unless *Include servers* is checked, like any module; the
baseline is meant for workstations.

## Presets and settings

Every setting is `preset` (the answer of `Preset`, the default), `yes` (applied) or `no` (left alone:
the module does not touch it). Each description says what `yes` does. `Mode` and `Preset` are lists.
The value `default` of version 1.0.48 is still read as `preset`.

| Preset | Settings on |
|---|---|
| `Safe` (default) | Every setting except package removal. Meant for corporate workstations: Xbox services and Game DVR included |
| `Full` | Every setting, package removal included (`RemoveAIPackages`, `RemoveConsumerApps`) |
| `AIOnly` | `RemoveCopilotApp`, `PaintAI`, `NotepadAI`, `EdgeAI`, `OfficeCopilot` |

| Parameter | Safe | Full | AIOnly | Effect |
|---|---|---|---|---|
| `Mode` | | | | `Apply` (default) or `Revert` (see *Revert*) |
| `Preset` | | | | `Safe`, `Full` or `AIOnly` |
| `RemoveCopilotApp` | yes | yes | yes | Microsoft policy `RemoveMicrosoftCopilotApp` (machine and user): one-time uninstall of the Copilot app where the user did not install it and has not started it recently (25H2 with the April 2026 update, 26H1, 26H2). Pro, Enterprise, Education |
| `PaintAI` | yes | yes | yes | Paint: Cocreator, Image Creator, generative fill and erase, background removal |
| `NotepadAI` | yes | yes | yes | Notepad: `WindowsNotepad\DisableAIFeatures` (Notepad 11.2503 or later) |
| `EdgeAI` | yes | yes | yes | Edge: `EdgeCopilotEnabled=0`, sidebar, page context, Compose, AI history search, AI themes, built-in AI APIs, Microsoft 365 Copilot Chat icon, browsing with Copilot, Cowork actions |
| `OfficeCopilot` | yes | yes | yes | Microsoft 365 apps: machine policy `disablecopilot`, per-user toggles of Word, Excel, PowerPoint, OneNote and Outlook |
| `Telemetry` | yes | yes | no | Lowest telemetry level of the edition (0 Enterprise/Education, 1 Pro, 2 Home), device name not sent, `DiagTrack` and `dmwappushservice` disabled, Application Experience, Autochk, CEIP, DiskDiagnostic and Feedback tasks disabled, feedback requests off, app launch tracking off, app dependency inventory off (26H2) |
| `ErrorReporting` | yes | yes | no | Windows Error Reporting disabled (policy and its tasks) |
| `Ads` | yes | yes | no | Spotlight, suggestions and silently installed apps, consumer content and account notifications, advertising ID, tailored experiences, Start recommendations, Get Started app (26H2) |
| `ActivityHistory` | yes | yes | no | Activity history neither collected nor uploaded |
| `Location` | yes | yes | no | Location services disabled (`lfsvc` too). The automatic time zone stops working |
| `Widgets` | yes | yes | no | Widgets (news and interests) disabled, board and lock screen included |
| `WebSearch` | yes | yes | no | No Bing results nor suggestions in the Start search |
| `ContextMenu` | yes | yes | no | Full (classic) right-click menu of File Explorer, per user |
| `EdgeTweaks` | yes | yes | no | Edge: no first-run pages, no startup boost, no background mode |
| `OfficeTelemetry` | yes | yes | no | Telemetry of the Microsoft 365 apps off. The connected experiences (co-authoring, Designer...) are kept, unlike the Tidy11 GUI |
| `Xbox` | yes | yes | no | `XblAuthManager`, `XblGameSave`, `XboxNetApiSvc` disabled. `XboxGipSvc` is left alone: other game controllers and some USB devices use it |
| `GameDVR` | yes | yes | no | Game Bar recording off (machine policy, user settings) |
| `StartupDelay` | yes | yes | no | Startup apps open right after sign-in: no delay, no wait for an idle computer (`StartupDelayInMSec=0`, `WaitForIdleState=0`, per user). Not officially documented by Microsoft |
| `RemoveAIPackages` | no | yes | no | Uninstalls `Microsoft.Copilot`, `Microsoft.Windows.Ai.Copilot.Provider`, `Microsoft.MicrosoftOfficeHub` (the Microsoft 365 Copilot app) and disables the `Recall` optional feature |
| `RemoveConsumerApps` | no | yes | no | Uninstalls Bing News, Bing Weather, Bing Search, Solitaire Collection, Clipchamp, personal Teams (`MicrosoftTeams`; Teams for work, `MSTeams`, is kept), Get Help, Tips, Feedback Hub, Xbox apps, Movies & TV, Mixed Reality Portal, Skype, Cortana |
| `ExtraPackages` | empty | empty | empty | Other packages to uninstall (see *Package removal*); does not follow the preset |

Always applied, whatever the preset: Windows Copilot (policy, taskbar button, *Ask Copilot* in
File Explorer), in-app browsing and Cowork actions of the Copilot desktop app (version 152 or
later), Recall (data analysis, snapshots, export), Click to Do, the Settings agent, agent
workspaces, agent connectors and remote agent connectors (enum policies, `2` = force disable),
generative AI access of apps and system AI models, the Microsoft 365 Copilot setup screen at
sign-in (26H2), typing and inking data.

Not included (Tidy11 GUI only): Microsoft account blocks, taskbar layout, firewall blocks, classic
apps.

## Package removal

- Packages are removed for every user (`Remove-AppxPackage -AllUsers`) and from the provisioned
  packages (`Remove-AppxProvisionedPackage`), so new profiles do not get them back.
- *Check* reports `outdated` while one of them is installed or provisioned again (reinstalled
  from the Store, brought back by a feature update): the next *Update* removes it again.
- Framework packages and packages Windows marks as non-removable are never touched.
- `ExtraPackages`: package names (the `Name` of `Get-AppxPackage`) separated by `;`, at least 4
  characters, letters, digits, `.`, `-` and `_`; a `*` at the end matches the start of the name.
  Example: `Contoso.ExampleGame;Fabrikam.Example*`. A name that could match a protected package is
  refused and the module reports an error without changing anything: Store, App Installer (winget),
  frameworks (`Microsoft.VCLibs*`, `Microsoft.UI.Xaml*`, `Microsoft.NET.*`,
  `Microsoft.WindowsAppRuntime*`), Teams for work (`MSTeams`), Edge, sign-in and system packages
  (`Microsoft.Windows.*`, `MicrosoftWindows.*`, `windows.*`...).
- Find the name of a package on a test computer:
  ```powershell
  Get-AppxPackage -AllUsers | Sort-Object Name | Select-Object Name, Version, NonRemovable
  ```
- The Recall optional feature is disabled with `Disable-WindowsOptionalFeature`; when Windows asks
  for a restart, the module reports it and exits with 3010.
- **Not reversible by the module**: `Revert` never reinstalls a package. Reinstall it from the
  Microsoft Store or with winget, or enable the Recall feature again in *Optional features*.

## Users and profiles

- Machine values apply at once to every user.
- User values go to the hives loaded during the run (users logged on) and to the Default profile
  (new profiles). A profile that is not loaded gets them at a later run, while its user is logged
  on. *Check* reads the loaded hives only.
- Values written under the user policies by Tidy11 1.0 for the agent policies (which exist for the
  machine only) are removed.

## Editions and Windows versions

- Microsoft documents the Settings agent and agent policies for Enterprise and Education; Pro may
  ignore them. Every other setting applies to Pro.
- `RemoveMicrosoftCopilotApp` needs 25H2 with the April 2026 update, 26H1 or 26H2; earlier builds ignore
  it (the `RemoveAIPackages` setting removes the app anyway).
- 26H2 shares the code of 24H2 and 25H2 and is switched on by an enablement package; its new policies
  are written on every build, earlier ones ignore them.
- 26H1 ships only on new hardware platforms; the keys are the same as on 24H2 and 25H2. The message
  of *Check* gives the build and the edition of each computer.

## Revert

`Mode=Revert`: *Check* says `outdated` while values of the selected settings are left; *Update*
removes the machine and user values, sets the services back to their Windows start type
(`DiagTrack` automatic, the others manual), enables the tasks again and deletes the class key of
the classic context menu. Packages are not reinstalled.

A setting changed from `yes` to `no` is left as it is on the computers: the module never removes
what it no longer manages (a GPO may set the same value). To remove it, run *Update checked* with
`Mode=Revert`, then again with `Mode=Apply` and the new values; or use *REVERT* of the Tidy11 GUI
for that category on one computer.

## Rolling out

1. *Software catalog...* > *Add module* > `Tidy11`, then *Parameters...* (one row: the module has
   no instances, the same values apply to every computer it runs on).
2. Start with `Preset=Safe`. Run *Check* on one or two test computers: the message lists what
   differs.
3. *Update checked* on those computers; sign out and in (or restart), check that the usual
   applications still work (Microsoft 365, Teams, Edge, line-of-business applications).
4. Add `module:Tidy11` to the profile of the scheduled updates: a computer that drifts after a
   feature update is fixed at the next run.
5. `Full` or `ExtraPackages`: same steps, on a test computer first; package removal is not undone
   by `Revert`.

## Troubleshooting

| Message | Meaning |
|---|---|
| `Parameter ExtraPackages: '...' is refused, it can match protected packages` | A name or a pattern of `ExtraPackages` overlaps a protected package: use the exact name of the package to remove |
| `Parameter ...: '...' is not preset, yes or no` | Value typed by hand in the settings: choose one from the list |
| `Baseline applied, but N setting(s) still differ` | A value could not be written (policy enforced by a GPO with other values, Tamper Protection, a package in use): the list names them; a GPO wins at its next refresh |
| `package:<Name>` after an *Update* | The package could not be removed for every user (signed-in user using it, package marked as part of Windows); the warning gives the reason |
| `Default profile not loaded` | The Default profile hive is in use or missing; new profiles will not get the user values until a later run |
