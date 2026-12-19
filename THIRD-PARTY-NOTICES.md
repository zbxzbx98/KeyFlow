# Third-party notices

## Interception v1.0.1

- Project: Interception — The Interception API aims to build a portable programming interface that allows one to intercept and control a range of input devices.
- Author / copyright: © 2008 Francisco Lopes (oblitum)
- Source: https://github.com/oblitum/Interception
- Release used: v1.0.1 (official `Interception.zip`, downloaded from the project's GitHub Releases)
- Local copies:
  - `vendor/interception/Interception.zip` — unmodified official release archive.
  - `vendor/interception/extracted/Interception/` — extracted archive contents.
  - `dist/KeyFlow/interception.dll` — x64 library from the archive, loaded dynamically by KeyFlow.
  - `dist/KeyFlow/Driver/install-interception.exe` — official command-line installer from the archive.
  - `dist/KeyFlow/Driver/LGPL-3.0.txt` — non-commercial license text from the archive.
  - `vendor/interception/extracted/Interception/library/interception.h` — API header from the archive (source tree only; not needed in the release package).

### License note

Interception is dual-licensed. According to its README, for non-commercial purposes the library and source code are licensed under LGPL, with the right to distribute the related binary assets (drivers and installers) when communication with drivers happens solely through the library and its API. KeyFlow calls the bundled `interception.dll` through its public API and does not embed or modify the driver source. Commercial use requires one of the commercial licenses offered by the project author. See the official licenses included in the archive and the project repository for details.

KeyFlow is not affiliated with or endorsed by the Interception project.

KeyFlow itself is Copyright (c) 2026 zbxzbx98 and licensed under the PolyForm Noncommercial License 1.0.0 (see `LICENSE`). That license does not replace or alter the separate license terms of Interception or any other third-party component.
