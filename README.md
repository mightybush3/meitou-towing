# Meitou Towing

**Requires the Meitou client. This is not a vanilla Kenshi mod.**

Articulated towing for Kenshi on Meitou 0.49.1: a Vehicle Framework (VF) vehicle tows a separate VF vehicle through a hitch.
Planned towables are trailers, mobile prisons, turret platforms and, later, mobile bases.

**Status:** design spike only. There is no mod code yet. Read [docs/design-spike.md](docs/design-spike.md) for the findings, the
options compared, and the recommended MVP (one trailer behind the Meitou-Vehicles runabout).

## About this project: AI made

All of the code in this repository was written by AI, and it's heavily vibe coded. Most of the ideas, design and
balancing are mine.

It's 100% open source. Anyone, human or otherwise, is free to use it, change it and build on it under the terms in
[LICENSE](LICENSE).

Two favors I'd ask, though they aren't conditions:

- **Credit me** with a link to this repository if you use my ideas.
- **Show me what you make.** Open an issue here with a link, so I can follow your progress.

If you can do what the AI and I are doing, but 10x better, please do. I'd love to see it.

## Related projects

| Project | Why it matters here |
|---|---|
| `../Meitou-Harness` | Our animal-drawn VF cart. Its Harmony patterns (drive gate, seat guard) are reused. |
| `../Meitou-Mounts` | Our animal carts. `src/CartCages.cs` is the cage system the mobile prison builds on. |
| `../Meitou-Vehicles` | The runabout, the first tower. |
| `../Meitou-Harness/upstream/VehicleFramework` | VF clone (AGPL). Read its docs and public API only. Copy no code. |

## Rules for this repo

- Read only outside this folder. Never write under the Meitou install folder, your Steam library (Kenshi and the Workshop) or the Blender install.
- VF and Mad Beep: use the docs and the public API, and copy no code. Where the spike names a VF internal, it is only to say what a
  Harmony patch or an upstream request would have to touch.

## Build

Copy `Local.props.example` to `Local.props` (gitignored) and set the two paths in it, then:

```sh
dotnet build MeitouTowing.csproj -c Release           # out/MeitouTowing/
dotnet test tests/MeitouTowing.Tests.csproj -c Release
```

## Licence

AGPL-3.0 (`LICENSE`), because this project links Vehicle Framework (VF). It is for local use; if it is ever distributed, its source
must go with it.

## Attribution

- Meitou Vehicle Framework and Mad Beep by deseven (Ivan Novohatski, https://d7.wtf/), AGPL-3.0. VF is used through its public API
  and referenced from the installed Workshop build; no VF or Mad Beep code is copied. VF's own third-party notices are in its
  `mod/THIRD_PARTY_NOTICES.md`.
- [Meitou Client](https://github.com/VlcekM/MeitouClient) (the engine) by VlcekM, GPL-3.0.
