# Sker Ritual Custom Map Loader & Map Studio

> **Official Download & Workshop Hub:** **[https://skerworkshop.xyz/](https://skerworkshop.xyz/)**
>
> All current releases (**Sker Custom Maps Loader v1.7.0 — Public Beta**), the **Sker Map Studio Creator Kit**, and the community `.skermap` map catalog are now hosted on **[skerworkshop.xyz](https://skerworkshop.xyz/)**.

A standalone, zero-BepInEx **Custom Map Loader** (`SkerCustomMapsLoader_v1.7.0.zip`) and **Unity `6000.0.60f1` Creator Kit** (`SkerMapStudio_CreatorKit.zip`) for **Sker Ritual (Steam)**.

- Browse and download community `.skermap` packages from **Sker Workshop** directly inside Sker Ritual's native **Play → Map Selection** menu (no mod.io API key required).
- Build and package custom Horde maps in minutes with one-click anchors, NavMesh baking, validation, and `.skermap` export.

---

## For Players (Playing Custom Maps)

1. Download **`SkerCustomMapsLoader_v1.7.0.zip`** from **[https://skerworkshop.xyz/](https://skerworkshop.xyz/)**.
2. Extract it to a user-writable folder outside your `Sker Ritual` game directory.
3. Run **`SkerCustomMapsLauncher.exe`**.
   - Auto-detects your Steam `Sker Ritual` installation (or asks once if installed in a custom path).
   - Leaves your base game files completely clean when the game closes.
4. In Sker Ritual's main menu, open **Play → Map Selection → Sker Workshop** to browse and download custom maps, **or** drop any `.skermap` file into the `CustomMaps\` folder next to `SkerCustomMapsLauncher.exe`.
5. Select any custom map in the map list and play!

---

## For Map Creators (Making & Sharing Maps)

1. Install **Unity `6000.0.60f1`** via Unity Hub (*Installs → Install Editor*).
2. Download **`SkerMapStudio_CreatorKit.zip`** from **[https://skerworkshop.xyz/#creators](https://skerworkshop.xyz/#creators)** and unzip it.
3. In **Unity Hub → Projects**, click **`Add` → `Add project from disk`** and select the unzipped template folder (the folder containing `Assets`, `Packages`, and `ProjectSettings`).
4. Click the project in Unity Hub to open it (`HDRP 17.0.4`, `AI Navigation 2.0.9`, and `Assets/SkerKit` are pre-configured).
5. In Unity's top menu, open **`Sker Tools > Map Studio`** to place spawns, doors, wallbuys, perks, and power switches, then bake NavMesh and export `.skermap`.
6. Submit your `.skermap` to the community catalog on **[https://skerworkshop.xyz/](https://skerworkshop.xyz/)** via **Submit Map**.
