# Setting up and releasing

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
