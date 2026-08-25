# Botkiller

Botkiller is a defensive WPF administrative tool for authorized Windows 11 systems. The application scans persistence mechanisms, auto-start services, and driver indicators, presents findings with risk scoring, and follows a cautious default workflow: scan, preview, backup, explicit confirmation, then reversible change.

## Architecture

- `Botkiller.App`: WPF application for .NET Framework 4.7 with MVVM.
- `Models`: shared result, review, and backup models.
- `Services`: scanners, service administration, backup/rollback, forced-change policy, and driver/rootkit heuristics.
- `Helpers`: P/Invoke, PE inspection, hashing, path handling, and event log helpers.
- `Views` / `ViewModels`: WPF UI, orchestration, and review dialog flow.

## Build

Visual Studio 2022 can open the solution directly. The project also references `Microsoft.NETFramework.ReferenceAssemblies.net47` so it can build on hosts that do not have the local .NET Framework 4.7 developer pack installed.

## Runtime And Safety Model

- The application manifest requires administrator rights.
- `Dry-Run / Preview Only` is enabled by default.
- A fresh backup is always created before changes are applied.
- Service level `High` requires a second confirmation.
- Before the final apply step, a dedicated review dialog lets the operator deselect individual entries so they are not removed or disabled.
- The same review dialog can explicitly force individual notify-only entries for supported types.
- Forced notify-only changes display a destructive warning because they can damage, break, or destroy the Windows installation.
- A Windows protection whitelist blocks protected Windows components even when force is requested.
- Changes are restorable through the generated backup manifest.
- Service deletion, driver file deletion, driver installation, kernel manipulation, and stealth behavior are explicitly not implemented.

## Supported Scan Areas

The UI currently covers at least these areas:

- Startup folders for the current user and all users.
- Registry `Run`, `RunOnce`, `WOW6432 Run`, and `WOW6432 RunOnce`.
- `Policies\Explorer\Run`.
- `Terminal Server\Install\...\Run` and `RunOnce`.
- `StartupApproved`, including `StartupTask` state.
- Scheduled tasks, including hidden tasks and logon/boot triggers.
- Auto-start services, delayed auto-start services, and driver services.
- `Winlogon` (`Shell`, `Userinit`, `Notify`).
- `AppInit DLLs`.
- `IFEO Debugger`.
- `SilentProcessExit MonitorProcess`.
- WMI permanent event subscriptions.
- `Active Setup`.
- `BootExecute`.
- `Preview Handlers`.
- `Namespace Extensions`.
- `Explorer Verb Handlers`.
- `Browser Helper Objects`.
- `Shell Extensions\Approved`.
- `Explorer Bars`.
- `Context Menu Handlers`.
- `Icon Overlay Handlers`.
- `Copy Hook Handlers`.
- `Property Sheet Handlers`.
- `DragDrop Handlers`.
- `Column Handlers`.
- `ShellExecuteHooks`.
- `SharedTaskScheduler`.
- `Shell Service Object Delay Load`.
- Group Policy logon/startup scripts and `UserInitMprLogonScript`.
- LSA `Authentication Packages`, `Security Packages`, and `Notification Packages`.
- Print monitors and port monitors.
- Network providers.
- Winsock catalogs.
- Legacy `RunServices`, `RunServicesOnce`, and `Windows\Load` values.

The rootkit / driver inspection additionally covers:

- loaded drivers and driver services.
- registry / WMI / SCM / loaded-module correlation.
- signature verification via `WinVerifyTrust`.
- SHA-256 hashes.
- PE header and section anomalies.
- highlighting of boot-start drivers.
- minifilter / altitude checks.
- read-only inspection of `SystemStartOptions` and relevant `CI` configuration.
- relevant event logs (Code Integrity, System, Defender).
- WMI orphan bindings and orphaned task files.

## New In This Build

- Additional scans for loaded `HKEY_USERS` hives for per-user `Run`, `RunOnce`, `Policies\Explorer\Run`, `StartupApproved`, `UserInitMprLogonScript`, and legacy Windows load values.
- Filesystem-based detection of Group Policy script artifacts under `System32\GroupPolicy\...\Scripts`.
- Refined heuristics for network paths, user-writable paths, system-like file names outside Windows, encoded/download indicators, and system-wide contexts pointing into user-profile paths.
- Embedded live log view directly in the main window in addition to opening the log file through the shell.
- Additional persistence coverage for `Command Processor\AutoRun`, nested `RunOnceEx` branches, and `AppCertDlls` in Session Manager.
- Additional defensive coverage for `Browser Helper Objects` as well as `Terminal Server Install\Run` and `RunOnce`.
- Additional COM / Explorer coverage for `Shell Extensions\Approved` and `Explorer Bars`.
- Refined Explorer / COM heuristics: `LocalServer32` is considered during CLSID resolution, and Microsoft-signed shell extensions in Windows and program directories are scored more defensively.
- Additional Explorer / shell coverage for `Copy Hook Handlers` and `Property Sheet Handlers`.
- More explicit trust / discount rules for valid signed Microsoft, OneDrive, and well-known shell extensions in common system and program paths.
- Additional Explorer / shell coverage for `DragDrop Handlers` and `Column Handlers`.
- Explorer / COM whitelist logic is now split into explicit vendor rules for Microsoft, OneDrive, Dropbox, Box, Google Drive, Tortoise, and Adobe.
- Additional Explorer / shell coverage for `Preview Handlers` and `Namespace Extensions`.
- Diagnostic logging now records when an Explorer / COM whitelist rule reduces a finding's risk score.
- Additional Explorer / shell coverage for COM-based `Explorer Verb Handlers` via `DelegateExecute`, `ExplorerCommandHandler`, and `CommandStateHandler`.
- `Explorer Verb Handlers` now also resolve `SubCommands` through the Explorer `CommandStore` and indirect `ExtendedSubCommandsKey` chains.
- Additional verb-handler heuristics highlight unusual CLSID server paths and suspicious `DelegateExecute` configurations with risky command fallbacks.
- Additional Explorer / shell coverage for `Context Menu Handlers` and `Icon Overlay Handlers`.
- A pre-apply review dialog now lets the operator deselect individual entries before the final apply step.
- The same review dialog can force individual notify-only entries for supported reversible item types, but only after an explicit destructive warning.
- A Windows protection whitelist prevents protected Windows components from being removed or disabled even when force is requested.
- Backup / restore now also covers recursive registry subkey snapshots for supported force-deleted notify-only registry trees.

## Changeable Versus Scan-Only Areas

Botkiller only changes mechanisms automatically when they are reversible in user mode with reasonable risk:

- supported automatic changes: startup folders, registry-based run / run-once / legacy run values, `StartupApproved`, scheduled tasks, and optional services subject to protection-list and dependency checks.
- scan-only or intentionally not automatically changed: `Winlogon Shell/Userinit/Notify`, `AppInit DLLs`, `Preview Handlers`, `Namespace Extensions`, `Explorer Verb Handlers`, `Browser Helper Objects`, `Shell Extensions Approved`, `Explorer Bars`, `Context Menu Handlers`, `Icon Overlay Handlers`, `Copy Hook Handlers`, `Property Sheet Handlers`, `DragDrop Handlers`, `Column Handlers`, WMI permanent subscriptions, `BootExecute`, `Active Setup`, LSA packages, print / port monitors, network providers, Winsock catalogs, driver services, and rootkit heuristics.

These areas stay scan-only by default because automated user-mode changes there can destabilize Windows logon, the shell, authentication, networking, or printing paths, or produce false positives without deeper context.

For a constrained subset of reversible notify-only items, the review dialog can still force an individual remove / disable action. That path is intentionally guarded by a destructive warning and by a Windows protection whitelist that blocks protected Microsoft and Windows components even when force is requested.

## Backup And Restore

Backups are stored under `%ProgramData%\Botkiller\Backups\<timestamp>` and include:

- a JSON manifest with metadata and change objects.
- backups of copied startup files.
- exported task XML files.
- stored service start modes and delayed-auto-start state.
- serialized registry values.
- recursive registry subkey snapshots for supported forced removals.
- an optional attempt to create a Windows restore point.

## Notes

- Rootkit results are heuristics, not absolute proof.
- Not every legitimate third-party component is malicious; findings still require administrative review.
- Some Windows 11 configurations expose only partial WMI, event log, or task data. Those cases are logged and not handled aggressively.

## Building

Visual Studio restores the packages listed in `packages.config` and builds the
project unaided. The Eziriz .NET Reactor SDK is no longer required.

Without Visual Studio:

```bash
LicenseKit/tools/fetch-bouncycastle.sh packages
LicenseKit/tools/build-net-framework.sh "Botkiller.App/Botkiller.App.csproj"
```

That script exists because the dotnet CLI does not import the XAML build
targets for a legacy WPF project on its own. The CLI additionally wants a
`System.Web` reference that Visual Studio resolves by itself, so it is not
carried in the project file.

## Licensing

Botkiller has a **7-day free trial**. It starts on first run — no registration,
no account, no network connection needed. While it runs, the remaining days
appear in the window title. When the trial ends, the program asks for a licence
key and will not start without one.

- **Buy a licence:** <https://decipher2k.com/Tools/security/botkiller/>
- A key is issued to one email address and covers up to three machines.
  Activate with the same address you bought it with — the key on its own is not
  enough.
- After activation the program runs offline. It revalidates in the background
  and keeps working for weeks if the licence server cannot be reached, so a
  connection problem never locks you out.

The same operations are available from the command line:

```bash
Botkiller.exe --activate <KEY> --email <ADDRESS>
Botkiller.exe --license-status
Botkiller.exe --deactivate          # release this machine's slot
```

On a machine with no internet access, add `--offline-challenge` to the activate
command and it prints a code instead of contacting the server. Send that code
to <info@bitgrund.de> and paste the response back with `--offline-activate
<RESPONSE>`. The same flow sits behind the "Offline activation" link in the
dialog.

The trial record is signed with an HMAC and kept in two places, so deleting the
configuration folder or winding the clock back does not grant a second trial.
To be plain about it: this deters casual reuse. It is not copy protection.

The code in `Botkiller.App/licensing` is vendored from LicenseKit — change it
there and re-vendor, not here.
