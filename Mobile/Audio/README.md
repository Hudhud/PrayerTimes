# Adhan audio

Debug builds use two synthesized test fixtures in this directory. The 20-second WAV tests notification delivery and Settings preview. The 4:06 AAC/M4A tests explicit full playback, including stopping and interruption. Both fixtures are generated sine tones and contain no sampled recording. To use them on a device with a Release build, pass `-p:IncludeAdhanTestAudio=true`.

The selected release recording is Sheikh Ali Ahmad Mulla’s 4:06 Makkah Adhan, listed as Ali Ibn Ahmad Mala. Permission to edit and redistribute the recording is pending. Before packaging it, document the rights holder’s authorization and attribution here, audition a 15–25 second excerpt ending at a natural phrase boundary, and confirm whether the recording is appropriate for Fajr. [Assabile recording listing](https://www.assabile.com/adhan-call-prayer/makkah)

Ordinary Release builds omit audio. Once the assets are cleared, set both `AdhanAlertAsset` (a PCM WAV under 30 seconds) and `AdhanFullAsset` (an AAC-encoded M4A) to the prepared files when building each app. The bundle names are `adhan-alert.wav` and `adhan-full.m4a` on both platforms.
