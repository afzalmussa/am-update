# Release notes

Paste the section for the version you're releasing into the GitHub release.

## 1.0.2

- **An installer left over from earlier no longer blocks everything after it.** If one got stuck and AM Update was closed, every update after that waited for it without saying why. AM Update now names the installer that's in the way, and **Stop waiting** clears it so the update you asked for goes ahead.
- **Closing AM Update part way** no longer leaves a stuck installer in the way next time.

## 1.0.1

Fixes for updating several programs in one go.

- **One stuck installer no longer holds up the rest.** Some installers wait behind other windows for an answer. After two minutes AM Update tells you where to look, and **Stop waiting** moves on to the next program.
- **Android Studio** is now listed as updating itself, because its installer refuses to update an older copy. In Android Studio, use **Help > Check for Updates**.
- **The log says more,** including when each download and installer starts.

## 1.0.0

The first release of AM Update, which lists every program and driver on a Windows PC, shows which ones have a newer version, and installs the new ones when you say so.

**Free**

- **Checks every program,** including ones from the Microsoft Store, and says for each one whether there's an update, it's up to date, something else updates it, or its newest version couldn't be found.
- **Updates programs one at a time.** You see exactly which version you'll get before anything happens. Installers come from each program's own maker and are checked before they're opened.
- **Checks every driver** with Windows Update, and with the maker's own list on Dell, Alienware and Lenovo PCs. It also knows NVIDIA's newest graphics driver.

**AM Update Pro**, a one-off payment of £49.99 for up to 3 PCs, with no subscription:

- **Installs newer drivers** from Windows Update. A restore point is made first, and if Windows can't make one, nothing is installed.
- **Updates everything you've ticked in one go,** programs and drivers.
- **Checks every week** and tells you only when there's something new. It never installs anything by itself.
- **Skips** a version you don't want, or a program you'd rather leave alone.
- **Keeps a history** of what it installed, which you can print or save.

**Good to know**

- It never changes the BIOS or the drivers for the PC's drives, and never restarts the PC without asking.
- Windows offers many drivers free of charge under Optional updates, and AM Update has a button that opens that page.
- HP, ASUS, Acer, MSI, AMD and Intel don't publish a driver list it can read, so there's a link to their website instead.
- Windows may show "Windows protected your PC" the first time you open it. Click **More info**, check the file is called `AMUpdate.exe`, then **Run anyway**.
- Windows 10 (version 1809 or later) or Windows 11, 64-bit.
