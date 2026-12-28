<p align="center">
  <img src="assets/am-logo-wide.png" alt="AM Software: fixed, set up and kept safe" width="480">
</p>

# AM Update

AM Update lists every program and driver on a Windows PC, shows which ones have a newer version, and installs the new ones when you say so. It's made by [AM Software](https://www.amsoftware.uk), a small computer repair business.

**[Download AMUpdate.exe](https://github.com/afzalmussa/am-update/releases/latest/download/AMUpdate.exe)**, the latest version. There's nothing to install: open it and it starts checking.

![The Programs tab, with the programs that have an update at the top](docs/images/programs.png)

## Programs

Every program gets one of these answers, so nothing goes missing without you knowing.

| Answer | What it means |
| --- | --- |
| Update available | There's a newer version. Both version numbers are shown, with an **Update** button |
| Version unknown | The latest version is known, but the program doesn't tell Windows which one you have |
| Couldn't check | AM Update couldn't find the latest version. If the program gave Windows a website, there's a link to it |
| Updated by something else | Steam, the Microsoft Store, Microsoft 365 and others update their own programs |
| Up to date | You have the latest version AM Update knows about |
| Parts of other programs | Not a program you'd open, such as a shared runtime. It's normally updated by whatever it came with |

Click **Update** next to a program and AM Update shows exactly which version it will install. If you say yes, it downloads it, installs it and tells you how it went. Windows may ask for your permission, because most programs are installed for everyone who uses the PC. Close the program first if it's open.

A few new versions come with a different kind of installer that can't update your copy. Those say so and link to the maker's website instead.

The latest versions come from winget, the app installer that comes with Windows 10 and 11. For some programs winget doesn't recognise, AM Update has a list of its own, made fresh every day from the makers' websites. If neither knows a program, **Tell AM Software** opens an email you can send us so we can look at adding it. Parts of Windows itself aren't listed, because Windows Update looks after those.

## Drivers

A driver is the small program that lets Windows use one of the PC's parts, such as its graphics or Wi-Fi. The **Drivers** tab lists every device in and connected to the PC.

| Answer | What it means |
| --- | --- |
| Newer driver available | Windows Update has a newer one. Both versions and dates are shown |
| Newer on the maker's website | Windows Update has nothing newer, but the maker of the PC or the graphics card does |
| Not working properly | Windows says something is wrong with the device, or it has no driver, and Windows Update has nothing newer |
| Nothing newer found | Neither Windows Update nor the maker's list, if AM Update could read one, has a newer driver |
| Left alone on purpose | The PC's own start-up software (BIOS) and the parts that run its drives. AM Update never changes these |
| Comes with Windows | Updated along with Windows |

On a Dell, Alienware or Lenovo PC, AM Update also reads the maker's own list of drivers for that exact model. For NVIDIA GeForce RTX and GTX 16 cards it knows NVIDIA's newest version. Other makers don't publish a list it can read, so there's a link to their website instead.

![The Drivers tab, with a link to Windows' own optional updates and the PC maker's website](docs/images/drivers.png)

Windows offers many of these drivers free of charge under Settings > Windows Update > Advanced options > Optional updates, and there's a button that opens that page.

## Pro

Checking everything and updating programs one at a time is free. AM Update Pro is £49.99, paid once, and works on up to 3 PCs. It adds:

- **Installing drivers** from the Drivers tab, with a restore point first.
- **Updating several in one go.** Tick what you want on the Programs and Drivers tabs, say yes once, and they're installed one after another. Programs start ticked and drivers don't. You can stop after any of them. A program that doesn't work doesn't hold up the rest, but a driver that goes wrong stops the drivers after it.
- **A weekly check.** Windows starts AM Update quietly once a week, and it shows a message only if there's something it hasn't told you about before. It never installs anything by itself.
- **A skip list,** for one version you don't want or a program you'd rather leave alone.
- **A history** of what AM Update installed on the PC, which you can print or save as a PDF.

When you click **Install** next to a driver:

1. AM Update shows which version it will install. Nothing happens until you say yes, and Windows asks for permission too.
2. It makes a restore point. If Windows can't make one, nothing is installed. If System Protection is off, it asks before switching it on.
3. Windows Update downloads the driver and installs it. You can stop until the installing starts.
4. AM Update looks at the device again and tells you if Windows says it stopped working. It never restarts the PC by itself.

**If something isn't right afterwards** at the bottom of the tab explains the ways back, and opens Device Manager or System Restore for you. Windows makes at most one restore point a day, so a second driver on the same day uses the point from earlier.

## The warning you'll see when you open it

**"Windows protected your PC".** Windows SmartScreen shows this for programs it hasn't seen many people use yet, especially ones without a code-signing certificate, which AM Update doesn't have yet. Click **More info**, check the file is called `AMUpdate.exe`, then click **Run anyway**.

## Is it safe to use?

- Checking only reads. A program is only updated after you click **Update** and then say yes.
- Installers come from the program's own maker, and winget checks each file is exactly the one in Microsoft's catalogue before opening it. If it isn't, nothing is installed.
- With AM Update's own list, the installer also comes from the maker's website. It's only opened if it's exactly the file on the list and is signed by the same company as your copy. The list itself is signed by AM Software, and the app ignores one that isn't.
- A download can be stopped. Once an installer is running, AM Update never closes it, because stopping half way can leave a program broken. If one takes longer than two minutes, AM Update says so, and you can stop waiting for it and carry on with the rest.
- While it checks, it puts one small hidden file (`Microsoft.Management.Deployment.winmd`, from Microsoft) in the folder it's in, then moves it to Windows' temporary folder. Windows needs it to talk to winget.
- It doesn't run as administrator. If an installer needs permission, Windows asks you. For a driver, a second copy of AM Update without a window gets that permission, and it can only install newer drivers that Windows Update has for your PC.
- It never changes the BIOS or the drivers for the PC's drives.
- Your list of programs isn't sent anywhere. winget downloads its catalogue, AM Update downloads its list from GitHub, and the comparison happens on your PC. On a Dell or Lenovo, it downloads the driver list for that model from the maker, which tells them only which model was asked about. **Tell AM Software** only opens an email in your own email program, and you decide whether to send it.
- Checking a Pro licence sends only the key, AM Software's account number and a random name for the PC to Polar, AM Software's payment provider.
- The weekly check is off until you switch it on. It uses a copy of AM Update in `%LocalAppData%\AMSoftware\Update\app`, runs without administrator permission, and both go when you switch it off.
- The history and the skip list stay on your PC, in `%LocalAppData%\AMSoftware\Update`.
- Everything it finds goes in a log you can open with **View log**. The logs are kept in `%LocalAppData%\AMSoftware\Update\logs`.

## System requirements

Windows 10 (version 1809 or later) or Windows 11, 64-bit, with an internet connection. App Installer, which includes winget, comes with Windows and is free from the Microsoft Store.

## For developers

- `src/AMUpdate.Core`: the program list, the checks, wording rules and logging. Targets plain `net10.0`, so it builds and tests on Linux.
- `src/AMUpdate.Core/Licensing`: the Pro licence, checked with Polar. Settings are in `src/AMUpdate.Core/Configuration/appsettings.json`, which holds no secret. A Debug build run with `AMUPDATE_DEV_PRO=1` shows Pro without a key.
- `src/AMUpdate.Core/Pro`: the skip list, the history and the weekly check.
- `src/AMUpdate.Windows`: the Windows versions of the Core interfaces (installed programs, Store apps, winget, devices, Windows Update).
- `src/AMUpdate`: the WPF app.
- `data/own-updaters.json`: which programs are updated by something else, and which entries are only parts of other programs.
- `data/app-list-rules.json`: where to look up the programs on AM Update's own list. `tools/AMUpdate.AppList` turns it into the signed list once a day (`.github/workflows/app-list.yml`). Setting that up is in [docs/releasing.md](docs/releasing.md).
- `tests/AMUpdate.Tests`: Core and repository tests, any OS. `tests/AMUpdate.UI.Tests`: view models and window tests, Windows only.

```
dotnet test AMUpdate.sln
dotnet publish src/AMUpdate -c Release -o publish
```

`AMUpdate.exe --dry-run` does everything except install. Setting `AMUPDATE_REAL_UPDATE` to a list of winget ids makes one of the tests really update a program, which the build does on its own machine.

Design decisions are in [docs/design.md](docs/design.md). How to try each version by hand is in [TESTING.md](TESTING.md), and how to release one is in [docs/releasing.md](docs/releasing.md).

## Need help?

Email contact@amsoftware.uk.

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), plus permission for anyone, businesses included, to run unmodified official releases. Third-party parts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
