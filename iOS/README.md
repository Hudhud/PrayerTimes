# Salah Times for iPhone

The UIKit app uses the same prayer calculations and GeoNames catalogs as Android and Salahtimes.dk. It starts in Danish, has an English switch in Settings, and handles today’s prayers, the monthly timetable and city search offline. It displays prayer times in the selected city’s time zone.

Prayer notifications are local. Depending on the enabled options, the app schedules up to 60 upcoming reminders and refreshes the queue when it opens. Missing solar events are omitted from reminders.

Under **Settings → Notifications**, choose **Off**, **System sound**, or **Adhan sound** when the app includes a recording. Preview the short alert in Settings or tap an Adhan alert to open Today and play the full recording. The 30-minute reminder has its own switch.

The **Qiblah** tab shows the direction to the Kaaba. Use device location for live compass guidance when heading is reliable, or search the offline city catalog for a bearing from true north. A Qiblah location choice applies only to that tab.

## Home Screen and Lock Screen widgets

Open the app once, then touch and hold the iPhone Home Screen, choose **Edit → Add Widget**, and search for **Salah Times**. Both sizes show a live countdown to the next prayer in the selected city. The small widget shows the current prayer in a badge. The medium widget highlights it in the daily timetable, or shows a badge if it belongs to yesterday’s timetable. Tap the widget to open the app.

To show the current prayer and the countdown to the next prayer on the Lock Screen, touch and hold the Lock Screen, tap **Customize → Lock Screen → Add Widgets**, and select the rectangular **Salah Times** widget.

Each time the app opens on a new local date or its city, angles, Asr method or language changes, it prepares two weeks of WidgetKit entries in the shared App Group. Prayer changes and city midnights are calculated by the same scheduler as the app. WidgetKit updates the countdown between entries. At the prayer’s start the timer stops at zero. If iOS delays the next entry, the previous prayer labels can stay on screen until the handoff. Missing times appear as a dash in the daily list. When the saved timetable expires, the widget prompts you to open Salah Times.

## Build on macOS

The repository's [iOS workflow](../.github/workflows/ios.yml) builds with Xcode 26.6 and a compatible .NET 10 iOS workload set. It builds and embeds the Swift WidgetKit extension, checks the widget timeline and shared data on an iPhone simulator, and attaches the simulator app and a screenshot.

```sh
dotnet workload install ios --version 10.0.401
dotnet build iOS/SalahTimes.iOS.csproj -c Release -p:RuntimeIdentifier=iossimulator-arm64 \
  -p:EnableCodeSigning=false -o /tmp/salahtimes-build
bash iOS/sign-simulator.sh /tmp/salahtimes-build/SalahTimes.iOS.app
```

[Microsoft's workload releases](https://github.com/dotnet/macios/releases) list the compatible workload set for each Xcode version.

To verify Adhan playback on a development device, use a Debug build or pass `-p:IncludeAdhanTestAudio=true` to a Release build. [Audio fixtures and recording rights](../Mobile/Audio/README.md)

## TestFlight

In Apple Developer → Certificates, Identifiers & Profiles, register the App Group `group.dk.salahtimes.ios` and the explicit widget App ID `dk.salahtimes.ios.widget`. Enable the **App Groups** capability on both the host App ID `dk.salahtimes.ios` and the widget App ID, and assign that same group to both. Create or regenerate one **App Store Connect** distribution provisioning profile for each ID, selecting the same team and Apple Distribution certificate. Install the host profile on the build Mac and download the widget profile to a private local path. The signing certificate and its private key must be in the Mac keychain. Both bundle IDs ship in the host's existing App Store Connect record.

On the Mac, set the certificate name and profile paths for the team, and choose a build number higher than the last one uploaded. The build passes the host's version and build number to the extension automatically.

```sh
dotnet publish iOS/SalahTimes.iOS.csproj -c Release -r ios-arm64 \
  -p:ArchiveOnBuild=true -p:BuildIpa=true -p:ApplicationVersion=2 \
  '-p:CodesignKey=Apple Distribution: TEAM NAME (TEAM_ID)' \
  '-p:CodesignProvision=Salah Times App Store' \
  "-p:WidgetProvisioningProfile=$HOME/Downloads/SalahTimesWidget.mobileprovision"
```

The build embeds the widget profile and signs its extension with the distribution identity. Verify the IPA before uploading it with Transporter. Replace the IPA path with the actual publish output.

```sh
check_dir=$(mktemp -d)
unzip -q /path/to/SalahTimes.iOS.ipa -d "$check_dir"
app="$check_dir/Payload/SalahTimes.iOS.app"
widget="$app/PlugIns/SalahWidget.appex"
codesign --verify --deep --strict "$app"
for bundle in "$app" "$widget"; do
  codesign -d --entitlements :- "$bundle"
  security cms -D -i "$bundle/embedded.mobileprovision" | plutil -extract Entitlements xml1 -o - -
done
```

The signed entitlements and embedded profile for each bundle must include `group.dk.salahtimes.ios` and the corresponding application identifier. After Apple processes the build, add it to the internal TestFlight group. On an iPhone, add both Home Screen widget sizes and the rectangular Lock Screen widget. Change the app city, language and Asr method, and compare the widgets’ countdowns with Today. Check the handoff at a prayer start and the local times in the medium timetable. Also check worldwide city search, the offline timetable and notification delivery.
