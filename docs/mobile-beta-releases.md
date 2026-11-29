# Release mobile betas from GitHub

The **Release mobile beta** workflow builds and signs Salah Times from `master`. It uploads Android to **Google Play Internal testing** and iPhone to **TestFlight**. You can run either platform on its own or both together.

## Set up GitHub Environments

In the repository’s **Settings → Environments**, create `android-beta` and `ios-beta`. For each environment, set **Deployment branches and tags → Selected branches and tags** and add a **Branch** rule for `master`. Add the credentials below under **Environment secrets** in the corresponding environment. [Repository settings](https://github.com/Hudhud/PrayerTimes/settings/environments) · [GitHub environment setup](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments)

For secrets ending in `_BASE64`, encode the whole local file as one line. This Mac command copies the encoded file to your clipboard so you can paste it into the corresponding GitHub secret. Replace the example path for each file.

```sh
base64 < "/path/to/signing-file" | tr -d '\n' | pbcopy
```

### Android environment `android-beta`

Use the upload keystore you already use for `dk.salahtimes.android`. In Google Cloud, enable the **Google Play Android Developer API**, create a service account, and download its JSON key. In **Play Console → Users and permissions**, grant that service account access to **Salah Times** with **View app information (read-only)** and **Release apps to testing tracks**. [Google Play API setup](https://developers.google.com/android-publisher/getting_started) · [Play Console permissions](https://support.google.com/googleplay/android-developer/answer/9844686)

| Environment secret | Value |
| --- | --- |
| `ANDROID_UPLOAD_KEYSTORE_BASE64` | Base64 text of `salah-times-upload.jks` |
| `ANDROID_UPLOAD_KEYSTORE_PASSWORD` | The keystore password |
| `ANDROID_UPLOAD_KEY_PASSWORD` | The upload key password. Enter the same value in both secrets if the passwords match. |
| `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` | The complete raw JSON from the service account key file |

The workflow uses the keystore alias `upload`. If yours differs, add `ANDROID_UPLOAD_KEY_ALIAS` under **Environment variables** in `android-beta` and enter its exact name.

### iPhone environment `ios-beta`

On the Mac that signed build 2, export the **Apple Distribution** identity with its private key as a password-protected `.p12`. In Xcode, open **Settings → Accounts**, select your team, click **Manage Certificates**, then Control-click the distribution identity to export it. [Apple’s signing identity export guide](https://developer.apple.com/documentation/xcode/sharing-your-teams-signing-certificates)

Use the two current **App Store Connect** provisioning profiles created for **`dk.salahtimes.ios`** and **`dk.salahtimes.ios.widget`**. Both must use that distribution certificate and include `group.dk.salahtimes.ios`. Use the refreshed main profile that includes the App Group. [iPhone signing guide](../iOS/README.md#testflight)

In **App Store Connect → Users and Access → Integrations → App Store Connect API → Team Keys**, generate a key with the **Developer** role for uploads. Save its `.p8` when Apple offers the download, and copy its **Key ID** and the team **Issuer ID**. [Apple’s API key guide](https://developer.apple.com/help/app-store-connect/get-started/app-store-connect-api/)

| Environment secret | Value |
| --- | --- |
| `IOS_DISTRIBUTION_P12_BASE64` | Base64 text of the exported Apple Distribution `.p12` |
| `IOS_DISTRIBUTION_P12_PASSWORD` | The password chosen when exporting the `.p12` |
| `IOS_APP_PROFILE_BASE64` | Base64 text of the refreshed main app `.mobileprovision` for `dk.salahtimes.ios` |
| `IOS_WIDGET_PROFILE_BASE64` | Base64 text of the widget `.mobileprovision` for `dk.salahtimes.ios.widget` |
| `ASC_KEY_ID` | The App Store Connect API **Key ID** |
| `ASC_ISSUER_ID` | The App Store Connect API **Issuer ID** |
| `ASC_PRIVATE_KEY_BASE64` | Base64 text of the complete App Store Connect `.p8` file |

When you renew a certificate or provisioning profile, update the corresponding environment secret before the next release.

## Upload a beta

1. After the workflow is merged, select **Actions → Release mobile beta → Run workflow** and choose `master`. [Open the workflow](https://github.com/Hudhud/PrayerTimes/actions/workflows/mobile-beta.yml)
2. Select **android**, **ios**, or **both**. Enter an unused build number greater than the last upload on each selected platform. Leave the other field blank when releasing one platform. The public version names come from the Android and iOS project files.
3. Run the workflow. The Android build appears in **Play Console → Internal testing**. The iOS build appears in **App Store Connect → TestFlight** after Apple processes it. Add it to your internal group or enable automatic distribution in the group. Complete export compliance in App Store Connect if Apple prompts for it. [Apple’s internal testing guide](https://developer.apple.com/help/app-store-connect/test-a-beta-version/add-internal-testers/)

When retrying a failed upload, check the store first. If it already received that build number, reuse the existing build in the console. If you ran both platforms, you can rerun failed jobs without rerunning a successful platform.

## Release to production

After testing, select the same iOS build for the App Store version and submit it to App Review. In Google Play, create a **Production** release and use **Add from library** to select the Android version code you tested. You can choose a staged rollout for Android updates. [Apple App Review submission](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-app/) · [Google Play releases](https://support.google.com/googleplay/android-developer/answer/9859348)
