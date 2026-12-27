# Changelog

## [0.1.0] — Initial public release

- Independent Windows client for SvxReflector V2, based on the original SVXPLAYER v0.1 source.
- MP3/WAV streaming to individual talkgroups, manual playback and one-time/daily scheduling.
- Opus 16 kHz mono, configurable gain and pre/post-keying, stop and progress.
- Persistent settings and schedules using Windows DPAPI for AUTH_KEY; automatic connection/reconnection.
- Publication review: atomic settings writes, serialized scheduled transmissions, explicit connection/UDP failure handling, shutdown cancellation, non-modal scheduled errors, and no execution of daily jobs before their start date.
- Bilingual instructions, GPL-3.0-or-later, dependency notices, Windows x64 self-contained build and offline smoke tests.

Live reflector interoperability and clean physical-PC installation require operator validation. The GitHub Actions smoke test does not transmit RF or connect to an external reflector.
