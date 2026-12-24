# AD Manager Modern

## Switch the language

Open **ADManager.Modern.exe** in the **portable** folder. Select the gear in the title bar. Under **Язык интерфейса**, select **English**, click **Сохранить**, then close and reopen AD Manager. To switch back, choose **Settings → Interface language → Русский → Save** and restart.

After a language change, AD Manager displays a restart reminder. It will not close automatically. Language is a per-user setting. Domain names, directory objects, file paths and custom labels keep their original spelling. Windows dialogs, messages from external services and earlier log entries may remain in their original language.

## Directory and computers

1. Open **Settings → Active Directory** and enter the domain DNS name. Select **Browse tree**. Expand one level at a time and verify the selected path at the top of the tree.
2. Select an OU and one or more object types. Computers include servers. Leave **Exclude nested folders** unchecked to include the entire subtree. Check it to list direct children only, for example to omit Disable accounts under Workstations. Save your changes.
3. **AD status** defaults to **All**. Choose **Enabled** or **Disabled** to filter computers and users. Disabled computers are skipped during automatic checks. Click the OU path or press F4. Select a folder and search depth, then click **Select and load** to remember the location and reload the list. Esc cancels the change. Toggle object types in the main window for a temporary selection. Press **F5** to load records. **Ctrl+F5** bypasses the PC cache. **Ctrl+F** focuses search.
4. Select a row to see its details. A missing ICMP reply does not prove that the PC is powered off. Open **Details and diagnostics** to review hardware, software and system information.

To reset settings for the current Windows user, choose **Reset settings** or run ADManager.Modern.exe -reset and confirm. The program backs up settings.xml and preserves logs, databases and favorites. Restart after using the settings dialog.

## Network and printers

Select **Find devices**, choose an adapter and confirm the subnet and address count. This works without an AD list. Windows checks local ARP neighbors on the selected private Ethernet or Wi-Fi IPv4 subnet (/16 through /30). Filters do not limit this operation. Large subnets can take a long time. **Stop** waits for outstanding requests and preserves the existing list.

**Unknown** includes unrecognized addresses, MAC mismatches and shared MAC addresses. **IP only** is an unverified match. Devices behind routers, isolated clients and powered-off devices may be missing. Proxy ARP can return the same MAC for multiple addresses. Wake-on-LAN is disabled for these shared entries in the results. Use **Back to list** to restore the previous inventory.

- **From ADManager** uses known IPv4 addresses from the current session and the open Printers window for the selected unit. You can also import the [example CSV](Tests/network-example.csv).
- The IPv4 range field filters loaded records. Try `192.0.2.1-192.0.2.40, 198.51.100.0/24`. Clear the field to see all addresses.
- **Save snapshot** stores the complete list in `%LOCALAPPDATA%\ADManager.Modern\Network`. **Export CSV** saves the visible rows. To compare two snapshots, open the newer one, select the older one in History and click **Compare**.
- **Wake-on-LAN** requires a verified adapter MAC and a matching local subnet. Check the target before confirming. Sending the packet does not verify startup.
- Open **Printers** to view printer records, queues and cartridge stock. Switching languages preserves the inventory balance.

## Other tools

**AIS monitor** checks client versions. **Favorites** keeps separate domain identities. **File transfer** shows local and remote folders side by side. **FixBuilder** validates the selected fixes before building an installer. Administrative operations use your current Windows permissions.
