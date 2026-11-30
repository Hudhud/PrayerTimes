# Adhan audio

The apps bundle Sheikh Ali Ahmad Mulla’s 4:06 Makkah Adhan from Masjid al-Haram, listed as Ali Ibn Ahmad Mala. The Salah Times maintainer confirmed on 2026-11-30 that Salah Times may distribute the full recording and use a short excerpt as an alert on iOS and Android. [Assabile catalog entry](https://www.assabile.com/adhan-call-prayer/makkah)

The source copy runs 246.412 seconds and has SHA-256 `21814bbe0e34e634894b484c1b9a810d9980331ee51fe19bf0274920191c6271`. [Source MP3 mirror](https://github.com/Kiwifu/adhan-mp3/blob/b9180a2bb769f74cff8e378ef2cc7aaf8db5cd5b/Ali_Ibn_Ahmad_Mala_1_-_Al_Haram_Al_Maki_%28%D8%B9%D9%84%D9%8A_%D8%A8%D9%86_%D8%A3%D8%AD%D9%85%D8%AF_%D9%85%D9%84%D8%A7_-_%D8%A7%D9%84%D8%AD%D8%B1%D9%85_%D8%A7%D9%84%D9%85%D9%83%D9%8A%29.mp3)

- `adhan-alert.wav` is a 17.4-second PCM clip from 0.60 to 18.00 seconds. It contains the opening takbīr and ends in the pause before the next phrase. The last 150 milliseconds fade out. The opening is common to the calls for each prayer, including Fajr.
- `adhan-full.m4a` is an AAC-LC encode of the full Makkah recording for tap-to-play. The catalog lists the Fajr-specific call separately. [PrayerTime Live Adhan catalog](https://prayertime.live/adhan)

For synthetic-audio testing in any configuration, pass `-p:IncludeAdhanTestAudio=true`. The two `-test` files are generated sine tones. To override both bundled files, set `AdhanAlertAsset` to a PCM WAV under 30 seconds and `AdhanFullAsset` to an AAC-encoded M4A.
