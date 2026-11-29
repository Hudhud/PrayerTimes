# Salah Times

Worldwide prayer timetables with city search and Danish postcode search. The ASP.NET Core site and Android app use .NET 10 and share local astronomical calculations. Dates and displayed times follow the selected place. The interface defaults to Danish, with English available in the website header and Android settings.

## Run locally

Install the .NET SDK from [global.json](global.json).

```sh
dotnet restore PrayerTimes.sln --locked-mode
dotnet run --project Web
```

## Verify

```sh
dotnet test PrayerTimes.sln --configuration Release
```

The regression fixture covers six places and selected calendar and bright-night boundaries from the 2026 cutover (`dc61543`). Its expected times reflect the change from a fixed three-minute addition to rounding up to a whole minute. Use separate source timetables when evaluating an intentional change to calculation rules.

Run the browser checks after a Release build.

```sh
cd Tests/Browser
npm ci
npx playwright install --with-deps chromium webkit
npm test
```

## Deploy

The deployment publishes a self-contained Windows x86 build for the ASP.NET Core IIS hosting module. The website uses the shipped place index and caches timetables by coordinates, time zone, date, and Fajr and Isha angles. Logs go outside `wwwroot` and stay out of Git and the publish bundle.

CI publishes the locked Windows release once and keeps the revision-labelled package with the workflow run. The production job deploys that package, then CI checks the public prayer times, postcode picker and calculation method. See [Web release recovery](docs/web-release-recovery.md) for failed deployments and restoring a known-good package.

Use the [mobile beta release guide](docs/mobile-beta-releases.md) to set up GitHub Actions for Google Play Internal testing and TestFlight.

## Website analytics

Google Analytics is off by default. Before enabling it, the property owner must turn off Enhanced Measurement on the web stream, disable automatic event detection on the Google tag, and review connected tags and destinations for any additional collection. In authorized staging, set `Analytics__MeasurementId` to the test stream ID and `Analytics__Enabled=true`. Exercise Danish and English timetable and search pages, internal navigation, the place picker, and consent withdrawal. Verify that the page details in measurement requests use broad categories, generic titles and at most a site origin as referrer. Check the query string, event parameters, and request headers for place slugs, postcodes, search terms, and full visitor URLs.

After verification, set `Analytics__Enabled=true` in the hosting environment to load the tag for visitors who have allowed analytics. The local Playwright server enables this setting for the consent tests and those tests intercept third-party requests. If the verification fails or has to be repeated after a tag setting changes, turn off measurement with `Analytics__Enabled=false`.

## Evaluate local prayer-time calculations

Astronomy Engine powers the shared calculation in `Calculation`. The Android app runs it on the device and the website runs it on the server. The calculator places Dhuhr after the solar disk clears the meridian. Both Asr conventions use apparent solar altitudes for the reference shadow at noon and the afternoon shadow. Fajr and Isha use configurable twilight angles. The Danish default is 18° and 17°. The shared calculation supplies a small set of country defaults, with 18° and 17° as the general fallback. If a solar event is absent on a bright night or polar day, its time is left blank and reminders are skipped for that event. Calculated times round up to the next whole minute when they include fractional minutes.

Run the comparison against saved reference times that use Salah Times' current city coordinates and displayed time conventions.

```sh
dotnet run --project Tools/PrayerTimeComparison --configuration Release -- reference.json
```

The JSON file contains an array of objects with these fields.

| Field | Format |
| --- | --- |
| `city` | City slug from `PrayerCities.cs` |
| `date` | Danish calendar date in `yyyy-MM-dd` |
| `sunrise`, `dhuhr`, `asr`, `asrHanafi`, `maghrib` | Displayed Danish time in `HH:mm` |
| `fajr`, `isha` | Displayed time in `HH:mm`, or `null` when the site shows dashes |
| `ishaDayOffset` | `0` on the row's date, `1` after midnight, or `null` when Isha has no regular time |

The report lists coverage per city and month, availability differences, and signed differences in minutes. Positive values mean the calculation is later than the reference. The 2026 cutover comparison covered all 1,460 city-days for the four established cities. Displayed times differed by at most one minute and both providers agreed on the dates with missing Fajr or Isha. Repeat the comparison when changing calculation rules.

## Local place search

Place search uses the installed place snapshot.

The place index is a filtered, combined copy of the GeoNames [Danish place export](https://download.geonames.org/export/dump/DK.zip) and [Danish postal export](https://download.geonames.org/export/zip/DK.zip), used under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). The four established URLs use their existing coordinates. The snapshot can be refreshed with the source ZIP files.

```sh
python3 Tools/PlaceData/import_geonames.py places.zip postal.zip Web/wwwroot/data/prayer-places.json
```

Worldwide city search adds the GeoNames [cities5000 export](https://download.geonames.org/export/dump/cities5000.zip), [country names](https://download.geonames.org/export/dump/countryInfo.txt), and [first-level regions](https://download.geonames.org/export/dump/admin1CodesASCII.txt), also under CC BY 4.0. The Android app includes both indexes for offline search. Refresh the worldwide city index with:

```sh
python3 Tools/PlaceData/import_world_cities.py cities5000.zip countryInfo.txt admin1CodesASCII.txt Web/wwwroot/data/prayer-cities-world.json
```

Both importers check IDs, coverage, coordinates and time zones before writing. They use Python 3.9 or later with an IANA time zone database. Install Python's `tzdata` package if your system does not provide one. Verify the shipped files with `python3 -B Tools/PlaceData/validate_catalogs.py Web/wwwroot/data`. Record the source download dates or SHA-256 checksums when refreshing either snapshot. Deploy or roll back the snapshots and website together.

City and postal-code suggestions use the server's copy of the indexes. For geolocation, the browser downloads a compressed catalog with the IDs, names and coordinates of named places. The server generates it from the same snapshots used for routes and sends a content-based ETag so browsers can revalidate it across releases. The browser matches the user's coordinates locally and opens the nearest named place's shareable URL. After the user enables that mode, the browser can update the place when they return, while it still has location permission. The user can turn off automatic location or choose a place manually.
