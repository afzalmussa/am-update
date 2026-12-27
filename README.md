<p align="center">
  <img src="assets/am-logo-wide.png" alt="AM Software: fixed, set up and kept safe" width="480">
</p>

# AM Update

AM Update lists every program installed on a Windows PC and shows which ones have a newer version. It's made by [AM Software](https://www.amsoftware.uk), a small computer repair business.

It's still being built. This version only looks: it doesn't install or change anything. Installing updates and checking drivers come next.

## What it does

Every program gets one of these answers, so nothing goes missing without you knowing.

| Answer | What it means |
| --- | --- |
| Update available | There's a newer version. Both version numbers are shown |
| Version unknown | The latest version is known, but the program doesn't tell Windows which one you have |
| Couldn't check | AM Update couldn't find the latest version. If the program gave Windows a website, there's a link to it |
| Updated by something else | Steam, the Microsoft Store, Microsoft 365 and others update their own programs |
| Up to date | You have the latest version AM Update knows about |
| Parts of other programs | Not a program you'd open, such as a shared runtime. It's normally updated by whatever it came with |

The latest versions come from winget, the app installer that comes with Windows 10 and 11. Parts of Windows itself aren't listed, because Windows Update looks after those.

## Is it safe to use?

- It only reads the list of programs. Nothing is installed, changed or removed.
- While it checks, it puts one small hidden file (`Microsoft.Management.Deployment.winmd`, from Microsoft) in the folder it's in, then moves it to Windows' temporary folder. Windows needs it to talk to winget.
- It doesn't ask for administrator permission.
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

Design decisions are in [docs/design.md](docs/design.md). How to try each version by hand is in [TESTING.md](TESTING.md).

## Licence

[PolyForm Noncommercial 1.0.0](LICENSE), plus permission for anyone, businesses included, to run unmodified official releases. Third-party parts are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
