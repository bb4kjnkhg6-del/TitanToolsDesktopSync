# TitanTools Desktop Sync

**Find a guild crafter sooner.** Keep the Titan Profession Hub up to date from your TitanTools save. Once you pair your PC, the app quietly checks for fresh recipes so guild members can see who can craft what.

## Download

- [Latest Windows release](https://github.com/bb4kjnkhg6-del/TitanToolsDesktopSync/releases/latest)
- [Profession Hub and device requests](https://forever.titan-guild.com.au/#profession-sync)

The app uses the .NET Framework that ships with Windows 10 22H2 and Windows 11. It does not need Node, PowerShell modules, browser extensions, an administrator account, or a running browser. Windows and Task Scheduler must allow you to run desktop apps and create a task for your own account. The build is tested on Windows 11 x64. Other Windows versions and architectures have not been tested on real hardware.

The first release is unsigned. Windows may show an unknown publisher warning. The release publishes a SHA-256 checksum so you can check the file you received. If your computer blocks unsigned software, leave that protection in place.

## Get started

1. Sign in to the Tracker with the Discord account you use in Titan. Open **Profession Hub → Desktop sync** and request a device key. Wait for the guild owner to approve it, then return to collect it.
2. Run **TitanToolsDesktopSync.exe**. Select the TitanTools save and character. **Browse** if your WoW install is somewhere else. Select the file called TitanTools.lua inside your WoW account’s SavedVariables folder.
3. Paste the key into the app and choose **Pair and enable**. The key is shown once. Keep it private and out of screenshots or support requests.
4. Check the first report. WoW writes the file on logout, exit or /reload. The app checks every five minutes while you’re signed in to Windows, including with its window closed.

## Start, pause or stop

- **Opt in.** Launching the app opens setup. Enter an approved key and choose **Pair and enable** to turn on automatic sync.
- **Close the window.** Your current automatic sync setting stays in effect. If sync is on, Windows keeps running the five-minute check while you are signed in.
- **Pause or resume.** Open the app and select **Pause / resume**. The status line tells you whether automatic sync is paused or on. You can leave it paused indefinitely, including after closing the app. **Sync now** is available for a manual upload.
- **Disconnect permanently.** Ask the guild owner to revoke the device key. To remove the local app, pause sync, remove the TitanTools Profession Sync task in Windows Task Scheduler, and remove the TitanToolsRecipeSync folder from your local app data.

Existing users of the PowerShell setup can choose **Install quiet background sync** to retain their existing device key and switch to the native background app.

## Data and controls

Once paired, **This PC is already paired** appears by the empty key field. Open the installed app by pasting %LOCALAPPDATA%\TitanToolsRecipeSync into File Explorer and running **TitanToolsDesktopSync.exe**. The status line shows whether automatic sync is on or paused. **Last sync report** shows the most recent upload or error. The upload time can stay the same when Windows checks and finds no new recipe data.

Only the character names, profession IDs and recipe IDs needed by the directory are uploaded to the Tracker over HTTPS. The app reads the local file as data and does not execute Lua. It does not collect analytics. Windows encrypts the stored key for your Windows user. The guild owner can revoke it.

The Tracker saves new and additive lists. It reports unmatched or ambiguous characters and holds proposed removals for the guild owner. If a character is unmatched, check their roster entry with an officer. Unchanged files are skipped.

Keys requested by members can update only characters linked to the requesting Tracker account. The app sends the selected character’s recipes by default. For an owner-managed guild collector, select **Include guild reports** during pairing to submit other cached guild lists. Use a separate key for each device you authorise.

## Build and verify

On Windows, run Build.ps1 from this repository. Add the -Verify switch to compile and run the offline checks. Building uses the system Windows .NET Framework compiler. The app binaries are separate from the test binary.

If you find a security issue, use [private vulnerability reporting](https://github.com/bb4kjnkhg6-del/TitanToolsDesktopSync/security/advisories/new) if available. Keep real SavedVariables, device keys and guild data out of issues.
