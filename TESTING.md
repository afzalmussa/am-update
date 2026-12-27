# Trying AM Update by hand

The automated tests run on every push. These are the checks worth doing yourself on a real PC.

Get the latest build from the **Actions** tab: open the newest "Build and test" run and download **AMUpdate-exe** from the bottom of its Summary page.

## Version 0.1 (phase 1): the program list

1. **Opens without asking for administrator permission.** Double-click `AMUpdate.exe`. You may see the blue SmartScreen box (More info, Run anyway). You shouldn't see the "allow this app to make changes" box.
2. **Checking.** A moving bar shows while it checks. The first check can take a minute or two while winget downloads its catalogue.
3. **Nothing missing.** Open Settings > Apps > Installed apps next to it. Every program there should be in one of AM Update's groups, apart from parts of Windows. Note any that aren't.
   Edge, OneDrive, WinRAR and Notepad++ should each be there once.
4. **Updates.** Open a terminal and run `winget upgrade`. The programs it lists should be under **Update available**, unless they're under **Updated by something else**. Note any version numbers that differ.
5. **Couldn't check.** Look at the number in this heading. These are the programs the next phases need another source for.
6. **Links.** Click a link under **Couldn't check**. It opens the maker's website in your browser.
7. **Updated by something else.** Steam games say Steam, and Store apps say the Microsoft Store.
8. **Groups.** Clicking a heading opens and closes it. It also works with Tab and Space.
9. **Nothing left behind.** After the check, the folder AM Update is in has no `Microsoft.Management.Deployment.winmd` file (turn on hidden items in File Explorer to look).
10. **Check again.** The button is greyed out during a check and works afterwards.
11. **No internet.** Turn off Wi-Fi and click **Check again**. It either uses winget's last catalogue or explains that winget isn't working. Every program is still listed.
12. **Log.** **View log** has a line for every program with its version, the latest version and winget's id.
