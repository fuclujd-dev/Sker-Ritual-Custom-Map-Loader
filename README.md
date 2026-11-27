# Sker Ritual Custom Map Loader & Map Studio

A standalone, zero-BepInEx **Custom Map Loader** (`SkerCustomMaps_Portable`) and **Unity `6000.0.60f1` Creator Kit** (`SkerMapStudio_CreatorKit`) for **Sker Ritual**.

- Browse and download community `.skermap` packages from **mod.io** (`https://mod.io/g/skerritualcustom`) directly inside Sker Ritual's native **Play → Map Selection** menu.
- Build and package custom Horde maps in minutes with one-click anchors, NavMesh baking, validation, and `.skermap` export.

---

## For Players (Playing Custom Maps)

1. Download **`SkerCustomMaps_Portable.zip`** from the [Releases](https://github.com/fuclujd-dev/Sker-Ritual-Custom-Map-Loader/releases) page.
2. Extract it anywhere (e.g., `SkerCustomMaps_Portable\`).
3. Run **`SkerCustomMapsLauncher.exe`**.
   - Auto-detects your Steam `Sker Ritual` installation (or asks once if installed in a custom path).
   - Leaves your base game files completely clean when the game closes.
4. In Sker Ritual's main menu, open **Play → Solo / Private → Map Selection**:
   - Click **`[+] COMMUNITY MAPS (MOD.IO)`** → **`Fetch mod.io`** to browse and install community maps with one click, **or**
   - Drop any `.skermap` / `.bundle` file directly into the `CustomMaps\` folder next to `SkerCustomMapsLauncher.exe`.
5. Select any `[CUSTOM] <Map Name>` entry in the native map list and play!

---

## For Map Creators (Making & Sharing Maps)

1. Install **Unity `6000.0.60f1`** via Unity Hub (*Installs → Install Editor*).
2. Download **`SkerMapStudio_CreatorKit.zip`** from [Releases](https://github.com/fuclujd-dev/Sker-Ritual-Custom-Map-Loader/releases) and unzip it.
3. In **Unity Hub → Projects**, click **`Add` → `Add project from disk`** and select the unzipped **`SkerMapStudio_Template`** folder (the folder containing `Assets`, `Packages`, and `ProjectSettings`).
4. Click the project in Unity Hub to open it (`HDRP 17.0.4` and `AI Navigation 2.0.9` are pre-configured).
5. In Unity's top menu, open **`Sker Tools > Map Studio`**:
   - **Tab 1 — Scene & Palette:** Click **Create New Starter Map Scene**, then place `Sker_PlayerSpawn`, `Sker_EnemySpawner_*`, `Sker_Door_<Label>_<Cost>`, `Sker_WallBuy_<Weapon>_<Cost>`, `Sker_Perk_<Name>_<Cost>`, `Sker_WeaponCache_950`, `Sker_AmmoCrate_500`, `Sker_LifeToken_1500`, `Sker_PowerSwitch`, `Sker_SuperCharger_5000`, and `Sker_Difficulty`.
   - **Tab 2 — Validate & Build:** Fill in your map metadata, click **1. Validate Map** → **2. Bake NavMesh** → **3. Capture Preview** → **4. Build `.skermap` Package**.
   - **Tab 3 — Upload (`mod.io`):** Upload your `.skermap` to [mod.io/g/skerritualcustom](https://mod.io/g/skerritualcustom) so players can download it directly in-game.

![Sker Map Studio in Unity 6000.0.60f1](docs/sker_map_studio.jpg)
