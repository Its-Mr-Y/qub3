# Discord in QUB3 v32.4

Choose **Sign in with Discord** in the launcher, or open **Discord** on the official server's sign-in screen. Use **Link account** the first time. If you don't have a pilot, use **Create account** first and sign out.

1. Run `/login` in the QUB3 Discord. Only you see Dockbot's reply.
2. Paste the single-use code in QUB3 within three minutes. A new request replaces your previous code. Never disclose a code, enter a code someone sends you, or give your password to anyone on Discord.
3. When linking, also enter your own Discord username and your existing QUB3 username and password in the game. Confirm **Link account & sign in**. Future sign-ins need just a new code.
4. To disconnect, choose **Discord → Unlink** and enter your QUB3 credentials. This ends prior sessions. Password sign-in remains available.

**Show my sector on Discord** is off by default. Enable this on the sign-in screen to share an activity with the locally running Discord desktop client. The registered application is Dockbot. Activity labels include the game and sector, without pilot names or locations within the sector. This is independent of account linking.

## Service setup

Use a private Linux runtime directory owned by the game service, mode 0700. Set `QUB3_DISCORD_SOCKET` to the same socket path for the game server and Dockbot. Grant the bot access to the socket. Register the guild command `/login` with no arguments. The game server never needs a bot token. During an outage, normal sign-in remains available.

Only the authenticated guild interaction supplies the Discord user ID. The local socket issues a random code, the server holds its digest in memory and the persistent account stores a digest derived from the stable user ID. A link cannot move to a new pilot until the prior owner unlinks. The game checks existing access restrictions and issues its normal HTTP session. The desktop launcher passes only a sign-in screen selection flag. No secrets belong in launch arguments or logs.
