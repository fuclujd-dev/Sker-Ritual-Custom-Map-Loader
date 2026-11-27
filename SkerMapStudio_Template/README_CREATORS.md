# Sker Map Studio — Creator Kit

Build custom Horde maps for **Sker Ritual** with zero setup hunting.

## 1. Open in Unity
- Install **Unity `6000.0.60f1`** via Unity Hub.
- Click **Open** and select this `SkerMapStudio_Template` folder.
- HDRP (`17.0.4`) and AI Navigation (`2.0.9`) are already pre-configured.

## 2. Build Your Map
1. In Unity's top menu, open **`Sker Tools > Map Studio`**.
2. On **Tab 1 (Scene & Palette)**, click **Create New Starter Map Scene** (or open your own scene).
3. Use the one-click buttons to place:
   - `Sker_PlayerSpawn` (under `Spawners`)
   - `Sker_EnemySpawner_1`, `Sker_EnemySpawner_2`, ... (under `Spawners`)
   - `Sker_Door_<Label>_<Cost>` (under `BuyableDoors`)
   - `Sker_WallBuy_<Weapon>_<Cost>`, `Sker_Perk_<Name>_<Cost>`, `Sker_WeaponCache_950`, `Sker_AmmoCrate_500`, `Sker_LifeToken_1500`, `Sker_PowerSwitch`, `Sker_SuperCharger_5000` (under `Interactives`)

## 3. Validate, Bake & Export `.skermap`
1. Go to **Tab 2 (Validate & Build)**.
2. Fill in **Map ID**, **Display Name**, **Author**, **Version**, and **Description**.
3. Click **1. Validate Map** -> **2. Bake NavMesh** -> **3. Capture Preview** -> **4. Build `.skermap` Package**.
4. Drop the generated `<map_id>.skermap` into `SkerCatacombs_Portable\CustomMaps\` (or enable **Copy to CustomMaps/ on Build**).
5. Launch `SkerCatacombsLauncher.exe`, click **Play -> Solo** in Sker Ritual's native menu, and select your map!

## 4. Share on mod.io
- Upload your `.skermap` package to **mod.io** (using **Tab 3** or the mod.io website) so players can browse and install it directly inside the game's **Community Maps (mod.io)** browser.
