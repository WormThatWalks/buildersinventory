# Builder's Inventory

A tabbed base-logistics panel for [Vintage Story](https://www.vintagestory.at/). It opens
alongside your inventory near tagged storage, letting you pull items into and dump items back
from your hotbar/backpack **without walking chest to chest**. It does **not** expand your carry
capacity — reach is deliberately limited so it stays a convenience, not a portable warehouse.

## Features

- **Tag containers** (look at one + press `N`) — any container qualifies, vanilla or modded.
- **Tabbed panel** (`B`) — one tab per tracked container, opening beside the vanilla inventory.
- **Distance gate** — a cylinder around you; out-of-range containers stay as tabs but grey out
  and can't be accessed, so it never becomes remote storage.
- **Out-of-combat gate** — taking damage blocks opening and closes the panel.
- **Two-way transfers** — pull and put, each independently toggleable.
- **Immersive Mouse Mode aware** — the panel doesn't steal your cursor when that setting is on.
- **Zero required dependencies.** [ConfigLib](https://mods.vintagestory.at/configlib) is
  supported as an optional in-game settings menu, but the mod runs fine without it.

## Controls

| Key | Action |
|-----|--------|
| `B` | Open / close the panel |
| `N` | Tag / untag the container you're looking at |

Both are rebindable in **Settings → Controls**.

## Configuration

Settings live in `ModConfig/buildersinventory.json` (server-authoritative on multiplayer).
With ConfigLib installed they're also editable in-game via the pause menu.

| Field | Default | Meaning |
|-------|---------|---------|
| `RadiusHorizontal` | 7 | Cylinder reach to the sides, in blocks (1–64) |
| `RadiusVertical` | 15 | Cylinder reach up/down, in blocks (1–128) |
| `MaxTaggedContainers` | 3 | How many containers you can tag at once (1–99) |
| `AllowTake` | true | Allow pulling items *from* containers |
| `AllowPut` | true | Allow dumping items *into* containers |
| `RequireOutOfCombat` | true | Block/close the panel while in combat |
| `CombatCooldownSeconds` | 6 | Seconds after taking damage before access returns (0–60) |

## Building

Requires the .NET SDK and a Vintage Story install. Point `VINTAGE_STORY` at your game
directory, then:

```sh
./build.sh          # builds, zips to dist/, and deploys to the dev Mods folder
./build.sh nodeploy # build + zip only
```

## License

[MIT](LICENSE)
