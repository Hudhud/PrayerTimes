# Web release recovery

The Windows package job locks the `win-x86` NuGet dependency graph, publishes with `--no-restore` and records the resolved SDK and runtime packs. The `salah-times-web-<commit SHA>-<attempt>` workflow artifact contains the files deployed to production. A known-good package comes from a `master` run that actually synced the package and passed the public smoke step in the same job. [Production workflow](https://github.com/Hudhud/PrayerTimes/actions/workflows/main.yml)

When dependencies change, regenerate both the standard lock files and the Windows release lock files. Use the Windows restore arguments from the workflow with `--force-evaluate` in place of `--locked-mode`, then review the lock-file changes with the dependency update.

After each confirmed release, archive the exact downloaded artifact in the hosting team's approved durable release storage with its revision and run link. GitHub Actions artifacts expire. Keep the preceding confirmed package until its successor passes production smoke.

## Respond to a failed deploy

1. Open the failing run. Record the revision, failing step and public smoke result. The deploy script attempts to start the app pool after a stop or sync failure, and CI runs the public smoke after a failed deploy job. Check the public site before deciding whether to restore.
2. Locate the most recent known-good package in durable storage or Actions and confirm its revision and attempt from the successful run. If a package is unavailable, use a revert or recovery PR from the last known-good source revision to rebuild it through the locked pipeline.
3. If the site needs restoring, download and unpack that package into an empty local directory. Use the approved Windows Web Deploy setup and the repository deployment script with `-PublishPath` pointing to the unpacked package. The script validates the provider certificate and attempts to start the pool after syncing.
4. Compare the failed and known-good package manifests. The sync preserves destination files, so review failed-release-only files with the hosting owner before removing them. Preserve production settings, logs and other provider-managed files.
5. Run the public smoke again. Record the restored revision, from-failure-to-recovery time and smoke result, and notify the release owner through the existing incident channel. Follow with a revert PR or a corrected release so `master` matches the deployed version.

## Verify recovery in staging

Use a provider-approved staging site, the staging HTTPS `MsDeploy.axd` endpoint and staging credentials. In the approved Windows Web Deploy setup, pass both `-StagingSite` and `-StagingEndpoint` to `Deploy-Web.ps1`. Start with `-CheckOnly` to verify TLS, then deploy a known-good package and record its health.

Exercise a controlled partial sync failure under the staging owner's direction. Confirm the failure remains visible and the pool start is attempted. Run the browser smoke with `SMOKE_URL` set to the staging origin, restore the preceding package, and rerun smoke. Verify the absence of reviewed failed-release-only assets and check that staging settings and logs survive. Record recovery time and the operator notification in the staging run notes.
