# AM Update: design decisions

The agreed brief and phased plan is kept outside the repository. This file records the decisions made while building it. Update it whenever a decision changes.

## Agreed before phase 1 (27 December 2026)

**Name and repository.** AM Update, in `afzalmussa/am-update`.

**Every program and every driver is listed.** Anything that can't be checked says so. The app never says everything is up to date while something wasn't checked.

**Where versions come from.** Programs: winget, then AM Update's own list (phase 3). Drivers: Windows Update, then the PC maker's and graphics card maker's own tools. The app itself never searches the web for a download.

**Never installed by AM Update.** BIOS and firmware, drivers for the disk the PC starts from, and anything from a third-party driver site.

**Free and Pro.** Free: the full check, and app updates one at a time. Pro: driver updates, updating everything in one go, a weekly check, a skip list and history.

**Phases.** 1 Program list. 2 App updates. 3 AM Update's own list. 4 Driver scan. 5 PC and graphics makers. 6 Licensing. 7 Driver installs. 8 One go, skip list, weekly check, history. 9 Release.

**Shape of the solution.** Follows AM New PC: a Core project with no Windows APIs, a Windows project for the real services, and the WPF app. Logging, wording rules and theme are copied rather than shared.

## Phase 1: the program list

**Windows' list comes first.** The list starts from what Windows says is installed, and winget is only asked about it afterwards. Starting from winget would hide whatever it doesn't list.

**What's left out.** Hidden parts of other programs, Windows updates, parts of Windows and shared Store components, much as Settings does. The log says how many parts of Windows were left out.

**winget is asked directly, not read from its printed table.** The table cuts long names and ids short when a program reads it. Microsoft's interface for other programs (`Microsoft.Management.Deployment`) gives exact answers, including which entry in Windows' list each program is, so matching rarely relies on names.

**One small file beside the app during a check.** Windows needs Microsoft's description of winget's interface (`Microsoft.Management.Deployment.winmd`) and only looks for it in the app's own folder. The app is a single file, so it saves the description there, hidden, and moves it to the temporary folder when the check ends. It can't be deleted straight away because Windows keeps it open until the app closes, so the app deletes it the next time it runs. The alternative was a copy of the whole app in another folder, which antivirus programs are wary of.

**"Latest" means the newest in the catalogue.** winget's interface also says which version suits the PC, but it called PowerShell up to date when a newer one existed with a different kind of installer. Phase 2 needs that answer to decide what it can install.

**Matching by name is a last resort.** Only when the entry doesn't match, and only if the version is the same too. Otherwise two copies of a program could get each other's answer.

**The Microsoft Store catalogue isn't searched.** The Store updates its own apps, and searching it would send app names to Microsoft.

**Programs with their own updater** are in `data/own-updaters.json`. They're never offered as updates, even if winget knows a newer version.

**One program, one line.** Edge, OneDrive, WinRAR and Notepad++ also install a small package for the right-click or Start menu, with a version of its own. If winget doesn't know the package and its name matches an installed program, it's counted as part of that program. The log still names both entries.

**Parts of other programs** (shared runtimes, helper services, empty packages Windows keeps for apps like Dev Home) have their own closed group and aren't in the count at the top. The names are in `data/own-updaters.json`. One that winget has an update for is still shown as an update.

**Drivers in the program list** say "couldn't check" even if winget recognises them. They get their own check, with stricter rules, in phase 4.

**Website links** come from the program's own entry in Windows' list, so they're only shown as links to click, with the site's name visible. Anything that isn't an ordinary website address is ignored, and http becomes https.

**Phase 1 results.** On Afzal's PC: 42 with updates, 2 version unknown and 29 it couldn't check. Four of the 29 were duplicates and 14 were parts of other programs, which led to the next two decisions.

**Not as administrator.** Same reason as AM New PC: it can run the app as a different account, which would list the wrong person's programs.

## Phase 2: app updates

**One button per program.** Updating several in one go is a Pro feature (phase 8), so the free version has an Update button on each row and no tick boxes.

**The question shows the exact version.** AM Update looks the update up again when Update is clicked, shows that version, and installs that version even if a newer one appeared since. "Not now" is the default button.

**winget does the installing.** It downloads from the maker, checks the file against the catalogue's fingerprint and runs it quietly. AM Update never turns that check off.

**Only a download can be stopped.** Installing runs to the end.

**A stuck installer can be left (1.0.1).** Some installers open a message box even when they're told to be silent. qBittorrent's does it when Windows' permission request is refused or missed, and waits for someone to click OK. Everything after it used to wait too. After two minutes AM Update now says to look on the taskbar and offers **Stop waiting**. That tells winget to stop waiting, which frees it for the next program. winget can't let go of Windows' own kind of installer (`.msi`) until it finishes, but those don't open windows when they're told to be silent. If the next program has to wait two minutes for one, it offers the same button. The installer isn't closed, so the result says it may not have finished. It never does this by itself, because a slow installer looks just like a stuck one.

**An installer from earlier can be in the way (1.0.2).** winget runs in a process of its own and carries on after AM Update closes, so a stuck installer used to block the next run as well, where nothing showed why. Before each update AM Update now asks winget what it's still installing. If there's something, it names it and waits. **Stop waiting** then lets go of that one and the update goes ahead. Closing AM Update lets go of whatever is running for the same reason.

**Programs whose installer refuses to update an older copy** go in `data/own-updaters.json`, so they aren't offered. Android Studio is the first.

**Terms.** The question says that installing means agreeing to the maker's terms and links to them when the catalogue has a link.

**Programs with an unknown version have no Update button.** AM Update can't tell whether the latest is newer, so it only shows it.

**Results are in the row.** The program stays where it was with its result, so the list doesn't jump about. The counts change straight away.

## Phase 3: AM Update's own list

**Only for programs winget doesn't recognise.** winget is asked first and its answer always wins. The list fills gaps, such as Firefox, which winget doesn't match on some PCs.

**The app never searches the web.** The searching happens once a day in a GitHub job, from fixed rules in `data/app-list-rules.json` that say where each maker publishes its newest version. The app downloads one small file. That keeps the list of programs on the PC private, and a website changing breaks a job we can see rather than the app.

**One signed file.** The list and its signature are published together on the `app-list` branch. The app has the public half of the key, so a changed list is ignored even if someone got into the repository. A list more than 30 days old is ignored too, because it could call an old program up to date.

**Three checks before an installer is opened.** It has to be exactly the file the job saw (size and SHA-256 fingerprint). Windows has to accept its signature, from the company the rule names. And if the copy on the PC is signed, it has to be by the same company. The file is held open from the check until the installer finishes, so nothing can swap it in between.

**When something looks wrong, the job keeps yesterday's answer** and leaves a warning: a website that's down, a version that went backwards, or an installer signed by someone new. A person has to look before a new company is accepted.

**Only programs with signed installers can be on the list.** That leaves out a few well known ones, such as 7-Zip, which winget covers.

**The same kind of installer.** A Windows Installer file (.msi) is only offered for a copy that came from one. Audacity isn't on the list because version 4 changed kind, and installing it over version 3 would leave two copies.

**Tell AM Software opens an email, and doesn't send anything itself.** The person sees exactly what would be sent. There's no server to run or keep private.

## Phase 4: the driver scan

**Every device, from Windows' own list.** The same devices Device Manager shows, as long as they're connected and use a driver or are missing one. Identical devices share a line.

**Windows Update is the source.** It's the only place that has drivers from every maker, tested and signed by Microsoft, and matched to the exact device. The app asks the same question Settings asks for its optional updates, and leaves out any the person has hidden.

**Only newer.** Windows Update sometimes offers a driver that's older than the maker's own. An older date is never newer. From the same maker, the version has to be higher too. Version numbers from two different makers can't be compared, so then only a later date counts. If there's any doubt, it isn't offered, and the log says why.

**The version comes from the title.** Windows Update has no separate field for it.

**Left alone:** firmware, drive controllers and drives, by the kind of device and also by name, for both the device and the driver being offered. A PC that can't start is much worse than an old driver.

**Extension drivers** add to another driver instead of replacing it, so there's nothing to compare them with. They're only written in the log.

**"Nothing newer from Windows Update", not "up to date".** The maker may have a newer one, which is what phase 5 looks at.

**The free route is on the same screen.** Installing drivers from the app will be a Pro feature, so the screen says that Windows offers many of them free of charge and opens the right page.

## Phase 5: PC and graphics makers

**Dell and Lenovo publish lists a program can read,** the same ones their own update tools use, for home models as well as business ones. Each driver comes with the exact devices it's for, so it can be compared with what's installed. AM Update only reads them and links to the maker's website.

**HP's list only covers business models,** and ASUS, Acer, MSI and the rest don't have one. Guessing from their web pages would go wrong quietly, so the app links to the maker's site and names the maker's own app.

**When a maker's version can't be trusted, it isn't shown.** Makers sometimes give the version of the whole download rather than the driver. Dell's Wi-Fi download is 50.26 when the driver inside is 24.80. The version has to have the same number of parts, and its first number can't have jumped. A date earlier than the installed driver's rules it out too.

**Drivers that are part of Windows and work are left out,** otherwise every small part of the motherboard would be listed.

**NVIDIA's version comes from the daily job,** in the same signed file as phase 3's list. NVIDIA doesn't document the page it comes from, so if it changes, the job warns us and the app stops mentioning NVIDIA. Older cards get a different driver, so only GeForce RTX and GTX 16 cards are compared.

**AMD and Intel** only have pages for people to read, so there's a link to each.

## Phase 6: Pro licence

**Copied from AM New PC and renamed,** with the same rules. A key is activated once per PC and after that only checked, when the app opens and 7 days have passed. Pro keeps working for 30 days from the last good check. No answer, a timeout or a Wi-Fi login page never counts against the customer. Only a clear answer from Polar ends Pro straight away. "Remove this PC" gives the activation back, and won't forget the key while offline.

**No secret in the app.** Polar's customer portal licence addresses need no access token. The app holds only AM Software's organisation id (shared by every AM Software app) and the AM Update Pro benefit id (`2a41fc38-b147-4139-817a-4e54c2cdbedd`), in `src/AMUpdate.Core/Configuration/appsettings.json`. Only keys from that benefit count. Tests pin both ids, check that the other apps' ids and links are never used, and fail if the file ever holds an access token.

**Price:** £49.99, one payment, up to 3 PCs per key. The price is set on the product in Polar and the wording is in `LicenceText.Price`. The PC limit is set on the benefit in Polar (Limit Activations).

**No way to buy yet.** The checkout link is only in a comment, so nobody can pay for a version with nothing Pro in it. It went in with the first Pro feature, in phase 7.

**Privacy.** A check sends the key, the organisation id and a random label for the PC. Keys are never written to the log in full. The saved licence is encrypted by Windows so a copy is no use on another PC.

## Phase 7: installing drivers (Pro)

**No restore point, no install.** Windows says "yes" to making a restore point even when it doesn't make one, for example within 24 hours of the last. So the app only believes a point it can see in the list afterwards. The point takes a few seconds to appear there. If Windows won't make another so soon, the one from the last 24 hours is used, and the screen says which one it is.

**System Protection is only switched on after a yes.** Asking Windows for a restore point while protection is off quietly switches it on (seen on Windows 11 build 26200), so the app looks first and asks.

**A second copy does the installing.** The window runs as the person and never has administrator permission. When a driver is to be installed, it starts the same program with `--install-drivers` and Windows asks for permission. The two talk over a named pipe, one line of JSON at a time, and everything ends up in the window's log.

**The second copy trusts nothing it's told.** It only accepts Windows Update's id for a driver. It asks Windows Update again, checks the driver fits a device here, is newer, and isn't one of those left alone. So the worst another program could do by starting it is install a newer driver that Microsoft offers for this PC, after Windows has asked the person.

**Windows Update only.** The PC maker's drivers come as programs that each work differently, some restart the PC without asking, and there's no safe way to know they went in. Those stay as links.

**One at a time, stopping at the first that goes wrong,** so it's clear which driver caused a problem. Afterwards the device is looked at again, and if Windows now reports a problem it didn't before, the screen says so.

**Stopping** works until Windows starts installing. If the window closes, the driver being installed finishes and nothing else starts.

**The PC only restarts when the person clicks Restart now and says yes.**

**What the build proves.** On GitHub's Windows 11 machine, the real System Restore is switched on and makes a point, and a real Windows Update goes through the same download and install steps. No build machine has a newer driver, so a real driver install and going back afterwards have to be checked by hand (TESTING.md).

## Phase 8: the Pro tab

**One question for everything.** The person ticks what they want, and one question lists it all with the versions. Programs start ticked, because updating them is why most people are here. Drivers start unticked, because there's no rush to change one that works.

**Programs first, then drivers.** A driver can need a restart before Windows will install anything else. A program that fails doesn't stop the next one, because they have nothing to do with each other. A driver that goes wrong stops the drivers after it, as in phase 7, and one restore point covers them all.

**Skipping is by version.** A skipped version stays skipped, and a newer one is offered again unless the person ticks "Skip newer ones too". Skipped ones are still listed, in a group of their own, so nothing goes missing. Programs are remembered by winget's id where there is one, because the name often has the version in it.

**The weekly check only looks.** It's a task in Windows' Task Scheduler that runs as the person, without administrator permission, while they're signed in. It says something only if there's a version it hasn't mentioned before. If the window is open, it doesn't run.

**The weekly check has its own copy of the app,** in the person's AM Update folder, so it still works if the download is moved or deleted. Opening a newer AM Update brings that copy up to date. Switching the check off deletes both.

**The history is kept for everyone and shown with Pro,** so somebody who buys Pro later sees what was installed before. It also remembers the last restore point. It never leaves the PC, and the printed page is an ordinary web page that's opened from the person's own folder.

**What the build proves.** GitHub's Windows machine adds the real task, starts the finished app the way the task would, and takes the task away again. The message itself, on a PC with Pro, has to be checked by hand (TESTING.md).

## Phase 9: the first release

**The version comes from the tag.** The release workflow builds `AMUpdate.exe` from a tag such as `v1.0.0` and attaches it with its checksum. The file name never changes, so the download link in the README always gets the newest one.

**The checks nobody has done yet come first** in [releasing.md](releasing.md): installing a real driver, putting it back, and a real Pro key. The app shouldn't be sold before those have worked on a real PC.
