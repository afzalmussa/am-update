# Trying AM Update by hand

The automated tests run on every push. These are the checks worth doing yourself on a real PC.

Get the latest build from the **Actions** tab: open the newest "Build and test" run and download **AMUpdate-exe** from the bottom of its Summary page.

## Version 0.1 (phase 1): the program list

1. **Opens without asking for administrator permission.** Double-click `AMUpdate.exe`. You may see the blue SmartScreen box (More info, Run anyway). You shouldn't see the "allow this app to make changes" box.
2. **Checking.** A moving bar shows while it checks. The first check can take a minute or two while winget downloads its catalogue.
3. **Nothing missing.** Open Settings > Apps > Installed apps next to it. Every program there should be in one of AM Update's groups, apart from parts of Windows. Note any that aren't.
   Edge, OneDrive, WinRAR and Notepad++ should each be there once.
4. **Updates.** Open a terminal and run `winget upgrade`. The programs it lists should be under **Update available**, unless they're under **Updated by something else**. Note any version numbers that differ.
5. **Couldn't check.** Look at the number in this heading. These are the programs AM Update's own list could cover next.
6. **Links.** Click a link under **Couldn't check**. It opens the maker's website in your browser.
7. **Updated by something else.** Steam games say Steam, and Store apps say the Microsoft Store.
8. **Groups.** Clicking a heading opens and closes it. It also works with Tab and Space.
9. **Nothing left behind.** After the check, the folder AM Update is in has no `Microsoft.Management.Deployment.winmd` file (turn on hidden items in File Explorer to look).
10. **Check again.** The button is greyed out during a check and works afterwards.
11. **No internet.** Turn off Wi-Fi and click **Check again**. It either uses winget's last catalogue or explains that winget isn't working. Every program is still listed.
12. **Log.** **View log** has a line for every program with its version, the latest version and winget's id.

## Version 0.2 (phase 2): updating programs

1. **Duplicates and parts.** Edge, OneDrive, WinRAR and Notepad++ appear once. Things like Visual C++ and Windows App Runtime are in **Parts of other programs**, which starts closed.
2. **Say no first.** Click **Update** next to a small program. The question names the version. Click **Not now**. Nothing happens.
3. **Update a small program**, such as 7-Zip or Notepad++. It shows the download, Windows asks for permission, and the row says "Updated to" with the version. Open the program and check it works.
4. **Say no to Windows.** Update another one and click No when Windows asks. The row says it wasn't updated and your copy still opens.
5. **Program open.** Open VLC or another program with an update, then update it. Note whether it says it's open, or the installer closes it.
6. **Stop a download.** Update something large and click **Stop** while it's downloading. The old version still works.
7. **Different installer.** Any program that says the latest comes with a different kind of installer has no **Update** button.
8. **Close while updating.** Click X during an update. AM Update asks first.
9. **Check again.** The updated programs move to **Up to date**.
10. **Test mode.** Run `AMUpdate.exe --dry-run` and update something. It says it was updated, but the program is still the old version.

## Version 0.3 (phase 3): AM Update's own list

The list is only published once the signing key is set up (see [docs/releasing.md](docs/releasing.md)). Before that, the log says the list couldn't be used and everything else works as before.

1. **The list is read.** After a check, **View log** has a line saying how many programs are on AM Update's own list and the day it was made.
2. **Firefox.** If winget didn't recognise Firefox before, it now has an answer. The log says "own list firefox-en-gb" or "firefox-en-us" next to it.
3. **Update from the list.** If one of those has an update, update it. The download comes from the maker, Windows may ask for permission, and the program opens afterwards with your bookmarks and settings still there.
4. **Tell AM Software.** Under **Couldn't check**, click the button. Your email program opens with the names filled in, addressed to contact@amsoftware.uk. Nothing is sent until you press Send. Drivers aren't in it.
5. **No email program.** On a PC without one, it explains how to email us instead.
6. **No internet.** With Wi-Fi off, the check still finishes.

## Version 0.4 (phase 4): drivers

1. **Two tabs.** Programs and Drivers. Both start checking when the app opens, and you can switch while they do.
2. **Every device.** Open Device Manager next to the Drivers tab. Graphics, sound, network and Bluetooth should all be there with the same driver version (Properties > Driver).
3. **Same as Windows.** Open Settings > Windows Update > Advanced options > Optional updates. Its drivers should be under **Newer driver available**, unless they're BIOS, firmware or for a drive, or the one you have is newer. The log explains each one.
4. **The button.** **Open optional updates** opens that page.
5. **Left alone.** Your SSD or hard drive and the BIOS or system firmware are under **Left alone on purpose**.
6. **Something wrong.** Anything with a yellow triangle in Device Manager is under **Not working properly**, unless there's a newer driver for it.
7. **No internet.** With Wi-Fi off, **Check again** says Windows Update didn't answer, and the devices are still listed.
8. **Nothing changes.** This version only looks. Device Manager shows the same versions afterwards.

## Version 0.5 (phase 5): PC and graphics makers

1. **Your PC's name.** The **From the maker** box names the PC, or the motherboard if somebody built it.
2. **Links.** Each button opens the right maker's driver page.
3. **NVIDIA card.** The row shows Windows' version and NVIDIA's own number, such as 566.36. Compare it with the NVIDIA app. If the app list is set up and there's a newer one, the card is under **Newer on the maker's website**.
4. **A Dell or Lenovo, if you have one to hand.** It says it also checked the maker's list. Look up two or three of the drivers it lists on the maker's website and check the versions match.
5. **Other makers.** It says the maker doesn't have a list AM Update can read, and names the maker's own app.
6. **Nothing changes.** Drivers from makers are only pointed out. AM Update doesn't download them.

## Version 0.6 (phase 6): Pro licence

To test a real key, make one in Polar with a 100% discount code on the AM Update Pro product (never a real card), and switch the code off afterwards.

1. **Header.** The top right says "Free version" and has **Enter licence key**. From version 0.7 there's a **Get Pro** button too.
2. **A wrong-looking key.** Type `hello` and click **Activate**. It says the key doesn't look right, and nothing is sent.
3. **Another app's key.** Paste an AM Keep Safe, AM Speed Up or AM New PC key. It's turned down, and that key's PC count in Polar doesn't go up.
4. **The real key.** Paste the AM Update Pro key. The header changes to "Pro" and the window shows how many PCs it can be used on. `licence.dat` appears in `%LocalAppData%\AMSoftware\Update`.
5. **Close and open again.** The header still says "Pro".
6. **Remove this PC.** Click it and say yes. The header goes back to "Free version", and the activation is gone in Polar.
7. **Offline.** Switch off the internet and enter the key again. It says it couldn't reach the licence server, not that the key is wrong.
8. **Log.** **View log** shows "Licence: Free." near the top, and the key is never written out in full.

## Version 0.7 (phase 7): installing drivers (Pro)

Do these on a PC you can afford to spend an evening on, with anything important backed up. The automated tests make a real restore point and install a real Windows update, but no build machine has a newer driver to install, so **the first real driver install is this one**.

1. **Free version.** With no licence, the Drivers tab has no **Install** buttons. If there's a newer driver, it says Windows offers many of them free of charge, then what Pro does and its price.
2. **Buy link.** **Get Pro** at the top opens the right Polar page with the right price.
3. **Say no.** With Pro, click **Install** next to something you can live without for a minute, such as sound. Click **Not now**. Nothing happens. Click it again, say yes, then say no to Windows. It says permission wasn't given.
4. **System Protection off.** Search Start for "Create a restore point" and switch protection off for C:. Install a driver. AM Update asks about switching it on. Say no: nothing is installed, and protection is still off.
5. **Install one.** Say yes this time. The row goes through the restore point, the download and the install. Device Manager shows the new version, and the sound works.
6. **The restore point.** Click **Open System Restore**. "AM Update: before driver updates" is there with today's date.
7. **Same day.** Install another driver. It doesn't fail because a point was already made, and the bottom of the tab says which point to use.
8. **Roll back.** Follow the Device Manager steps for the driver from step 5. The old version comes back.
9. **System Restore.** Go back to the restore point. The PC starts, and the old drivers are back.
10. **Restart.** If a driver needs one, there's a **Restart now** box. The PC only restarts after you click it and say yes.
11. **Stop.** Click **Stop** during a large download, such as graphics. The driver isn't installed.
12. **Close.** Click X while a driver is being installed. AM Update asks first.
13. **Standard account.** On a Windows account that isn't an administrator, Windows asks for an administrator's password, and the install works.

## Version 0.8 (phase 8): the Pro tab

1. **Free version.** With no licence, the **Pro** tab says what Pro adds and its price. There are no tick boxes or **Skip** links on the other tabs, and updating one program still works.
2. **With Pro.** Every program that can be updated is ticked. Drivers aren't. Untick a few programs and the button at the top counts them.
3. **Several programs.** Leave two or three small ones ticked and click the button. One question lists them all. Say no first: nothing happens. Then say yes. They go one after another, and the strip at the bottom says which one it's on, whichever tab is open.
4. **One that fails.** Leave one of them open, or say no to Windows for it. The others still go in, and the strip says how many didn't.
5. **Stop after this one.** Click it part way through. The current one finishes and the rest stay as they were.
6. **Programs and drivers together.** Only once the driver tests for version 0.7 have gone well. Tick a driver and use the button on the Pro tab. The programs go first, and one restore point is made before the drivers.
7. **Skip.** Click **Skip** next to a program. It moves to **Skipped**, and the other ticks stay as they were. It's still skipped after closing and opening AM Update. On the Pro tab, **Offer it again** brings it back.
8. **Weekly check on.** Switch it on. It says when the next one is. Task Scheduler has "AM Update weekly check for" with your name.
9. **Weekly check now.** Close AM Update, right-click that task and choose Run. After a few minutes a message says what's new. **Open AM Update** opens it. Run the task again: this time there's no message, and the log says why.
10. **Weekly check while it's open.** Run the task with AM Update open. Nothing appears, and the log says so.
11. **Weekly check off.** Switch it off. The task has gone from Task Scheduler.
12. **History.** Everything you installed is on the Pro tab, newest first, with both versions. **Print or save** opens it in the browser, where you can print it or save it as a PDF.
13. **Pro removed.** Use **Remove this PC** in the licence window. Skipped programs are offered again and the weekly check switches itself off. Enter the key again and the skip list is back.

## Version 1.0 (phase 9): the first release

1. **The checks at the top of [docs/releasing.md](docs/releasing.md).** They come first, because the automated tests can't install a driver or use a real licence key.
2. **Everything above once more** with the exe from the latest build of `main`.
3. **After the release is published,** download `AMUpdate.exe` with the link in the README. The version at the bottom right says 1.0.0.
4. **Weekly check after updating.** If the weekly check was on in an earlier version, open 1.0.0 once. The log says the weekly check will use 1.0.0 from now on.

## Version 1.0.1: installers that get stuck

1. **A stuck installer.** With Pro, tick qBittorrent (an older version) and one more program, and start them. Say no when Windows asks about qBittorrent. Its installer shows a message box, so leave that open. After two minutes the row and the strip at the bottom say to look on the taskbar.
2. **Stop waiting.** Click it. The next program starts straight away, and qBittorrent's row says it may not have finished. Close the message box, click **Check again**, and qBittorrent is still offered.
3. **A slow installer.** Update something big. If the message appears, ignore it: the update still finishes and says so.
4. **Android Studio,** if you have it, is under **Updated by something else**.
5. **The log** says when each download and installer started.

## Version 1.0.2: an installer left over from earlier

1. **Close with one stuck.** Do step 1 for version 1.0.1, leave qBittorrent's message box open and close AM Update. Open it again and update something else. It goes straight in.
2. **One that's really in the way.** Start a big update in a terminal app that uses winget in the background, such as UniGetUI, and update something in AM Update meanwhile. It says which program it's waiting for. After about ten seconds **Stop waiting** appears.
