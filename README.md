<p align="center">
  <img src="assets/am-logo-wide.png" alt="AM Software: fixed, set up and kept safe" width="480">
</p>

# AM Update

AM Update lists every program installed on a Windows PC, shows which ones have a newer version, and updates them when you say so. It's made by [AM Software](https://www.amsoftware.uk), a small computer repair business.

It's still being built. Checking drivers comes next.

## What it does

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

The latest versions come from winget, the app installer that comes with Windows 10 and 11. Parts of Windows itself aren't listed, because Windows Update looks after those.

## Is it safe to use?

- Checking only reads. A program is only updated after you click **Update** and then say yes.
- Installers come from the program's own maker, and winget checks each file is exactly the one in Microsoft's catalogue before opening it. If it isn't, nothing is installed.
- A download can be stopped. Once an installer is running, AM Update lets it finish, because stopping half way can leave a program broken.
- While it checks, it puts one small hidden file (`Microsoft.Management.Deployment.winmd`, from Microsoft) in the folder it's in, then moves it to Windows' temporary folder. Windows needs it to talk to winget.
- It doesn't run as administrator. If an installer needs permission, Windows asks you.
- Your list of programs isn't sent anywhere. winget downloads its catalogue, and the comparison happens on your PC.
- Everything it finds goes in a log you can open with **View log**. The logs are kept in `%LocalAppData%\AMSoftware\Update\logs`.

## System requirements

Windows 10 (version 1809 or later) or Windows 11, 64-bit, with an internet connection. App Installer, which includes winget, comes with Windows and is free from the Microsoft Store.

## For developers

- `src/AMUpdate.Core`: the program list, the checks, wording rules and logging. Targets plain `net10.0`, so it builds and tests on Linux.
- `src/AMUpdate.Windows`: the Windows versions of the Core interfaces (installed programs, Store apps, winget).
- `src/AMUpdate`: the WPF app.
- `data/own-updaters.json`: which programs are updated by something else, and which entries are only parts of other programs.
- `tests/AMUpdate.Tests`: Core and repository tests, any OS. `tests/AMUpdate.UI.Tests`: view models and window tests, Windows only.

```
dotnet test AMUpdate.sln
dotnet publish src/AMUpdate -c Release -o publish
```

`AMUpdate.exe --dry-run` does everything except install. Setting `AMUPDATE_REAL_UPDATE` to a list of winget ids makes one of the tests really update a program, which the build does on its own machine.

Design decisions are in [docs/design.md](docs/design.md). How to try each version by hand is in [TESTING.md](TESTING.md).

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), plus permission for anyone, businesses included, to run unmodified official releases. Third-party parts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
