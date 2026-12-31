# Minecraft Control Center

Open **Minecraft** beside **Add Server** on the Synix dashboard. The list at the top contains only Minecraft servers. Choose one to manage it, or select a Minecraft row on the dashboard and click **Minecraft panel**.

- **New server** opens the server software picker. It opens automatically when you have no Minecraft servers. Minecraft uses its own setup and installer. It does not require SteamCMD, a Steam account or a Steam app ID. Use **Add Server** for other games.
- **Import server** adds an existing server folder. Choose the folder containing `Start.bat` for Java or `bedrock_server.exe` for Bedrock, then confirm the edition and ports. Synix reads the world settings and existing ports in `server.properties`. If a port is missing, you can enter it before importing. The original server files stay in place.

## 1. Pick the server that fits your players

![The Synix server picker groups nine choices by edition and type of add-on.](images/minecraft-server-types.png)

| What you want | Choose | What to check |
| --- | --- | --- |
| Classic Java survival or creative play | Vanilla | World data packs are available from Java 1.13. |
| A particular mod or modpack | Fabric, Quilt, Forge or NeoForge | Match the project's Minecraft version and loader. Some packs also specify an exact loader build. |
| Java plugins | Paper or Purpur | Read the plugin's supported server and Minecraft versions. |
| A server with parallel regions | Folia | Use plugins that [declare Folia support](https://docs.papermc.io/paper/dev/folia-support/). |
| Players using Bedrock Edition | Bedrock | Choose Bedrock behavior and resource packs. |

![The Java setup for a NeoForge server, with the Minecraft release and required Java version together.](images/minecraft-setup.png)

1. In **Server & version**, name the server and choose an empty folder or keep the default. You can also set the message players see.
2. For Java, check **Minecraft version**, **Loader or server build** and **Required Java**. The new-server picker can suggest an earlier release if the latest one has no compatible build. Compare it with your modpack. NeoForge lists which versions have stable and beta builds. Vanilla and Bedrock need no loader build.
3. In **World & network**, set the world name, seed, game mode, player limit and ports. Java includes a memory limit, optional query and RCON settings. Bedrock has separate IPv4 and IPv6 ports.
4. Optionally set up backups, updates and restarts in **Automation** or notifications in **Discord**. You can go straight to **Review** to keep the defaults.
5. Confirm the software, world, ports and folder. Click **Install server**. If Synix asks to install a compatible Java runtime, review the prompt.

![Review shows the selected software, world, ports and folder before installation.](images/minecraft-review.png)

The Minecraft panel shows the current step and elapsed time. After setup it opens your server overview. You can add content before starting the server. If installation fails, check server history and use **Install / update** on the saved server to retry.

## 2. Check the server

![Pine Valley, an example Fabric server, showing the selected build, port, memory limit and controls.](images/minecraft-overview.png)

- **Server setup** lets you change the game's settings. To change versions, back up the server, save the new version in setup and use **Install / update**.
- **Settings & files** lets you edit `server.properties` and supported configuration files.
- **Worlds** shows the active world. Check this before importing content that changes a world.
- **Console** shows output as the server starts. **Connection details** shows players' connection information.

## 3. Install content

Stop the server before making server changes. For an existing world, make a full backup first. Run Synix as a standard Windows user for imports.

![The Fabric content library with category tabs, file import, catalog search and version checks.](images/minecraft-content-library.png)

1. Open **Add content** in the Minecraft panel. From the main dashboard, **Server Options → Mod & Plugin Manager** goes straight to the same content library. The categories follow your selected server type.
2. Choose a category. **Browse Modrinth** loads projects for your Minecraft version and loader. Search by name or select a result and choose a matching release. The search box on the main library page filters files already installed.
3. For local downloads, use **Choose files** or drop files on the list. You can select JARs and ZIPs containing add-on JARs together for one review and one undo. **Choose folder** reads JARs from that folder or its matching `mods` or `plugins` subfolder. Import complete modpacks and ZIPs with configuration files individually. Leave the archives zipped.
4. Check the proposed paths, version changes and dependency warnings. For individual Modrinth mods and plugins you can include required dependencies. Optional server mods are a separate choice for packs.
5. Apply the changes, then start the server and check **Console**. Some mods also require players to install matching client files.

| Content | Where it goes |
| --- | --- |
| Mod or plugin JAR | The selected loader's `mods` or `plugins` folder. Select a JAR and click **Disable** or **Enable** to change whether it loads. |
| Modrinth `.mrpack` or supported server ZIP | Server files are reviewed together. The library shows the installed mods individually. For a CurseForge manifest that requires restricted downloads, use the author's server ZIP when available. |
| Java data pack ZIP | The active world's `datapacks` folder. The ZIP needs `pack.mcmeta` and a `data` directory at its root. |
| Bedrock `.mcpack`, `.mcaddon` or ZIP | Synix registers behavior and resource packs with the active world. Check the dependencies and supported game versions supplied by the author. |
| Java shader ZIP | Select **Choose profile** and pick the player's `.minecraft` or launcher instance folder on this PC. Activate the pack in a compatible client such as Iris. Each player chooses their own shaders. |
| Java resource pack ZIP | Install it for this player or offer it on join. For server sharing, use a direct public HTTPS link to the exact ZIP. Synix can use the link from Modrinth. Requiring players to accept is optional. |

### If the category you want is missing

- For a Java mod, match the loader named by the author. For example, select Minecraft **1.21.1** and **NeoForge** for a mod marked “NeoForge 1.21.1”. A Fabric download for the same Minecraft release may require different software.
- For a plugin, choose a supported plugin server. Existing profiles identified as Spigot, Bukkit or Sponge also get plugin folders and catalog filters. Those three profiles are for existing installations.
- Vanilla supports data packs on compatible releases. Bedrock uses its own add-ons. Shaders run on each player's PC.
- If a project appears without a matching file, check the release and loader together. A project may list both while supporting them in different downloads.

## 4. Fix a startup problem

1. Open **Diagnostics** and **Console**. For mods or plugins, select **Check versions** in the library. Check for a missing dependency, a duplicate ID, a client-only mod or the wrong loader.
2. Stop the server. Disable the newly added JAR or open **Change recovery** to review and undo the server file changes. Synix checks for edits made since the import.
3. Use **Backups** to restore a complete world if it changed after startup. Server recovery does not touch a player's local shader or resource pack files.
