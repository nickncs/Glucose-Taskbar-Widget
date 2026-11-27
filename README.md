A small, dependency-free .NET 8 WPF tray application that places a compact glucose reading overlay on the bottom taskbar area of **every monitor** by connecting to transmitted Juggluco data. 

Also has the ability to broadcast your glucose levels as a Discord Rich Presence, so your friends can check on your glucose levels. If you are like me and struggle with going low this application has made my friends feel less worried when they can check your blood sugar.

Being someone that works at my computer having my glucose level at a quick glance has been great, i really love this app and use it everyday as my main source for my glucose levels.

## Juggluco phone configuration

1. In Juggluco, enable its HTTP/web server and use port **17580** (or the port configured on the phone).
2. Put the Windows PC and phone on the same LAN. Find the phone's LAN IP address, for example `192.168.1.50`.
3. In the widget tray menu, open **Settings**, clear **Use demo data**, and set the server URL to `http://192.168.1.50:17580` (or the actual address/port).
4. If Juggluco or a compatible endpoint requires it, enter the API secret. The app sends it as both `API-SECRET` and `Authorization: Bearer ...`.
5. Allow inbound access to the Juggluco web server port in the phone/PC network firewall as appropriate. Prefer a trusted private LAN; do not expose the phone web server directly to the public internet.

Suggested to use the 'Automaticity find Juggluco if its IP changes' for if you leave hte house and come back and your phone IP changes it should auto-find it again but this can be a problem if there are more then one person in the house that are transmitting Juggluco data.

## Discord Rich Presence setup

Discord requires a numeric Application ID to identify the activity. Creating one is free and does not give this widget access to the Discord account:

1. Visit `https://discord.com/developers/applications`, choose **New Application**, and name it (for example, **Glucose Taskbar**).
2. On **General Information**, copy the **Application ID**. No bot, OAuth secret, redirect URL, or user token is needed.
3. Keep the Discord desktop app running and signed in.
4. In the widget's Settings, paste the ID into **Discord application ID**, tick **Display glucose as Discord Rich Presence**, and save.
5. In Discord, ensure **User Settings → Activity Privacy → Share your detected activities with others** is enabled.

## Placement and settings

The X offset is measured from the right side of each monitor's working area; the Y offset is relative to the taskbar's upper edge (negative moves the widget upward). Widget width is clamped to 110–260 pixels. Polling is clamped to 15–3600 seconds. The code uses `Screen.AllScreens` and rebuilds windows on display-settings changes. Windows with unusual taskbar positions (for example a taskbar moved to the side), auto-hide behavior, or third-party taskbars may require manual offsets and are not automatically detected.
I suggest x offset 240, y offset 0, widget width 154.

## Limitations and safety
if you think readings are not making sense check the Juggluco app and take a manual reading, dont take what the app says as the end all, don't be stupid.

hope this helps.
Nick.
