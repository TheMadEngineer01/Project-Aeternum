# Project Aeternum: The Legacy of Infinity

## IE Mod: Definitive Edition — v1.0.0

*Preserve the past. Perfect the present. Engineer the future.*

[![License: CC BY-SA 4.0](https://img.shields.io/badge/License-CC_BY--SA_4.0-lightgrey.svg)](https://creativecommons.org/licenses/by-sa/4.0/)
![Version](https://img.shields.io/badge/Version-1.0.0-blue)
![Platform](https://img.shields.io/badge/Platform-Windows_x64-blue)
![Game Build](https://img.shields.io/badge/PoE-3.10.0.90434-gold)

---

## About Project Aeternum

IE Mod: Definitive Edition represents the continuation,
historical preservation, reconstruction, and modernization
of the original IE Mod and its subsequent forks and
continuations for Pillars of Eternity.

Project Aeternum establishes a continuum of development
connecting the contributions of the original developers
with the technical capabilities of modern Pillars of Eternity.

### Highlights

- Historical IE Mod and IE Mod Rewrite functionality.
- Modernized configuration interface with thirteen categories.
- Keyboard, mouse, and controller navigation.
- Bidirectional input-method switching.
- Title-screen and mid-session configuration access.
- Real-time with pause and turn-based compatibility.
- Runtime referencing of native game artwork.
- Optional historical console and achievement eligibility controls.
- Deterministic build configuration.
- Publicly available source code.

## Official Distribution

**Nexus Mods:**

https://www.nexusmods.com/pillarsofeternity/mods/504

Players seeking the compiled, installable modification
should download the main distribution package from Nexus Mods.

This repository contains the public source-code distribution.

## Verified Compatibility

| Component | Version |
|---|---|
| IE Mod: Definitive Edition | 1.0.0 |
| Pillars of Eternity | 3.10.0.90434 |
| Distribution | Standalone GOG |
| Operating system | Windows x64 |
| Runtime | Unity Mono |
| Mod loader | BepInEx 5.4.23.6 |

Other distribution builds, operating systems, and combinations
with third-party modifications remain outside the formally
verified compatibility scope.

## Documentation

- [Installation and removal instructions](INSTALL.md)
- [Comprehensive feature documentation](FEATURES.md)
- [Release history and changelog](CHANGELOG.md)
- [Historical attribution and scoped licensing](ATTRIBUTION.md)
- [CC BY-SA 4.0 license](LICENSE)

## Build on Windows

Use Visual Studio MSBuild with the .NET Framework 4.7.2
targeting pack.

A legitimate installation of Pillars of Eternity
3.10.0.90434 and the official BepInEx 5.4.23.6
Windows x64 loader are required.

Official BepInEx release:

https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6

From the source directory, open Developer PowerShell
for Visual Studio and execute:

```powershell
$gameRoot = Read-Host "Pillars of Eternity game folder"
$loaderCore = Join-Path $gameRoot "BepInEx/core"
MSBuild .\Bootstrap\NewIEMod.csproj /t:Rebuild /p:Configuration=Release /p:NewIEModLoader=BepInEx "/p:GameRoot=$gameRoot" "/p:BepInExCorePath=$loaderCore"
```

The project writes both assemblies to:

`artifacts/BepInEx/Release`

Consult the [installation guide](INSTALL.md) for the
runtime directory layout.

## Engineering and Verification

Project Aeternum employs a structured software engineering
methodology encompassing historical analysis, architectural
assessment, implementation, configuration management,
automated testing, human-performed verification,
regression testing, and distribution-package inspection.

Verification activities have included controller navigation,
input-method switching, both official combat modes,
mid-session configuration access, save and reload integrity,
runtime artwork resolution, and clean installation.

These results are limited to the documented verification
scope and do not constitute a guarantee of compatibility
with every gameplay scenario or modification.

## Artificial Intelligence — Development Transparency

Project Aeternum utilizes OpenAI's ChatGPT and Codex
throughout its software engineering lifecycle.

Generative AI has contributed substantially to historical
analysis, implementation, documentation, testing,
verification, and release preparation.

These activities are conducted under human engineering
direction, oversight, hands-on testing, and release review.

The Mad Engineer remains responsible for the project's
technical direction, published software, and maintenance.

## Historical Preservation and Acknowledgments

Project Aeternum would not exist without the contributions
of the original IE Mod developers and subsequent maintainers.

Special acknowledgment extends to:

- Bester and the original IE Mod development team.
- GregRos and the Patchwork contributors.
- BluesKutya and the historical continuation contributors.
- SiliconMage, creator of IE Mod Rewrite, for his
  contributions and explicit written permission to
  continue and modernize his work.
- Every historical contributor, tester, and community
  member who helped establish the IE Mod ecosystem.

The complete contributor and historical licensing record
is available in [ATTRIBUTION.md](ATTRIBUTION.md).

## License and Intellectual Property

Original Definitive Edition contributions and applicable
adaptations are licensed under Creative Commons
Attribution-ShareAlike 4.0 International.

Historical licensing notices and separately licensed
materials retain their applicable terms.

The ten original fantasy-name lists under `Data/Names`
carry CC BY-SA 2.0 Generic.

See [ATTRIBUTION.md](ATTRIBUTION.md) for the complete
scoped licensing and attribution information.

Obsidian Entertainment's intellectual property remains
the property of its respective rights holders.

No proprietary game assemblies or artwork are distributed
with this project.

Project Aeternum is distributed free of charge.
Project monetization is disabled.

## Obsidian Entertainment Notice

IE Mod: Definitive Edition isn't endorsed by Obsidian Entertainment, Inc. and doesn't reflect the views or opinions of Obsidian Entertainment, Inc. or anyone officially involved with making Pillars of Eternity. Pillars of Eternity and Obsidian Entertainment and all related logos are trademarks or registered trademarks of Obsidian Entertainment, Inc. Pillars of Eternity © 2015 Obsidian Entertainment, Inc.

[Obsidian Entertainment Community Guidelines for IP Usage](https://www.obsidian.net/legal/ip-use)

## Project Maintainer

**The Mad Engineer (TheMadEngineer01)**

Software Engineer, Systems Engineer, INCOSE-certified
Associate Systems Engineering Professional (ASEP),
and independent mod developer.

---

## PROJECT AETERNUM

### THE LEGACY OF INFINITY

*Preserve the past.*

*Perfect the present.*

*Engineer the future.*

**Let the legacy endure.**