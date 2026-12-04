# MOD-AC2Server Tool

Create and run a world for Asheron's Call 2: Fallen Kings on Windows with the .NET 10 Desktop Runtime. Keep `MOD-AC2Server Tool.exe` and its adjacent `server` folder together. Supply your own Fallen Kings game data from the original 2002 client.

Choose **Typical Creation** for guided questions and a review before launch. Choose **Moderate Creation** to enter or edit all settings at once.

1. Choose this PC's LAN IPv4 address. Use `127.0.0.1` for play on this PC only.
2. In Typical Creation, choose **Set up later** if you are unsure about internet play. To invite players over the internet now, choose **Set up now** and enter your public WAN IPv4 address. In Moderate Creation, the WAN field is optional.
3. Enter a world title and choose the folder containing `portal.dat`, `cell_1.dat`, and `local_English.dat`. The default UDP ports are `9000` and `9001`.
4. Select **Save & start**. Use **Copy LAN** or **Copy WAN** to share the corresponding endpoint. Use **Stop server** to end the session. The saved profile and its character data are stored together under `%LOCALAPPDATA%\MOD-AC2Server Tool\Worlds`.

The tool puts a mistyped address where it belongs and says so in the activity log: this PC's own address (such as `192.168.1.21`)
typed as WAN goes to LAN IPv4; a public address typed as LAN goes to WAN; and with a WAN address, `127.0.0.1` under LAN becomes this
PC's network address (wired before Wi-Fi). A private address (10.x, 172.16–31.x, 192.168.x) is never a WAN address, and an address
from 100.64 to 100.127 is your provider's shared one (carrier-grade NAT), which players on the internet cannot reach.

For WAN access behind a router, forward both UDP ports using the same external and internal port numbers to the selected LAN address. Allow the two ports for trusted players in Windows Firewall. Internet access requires a reachable public IP or an appropriate VPN. Direct UDP hosting trusts account names, so restrict access to players you trust. Check WAN access from a different network.

**Check WAN.** When a world with a WAN address starts (and whenever you press **Check WAN** beside Copy WAN), the tool sends the game's own login to the WAN address, as a player on the internet would, and says in Server activity what the answer means. The world's log shows it as `Login from ...: account 'wan-check'`; nothing is kept. If it does not answer, either the router does not forward the two UDP ports to the LAN address the world listens on yet, or the router does not pass its own public address back to your home network (NAT loopback: many home gateways don't, and then no PC at home can test the WAN address). The tool names the exact rule (for example *forward UDP ports 9000 and 9001 to 192.168.1.20*), says whether the router offers automatic port forwarding (UPnP), and warns when this PC is on the network twice (wired and Wi-Fi), since a router lists such a PC twice and the rule must name the address the world listens on. Test the WAN address from outside your home (a player on the internet, or a laptop on a phone's hotspot); on this PC and your home network, join with **Copy LAN**.

Players can paste the copied address into **Direct Servers** in MOD-AC2S Player and select **Join server**. From the game directory, the compatible Fallen Kings client also accepts `ac2client.exe --host ADDRESS --port PORT --account ACCOUNT --rodat on`.

## Hosting under an approved site name

Use **Approved game hostname** for a hostname you control or have permission from its operator to use, such as `play.example.com`. Add an A record pointing to the WAN IPv4 address and enter both values in the app; a typed `https://`, path or `:port` is dropped. The tool checks that the hostname resolves to that IPv4 before launch and uses the hostname in the shareable WAN endpoint. Players still connect to the game server on both forwarded UDP ports.

Cloudflare can manage DNS for that hostname. Set its A record to **DNS only** (grey cloud) for the tool's direct UDP hosting: a proxied
name (orange cloud) answers with Cloudflare's addresses, which carry web traffic but not the game's UDP, and the tool says so. A website
on the same domain keeps its own proxied records; give the game a name of its own, such as `play.example.com`. A separately configured Cloudflare Tunnel can route to an HTTP/WebSocket bridge, as Kingsland does. [Cloudflare DNS proxy status](https://developers.cloudflare.com/dns/proxy-status/) · [Cloudflare Tunnel WebSocket support](https://developers.cloudflare.com/cloudflare-one/faq/cloudflare-tunnels-faq/)

## Counts and saved worlds

The Known Worlds directory refreshes the Kingsland player count once a minute. A world without a public count shows **Count unavailable**. The **Your server** card reports how many characters are currently in the world started from this window.

Use **Saved worlds** to reopen a profile. **Open folder** in the **Saved data** card opens that world's files. Character and world progress are saved automatically. While the server is stopped, **Back up** creates a character snapshot and **Restore** lets you choose one. Restoring a backup first saves a copy of the current characters, then replaces the active character save. The backups are in the world's `backups` folder.

## Updates and World Craft

The tool checks www.mod-ac2.net when it opens; **Check for updates** under its title asks again any time and turns into **Update to …**
when a newer one is published (its server engine and the World Craft in it come with the update). Stop the server
first; the update is checked (size, SHA-256, paths and version) and put in with every replaced file set aside, all put back if a step
fails, then the tool starts again. **World Craft…** in the Saved data card opens the selected world in MOD-AC2 World Craft 1, the 3D
editor that comes with the tool: the first time, register the world's own admin account and password.

## Editing hosting code

Use the app for everyday hosting. If you want to change how hosting works, open `tools/ServerTool` for the app or `server` for the engine in your IDE. Rebuild from the workspace root with Windows PowerShell after editing.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Build-ServerTool.ps1
```

The Windows app and its bundled engine are built in `dist\server-tool`. The tool uses its own world folders and never uses the Kingsland scheduled task.
