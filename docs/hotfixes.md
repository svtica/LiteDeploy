# Hotfixes

A hotfix puts one or more files, and writes or deletes registry values, on chosen computers: for
instance the corrected DLL a vendor sends before its next version, or one setting under `HKLM`.
*Tools > Hotfixes...*, or *Hotfixes...* in the menu of the checked (else selected) computers.

LiteDeploy keeps what it replaced on each computer, so a hotfix can be undone. It never restarts a
computer.

## The folder

One folder per hotfix, in `LiteDeploy\hotfixes` of the shared folder of the team (*App > Options*;
elsewhere: `SharedHotfixesFolder` in `settings.xml`). The name of the folder is the `id` of the hotfix:

```
LiteDeploy\hotfixes\
  example-client-fix\
    hotfix.json
    example.dll
```

**Permissions: write access for the IT administrators only.** What is in this folder runs, in the
end, as SYSTEM on the computers. Everyone who can read it can read the manifests: **never put a
password, a key or a token in a manifest** (a value whose name looks like one is refused).

*New hotfix...* writes the folder for one file and/or one registry value: it computes the SHA256 and
reads the publisher and the version of the file. For more, complete `hotfix.json` by hand.

## hotfix.json

Fictitious values:

```json
{
  "id": "example-client-fix",
  "title": "Example client: corrected library",
  "description": "Library sent by the vendor, until version 5.3.",
  "services": ["ExampleClientService"],
  "files": [
    {
      "source": "example.dll",
      "destination": "%ProgramFiles%\\Contoso\\Example Client\\example.dll",
      "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
      "publisher": "Contoso Ltd.",
      "expectedVersions": ["5.2.0.1", "5.2.0.4"]
    }
  ],
  "registry": [
    { "key": "HKLM\\SOFTWARE\\Contoso\\Example", "name": "CacheSize", "type": "dword", "data": 64 },
    { "key": "HKLM\\SOFTWARE\\Contoso\\Example", "view": 32, "name": "OldSetting", "delete": true }
  ]
}
```

| Member | |
|---|---|
| `id` | name of the folder: letters, digits, `.` `-` `_`, 64 characters at most |
| `title`, `description` | shown in LiteDeploy; the description is optional |
| `services` | names (not display names) of the services stopped in this order before the change and restarted after it, also after a failure. Only the ones that were running are restarted; the running services that depend on them are stopped and restarted too. Services Windows or LiteDeploy needs are refused |
| `files[].source` | name of a file next to `hotfix.json` |
| `files[].destination` | full local path; `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%` and `%windir%` are accepted at the start |
| `files[].sha256` | SHA256 of the source |
| `files[].publisher` | organization (`O=`) of the signature; required for a program file (`exe`, `dll`, `sys`, `ocx`, or any file that is a program), whose signature must be valid |
| `files[].expectedVersions` | versions of the present file that may be replaced; absent: any version |
| `files[].createIfMissing` | `true`: also put the file where there is none; absent: a computer without the file is *not applicable* (it does not have the product) |
| `registry[].key` | `HKLM\...`; `SAM`, `SECURITY` and the start-up configuration are refused |
| `registry[].view` | `64` (default) or `32` |
| `registry[].name` | name of the value; empty: the default value of the key |
| `registry[].type`, `data` | `string`, `expandString`, `dword`, `qword` (decimal, or `"0x..."`), `multiString` (array of texts) |
| `registry[].delete` | `true`: the value is deleted (without `type` nor `data`) |

An unknown member is an error: a typing mistake never changes what is done. Network paths, `..`,
streams, device names, short names (`~1`), links on the way of the file and the folder of LiteDeploy
in `%windir%` are refused.

## A test computer first, then waves

1. Check one test computer in the grid, open *Hotfixes...*, choose the hotfix, *Apply...*. The question
   shows everything that will be changed.
2. Check the product on this computer (and restart it when the state is *Restart needed*).
3. Add computers (check them in the grid, then *Hotfixes...* again), and apply to a part of them at a
   time: only the checked rows of the window are done. *Check those not applied* prepares the next wave.

Applying to more than 5 computers while the hotfix is not applied on any computer asks one more
question. A manifest changed since its test counts as a new hotfix.

*Stop* lets the computers in progress finish and does not start the others. The servers need
*Include servers*, as for the software updates. Pause and *outside business hours only* are for the
software updates: they do not hold back a hotfix, which is only applied by hand.

| State | |
|---|---|
| Applied | every file and value is the one of the hotfix |
| Not applied | it can be applied |
| Not applicable | a file does not exist, or its version is not an expected one: nothing is changed |
| Restart needed | a file in use is replaced (or put back) at the next restart of Windows; a shutdown with fast startup is not a restart |
| Changed since | a file or value is not the one of the hotfix any more, nor the previous one (product updated?) |
| Error | see the last result |

*Read the state* changes nothing. The states are kept in `%LOCALAPPDATA%\LiteDeploy\hotfixes.xml`.

## What happens on the computer

1. LiteDeploy copies the manifest, exactly as it was shown, and the files to
   `%windir%\LiteDeploy\work\Hotfix\<id>` (`ADMIN$`), and starts the worker as SYSTEM with the SHA256 of
   the manifest.
2. The worker checks this SHA256, then the SHA256 and the signature of each file, before any change.
3. The present files and values are saved in `%windir%\LiteDeploy\hotfixes\<id>` (SYSTEM and
   administrators only).
4. The services are stopped, the files replaced (they keep their permissions), the values written, the
   services started again. **If a step fails, or if a service does not start any more, what was changed
   is put back.**

*Undo...* puts the saved files and values back, only when the present ones are still those of the hotfix.
Otherwise nothing is changed and the message says which one changed. A replacement that still waits for a
restart is cancelled.

## A product that protects itself

Some products, security software above all, block the replacement of their files, even by SYSTEM. The
result is then *Access denied (protected by its permissions or by the product)* and nothing is changed.
Ask the vendor for its supported procedure (its console, its own update package). Do not disable the
protection through a manifest, and never write its password there.
