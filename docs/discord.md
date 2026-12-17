# Discord sign-in for QUB3

1. Choose **Sign in with Discord** on the launcher or **Discord** on the game sign-in screen. The game opens Discord’s consent page in the system browser. Check the address is on discord.com and the selected account is yours. The Discord application is named **Dockbot**.
2. Authorize access to your Discord identity. The browser returns to a temporary page on this computer. Switch back to QUB3.
3. The first time, check the verified Discord handle and enter your existing QUB3 username and password **only in the game**. Confirm **Link account & sign in**. If you need a pilot, create one first, then sign out. After linking, Discord approval signs you in directly. A previous link made with Dockbot still works.
4. To disconnect, select **Discord → Unlink** and enter your QUB3 credentials. This ends other sessions. Password sign-in remains available.

If the browser closes without approval, choose **Cancel** in QUB3 and retry. Cancellation clears the pending approval and entered credentials. The recovery message offers another Discord attempt or normal QUB3 password sign-in. On retry, choose the intended Discord account in the browser; when first linking, enter the QUB3 username for the pilot you actually want. The consent request expires after three minutes. Linking has its own three-minute window after approval. Only one QUB3 sign-in can listen for the browser callback at a time. Custom servers cannot use this flow.

**Show my sector on Discord** is independent and off by default. Turn it on to share your sector through the local Discord desktop client. The dedicated QUB3 activity application displays **Playing QUB3**, with a readable sector label (including Gravity Test Range). This is separate from Dockbot’s sign-in application. Activity excludes pilot names, ship/loadout details and coordinates. Nothing is shared before an accepted game sign-in, after disconnection, or in batch mode; disabling sharing clears the activity. Discord not running must never block play. The handoff’s `qub3_logo` artwork was not present in the public activity-app asset listing during verification, so the client does not send an unverified asset key.

## Configuration and security

For application `1582573579428434043`, register exactly `http://127.0.0.1:43821/discord/callback` in Discord’s OAuth2 Redirects. The game uses the [authorization code flow with S256 PKCE](https://docs.discord.com/developers/topics/oauth2) and only the `identify` scope. No application secret, bot token, Discord password or manual code is needed by the client.

- The launcher passes only the official game server and a sign-in screen flag. The Unity process opens a short-lived listener bound to IPv4 loopback before opening Discord. The listener checks the path, host and random state. Failure, cancellation and timeout close it.
- The server holds the verifier. An independent private game ticket is required alongside the matching state and authorization code. Only the server exchanges the code and reads the current Discord user. Provider tokens stay transient. Refused exchanges never start a session.
- A single-use approval is bound to either login or link. The first link requires fresh account credentials. The stored Discord key uses the same stable-ID digest as earlier releases. Duplicate links, disabled accounts and invalid tester access are rejected. The normal authenticated game cookie is verified before starting the game connection.
- The old guild `/login` command and private `QUB3_DISCORD_SOCKET` path remain for older clients during rollout. Keep the runtime directory owned by the game service with mode 0700 and the socket at 0600. The direct path has no socket or gateway dependency.

## Verification

Run `node --test tests/discord-login.test.cjs` and `dotnet run --project tests/DiscordOAuthChecks/DiscordOAuthChecks.csproj`. These use test identities and fake provider responses. The .NET check uses the real local callback port. For acceptance, verify cancellation, linking an existing test pilot, fresh Discord sign-in, unlinking and normal password sign-in on a released official client. Never record authorization URLs, codes, tickets, cookies, passwords or tokens in reports.
