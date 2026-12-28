# Releasing AM Update

How to publish a new version. The release workflow does the building, so a release is mostly checking.

## Do these first: only a real PC can test them

No build machine has a newer driver to install or a real licence key, so the automated tests stop short of these. After any change to one of them, do it again before releasing, on a PC you can afford to spend an evening on with anything important backed up.

1. **A real driver install.** With Pro, install a newer driver for something you can live without for a minute, such as sound. Device Manager shows the new version, and the device works. ([TESTING.md](../TESTING.md), version 0.7, steps 3 to 7.)
2. **Going back.** Put that driver back with Device Manager, then go back to "AM Update: before driver updates" with System Restore. The PC starts, and the old driver is back. ([TESTING.md](../TESTING.md), version 0.7, steps 8 and 9.) **Don't release until both of these work.**
3. **A real AM Update Pro key.** Make a key in Polar with a 100% discount code on the AM Update Pro product (never a real card), then disable the code. Enter the key: the header changes to "Pro". Click **Remove this PC**: it goes back to "Free version", and the activation has gone in Polar. **Get Pro** opens the right checkout page, showing £49.99. ([TESTING.md](../TESTING.md), versions 0.6 and 0.7.)
4. **Several updates in one go, and the weekly check's message.** ([TESTING.md](../TESTING.md), version 0.8, steps 3 to 11.)
5. **The app list.** Set up the signing key below, run the job once and check the log says how many programs are on the list. The app works without it, but it knows fewer programs and doesn't check NVIDIA.

Write down anything that looked wrong, and fix it on `main` before releasing.

## Before you release

1. Make sure `main` has everything you want in the release, and the latest **Build and test** run on `main` is green on the [Actions page](https://github.com/afzalmussa/am-update/actions).
2. Download **AMUpdate-exe** from that run and work through [TESTING.md](../TESTING.md) on a spare PC or virtual machine. For a small fix, the sections it touches are enough. For the first release, do all of it.
3. Check the shipped settings in `src/AMUpdate.Core/Configuration/appsettings.json`: the Polar organisation id, the AM Update Pro benefit id (`2a41fc38-b147-4139-817a-4e54c2cdbedd`) and the checkout link. `sandbox` must be `false`. The tests check all of this too.
4. In Polar, check the AM Update Pro benefit has **Limit Activations** on and set to 3.
5. Copy the notes for this version from [release-notes.md](release-notes.md), ready to paste.

## Choosing the version number

Versions look like `1.0.0`: the first number for big changes, the second for new features, the last for fixes. A version with a dash, like `1.1.0-beta.1`, is published as a pre-release, which the "latest download" link skips.

You don't need to change any file to set the version. The workflow takes it from the tag and builds it into the app, where it shows in the window and in the log.

## Publishing

On GitHub, open **Releases**, then **Draft a new release**. Type `v1.0.0` in **Choose a tag** and pick **Create new tag on publish**, keep the target as `main`, paste the notes, and click **Publish release** (not **Save draft**: a draft doesn't create the tag).

Or from a terminal in the repository, on an up-to-date `main`:

```
git tag v1.0.0
git push origin v1.0.0
```

Either way the **Release** workflow:

1. checks the tag looks like `v1.2.3` or `v1.2.3-beta.1`,
2. runs every test,
3. builds the single-file `AMUpdate.exe`,
4. writes `AMUpdate.exe.sha256` with its fingerprint,
5. attaches both files to the release. A release made on the Releases page keeps its notes; one made by pushing a tag gets notes generated from the merged pull requests.

A release made on the Releases page has no files for the few minutes the workflow takes, so the download link only works once the run on the [Actions page](https://github.com/afzalmussa/am-update/actions) has finished.

The file is always called `AMUpdate.exe`, so [the download link](https://github.com/afzalmussa/am-update/releases/latest/download/AMUpdate.exe) in the README always gets the newest release.

## After it's published

1. Open the release page and check both files are there.
2. Download `AMUpdate.exe` with the README's download link, run `Get-FileHash AMUpdate.exe` in PowerShell and check it matches the `.sha256` file.
3. Open it on a clean PC. Windows SmartScreen will show "Windows protected your PC" until the app is code-signed or enough people have run it. That's expected, and the README explains it.

## If something goes wrong

- **The release has no files.** Check the [Actions page](https://github.com/afzalmussa/am-update/actions) for a **Release** run. If there isn't one, GitHub didn't start it (this can happen with a release first saved as a draft). Open **Release** on the left, click **Run workflow**, type the release's tag (for example `v1.0.0`) and click the green **Run workflow** button. It builds that tag and adds the files, keeping the notes.
- **The workflow failed.** Nothing is published. Open the run, fix the problem on `main`, delete the tag (on the Releases page, or `git push origin :refs/tags/v1.0.0` and `git tag -d v1.0.0`) and tag again.
- **A bad release went out.** Don't change it in place. Fix it on `main` and release the next fix version, for example `v1.0.1`. If it's serious, mark the bad release as a pre-release so the download link goes back to the one before.

## Code signing

The app isn't code-signed yet. When there's a certificate, signing goes in the release workflow after **Publish single-file app** and before the checksum is written, so the checksum matches the signed file.

## The signing key for the app list (once)

AM Update's own list has to be signed, and only the repository's owner should have the key. Until it's set up, the daily job looks everything up but publishes nothing.

1. On GitHub, open the repository's **Settings > Secrets and variables > Actions** and click **New repository secret**.
2. Call it `APP_LIST_KEY`, paste in the private key and save it.
3. Open **Actions > App list > Run workflow**. After a few minutes there should be a branch called `app-list` with one file in it, `app-list.json`.
4. Open AM Update and look at the log. It says how many programs are on the list.

The private key matches `SignedAppList.PublicKey` in `src/AMUpdate.Core/OwnList/SignedAppList.cs`. The job checks that before publishing. Keep a copy somewhere private, such as a password manager, and nowhere else.

**Changing the key.** Make a new pair, put the private half in `APP_LIST_KEY` and the public half in `SignedAppList.PublicKey`, and release a new version. Older versions of the app then ignore the list and carry on with winget. In PowerShell 7:

```
$key = [Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
[Convert]::ToBase64String($key.ExportPkcs8PrivateKey())
[Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
```

The first line it prints is the private key, the second the public one.

## Looking after the app list

- The job runs every morning. GitHub emails you if it fails, which only happens when most of the websites couldn't be read. Look at **Actions > App list** now and then for warnings about single programs.
- GitHub pauses scheduled jobs in a repository nobody has changed for 60 days, and emails first. Click the link in the email, or run the job by hand.
- To add a program, add its rule to `data/app-list-rules.json`. The build tries every rule, so the pull request shows whether it works.
