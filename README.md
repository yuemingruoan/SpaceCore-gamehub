# SpaceCore for GameHub (`com.gamehub.stardew.spacecore`)

Native GameHub core extension framework for Stardew Valley 1.6.15+, built strictly on `GameHub.ModRuntime` and `Lib.Harmony` with **zero SMAPI dependency**.

Inspired by [spacechase0/StardewValleyMods SpaceCore](https://github.com/spacechase0/StardewValleyMods).

## Features

- **Custom Skills Framework**: register custom skills with custom XP curves, read/write/add XP persisted cleanly inside `Farmer.modData`, receive level-up events, and display custom skills inside `SkillsPage`.
- **Extended SpaceEvents**: `ActionActivated` (`GameLocation.performAction`), `ItemEaten` (`Farmer.doneEating`), `AfterGiftGiven` (`NPC.receiveGift`), `SkillLevelUp`, and string-keyed generic event listeners.
- **Custom Asset & Serializer Hooks**: register XML serializer extension types (integrated cleanly with `SaveGame` serializers), dynamic custom properties, and custom asset loaders/editors layered over `IGameHubEvents.AssetRequested`.
- **Public API**: exposes `ISpaceCoreApi` via `IGameHubModRegistry.RegisterApi(...)` (directly usable or via GameHub's duck-typed API proxy).

## License

Licensed under the Apache License, Version 2.0. See `LICENSE`.
