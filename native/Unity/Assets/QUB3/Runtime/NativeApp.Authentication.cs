using System;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using Qub3.Native.ProposedTargetAdapter;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    public sealed partial class NativeApp
    {
        // Remember-me credentials live only in the OS secure store (Core/NativeSecureSignIn.cs).
        readonly NativeSecureSignIn secureSignIn = NativeSecureSignIn.CreateDefault();

        async Task Authenticate(bool create)
        {
            if (busy || !serverChosen) return;
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var chosen)
                || !ServerEndpoint.Allowed(chosen))
            {
                serverChosen = false;
                accounts.Message = ServerEndpoint.Requirement;
                return;
            }
            var pending = accounts.TakePending();
            if (pending == NativeAccountUI.PendingAction.Forget)
            {
                accounts.RememberedUser = "";
                accounts.Message = secureSignIn.Forget(chosen)
                    ? "Remembered sign-in forgotten."
                    : "Secure storage could not confirm the remembered sign-in was removed.";
                return;
            }
            RememberedSignIn remembered = null;
            if (pending == NativeAccountUI.PendingAction.Restore)
            {
                var found = secureSignIn.Lookup(chosen);
                accounts.RememberedUser = found.Kind == RememberedKind.Found ? found.User : "";
                if (found.Kind == RememberedKind.Failed) accounts.Message = found.Message;
                if (found.Kind != RememberedKind.Found) return;
                remembered = found;
            }
            bool rememberNow = remembered == null && accounts.Remember;
            string restoreNote = null;
            busy = true;
            accountNeedsNaming = namingBusy = false;
            error = "";
            string pass = password.Length > 0 ? password : accounts.Password;
            string invite = accounts.Invite;
            string name = accounts.PilotName;
            string login = accounts.User;
            bool discord = !create && accounts.Current == NativeAccountUI.Form.Discord;
            string discordCode = accounts.DiscordCode, discordHandle = accounts.DiscordHandle;
            string discordAction = accounts.DiscordAction;
            if (discord) rememberNow = false;
            password = "";
            accounts.ClearSecrets();
            try
            {
                deathSpectator.Clear(); spectatorSceneSeconds = 0; spectatorPhysicalReleased = false;
                RetireAcceptedEffects(); // no old pilot's cut or blast survives a new sign-in
                nearbyEngines?.RetireAll(); // old account/scope cannot carry a remote voice
                session?.Dispose();
                if (network != null)
                    await network;
                hostFailed = false;
                worldBuilt = false;
                builtWorld = null;
                Loading.Clear();
                loadingGeneration = -1;
                loadingWorldEpoch = builtWorldEpoch = -1;
                loadingMid = null;
                presentationReadyMarked = false;
                NativeSectorMetrics.Active?.BeginSession();
                // Start projected this exact capability set before any smoke/UI setup;
                // Session/Game still validate the complete welcome, never just a number.
                session = new Session(endpoint, requestedFeatureMinor, requestedFeatureMinor == 12);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--native-station-smoke") >= 0
                    || Array.IndexOf(Environment.GetCommandLineArgs(), "--native-collection-smoke") >= 0)
                    session.EnableCorrelationForSmoke();
#endif
                AccountResult result;
                if (remembered != null)
                {
                    try { result = await session.RestoreSession(remembered.Token); }
                    catch (AccountException)
                    {
                        // The server no longer accepts it: delete and show the normal sign-in.
                        secureSignIn.Forget(chosen);
                        accounts.RememberedUser = "";
                        restoreNote = "Your remembered sign-in expired or was refused. Please sign in again.";
                        throw;
                    }
                }
                else if (discord)
                {
                    result = await session.DiscordSignIn(discordAction, discordCode, discordHandle, login, pass);
                    secureSignIn.Forget(chosen);
                    accounts.RememberedUser = "";
                }
                else result = create
                    ? await session.SignUp(login, pass, name, invite)
                    : await session.SignIn(login, pass);
                string rememberNote = null;
                if (rememberNow)
                {
                    if (session.TryExportSessionCookie(out string token, out DateTime expires))
                    {
                        if (secureSignIn.Remember(chosen, result.User, token, expires, out string why))
                            accounts.RememberedUser = result.User;
                        else rememberNote = why;
                    }
                    else rememberNote = "The server issued no reusable session, so the sign-in was not remembered.";
                    token = null;
                }
                accounts.User = result.User;
                user = result.User;
                accounts.Message = result.Carried
                    ? "Your existing tester pilot was carried over."
                    : "";
                if (rememberNote != null) accounts.Message = rememberNote;
                // The verified HTTP account is not enough to claim an unnamed pilot.
                // Wait for the matching accepted WebSocket welcome and pname receipt.
                accountNeedsNaming = !result.Named;

                targetAdapter?.Dispose();
                RetireMenuFleet();
                view.RetireOwnSkillFeedback(); outsideMatchMenu=false;
                if (game != null) { game.OwnSkillActivationFeedback -= OnOwnSkillActivation; game.PilotRenameRefused -= OnPilotRenameRefused; game.MatchResultActionAccepted -= OnMatchResultActionAccepted; }
                game = new Game(session, stationUI.CatalogHash, result.User);
                game.OwnSkillActivationFeedback+=OnOwnSkillActivation;
                view.BindLocalFire(game); // accepted own fire: subscribe before first Pump/Step
                BindFishingPresentation(game);
                game.PilotNameAccepted += OnPilotNameAccepted;
                game.PilotRenameRefused += OnPilotRenameRefused;
                game.MatchResultActionAccepted += OnMatchResultActionAccepted;
                game.AccountRefusalAccepted += OnAccountRefusalAccepted;
                stayInMenuOnNextHubMatch = false;
                pilotError = null; pilotWasFocused = false; pilotEdit = pilotSynced = pilotSent = null;
                hiddenGoalPilot = null; hiddenGoalText = null; devNotesOpen = false; projectsMenuOpen = false;
                sourceNotices = new NativeSourceNoticeBridge(game, () => stationUI != null && stationUI.Open);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                noticeDiagnostics?.Finish();
                noticeDiagnostics = noticeDiagnosticsRequested
                    ? new NativeNoticeDiagnostics(game, sourceNotices,
                        Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")) : null;
                if (noticeDiagnostics != null)
                    game.NoticeIngressAccepted += noticeDiagnostics.Ingress;
#endif
                game.NoticeAccepted += OnNoticeAccepted;
                game.RaceMessageAccepted += OnRaceMessageAccepted;
                game.LeftAccepted += OnLeftAccepted;
                if (nativeTargetingRequested)
                    targetAdapter = new ProposedTargetAdapter(game, g =>
                        ProposedBrowserTargetFacts.TryResolve(g, out var facts, out _) ? facts : null);
                game.WorldLoading += OnWorldLoading;
                game.MatchAccepted += OnMatchAccepted;
                game.OwnRegistrationAccepted += sourceNotices.OwnRegistration;
                game.CombatSoundAccepted += OnCombatSound;
                game.RemoteEventAccepted += OnRemoteEventForSkills;
                game.CombatImpactAccepted += OnCombatImpact;
                game.OwnDeathSpectatorAccepted += OnDeathSpectatorAccepted;
                game.MiningHarvestAccepted += OnMiningHarvestAccepted;
                game.ProjectileBlastAccepted += OnProjectileBlastAccepted;
                game.WorldDownloadStarted += OnDownloadStarted;
                game.WorldDownloadCompleted += OnDownloadCompleted;
                game.WorldChanged += OnWorldChanged;
                network = session.Run();
                menu = false;
                ResetInput();
                metrics.MarkLogin();
            }
            catch (Exception e)
            {
                if (e is AccountException refusal)
                {
                    // An absent account API is a compatibility hint, not a bad password.
                    if (refusal.StatusCode == 404 || refusal.StatusCode == 405 || refusal.StatusCode == 501)
                    {
                        accounts.Field = "";
                        accounts.Message = "This server may not support native sign-in yet. Check the server address or use the browser.";
                    }
                    else if (discord)
                    {
                        accounts.Message = refusal.StatusCode == 410 ? "Code invalid or expired. Request a new /login code."
                            : refusal.StatusCode == 428 ? "Choose Link account and get a new code to connect your pilot first."
                            : refusal.StatusCode == 422 ? "Enter your Discord username, not your nickname. Request a fresh code."
                            : refusal.StatusCode == 409 ? "Already linked to another account. Unlink it first."
                            : refusal.StatusCode == 429 ? "Too many attempts. Please wait and try again."
                            : refusal.StatusCode == 403 ? "Account access is disabled."
                            : "Check your QUB3 credentials and try again with a fresh code.";
                    }
                    else accounts.Present(refusal);
                }
                else
                {
                    accounts.Message = "Account connection could not be completed. Check the server and try again.";
                    accounts.Field = "";
                }
                if (restoreNote != null) accounts.Message = restoreNote;
                error = accounts.Message;
                session?.Dispose();
                session = null;
                accountNeedsNaming = namingBusy = false;
                if (game != null) { game.PilotNameAccepted -= OnPilotNameAccepted; game.PilotRenameRefused -= OnPilotRenameRefused; game.MatchResultActionAccepted -= OnMatchResultActionAccepted; game.AccountRefusalAccepted -= OnAccountRefusalAccepted; }
                if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
                if (game != null) { game.RemoteEventAccepted -= OnRemoteEventForSkills; game.CombatSoundAccepted -= OnCombatSound; game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
                sourceNotices?.Retire();
                sourceNotices = null;
                targetAdapter?.Dispose();
                targetAdapter = null;
                if (game != null)
                {
                    game.CombatImpactAccepted -= OnCombatImpact;
                game.OwnDeathSpectatorAccepted -= OnDeathSpectatorAccepted;
                    game.MiningHarvestAccepted -= OnMiningHarvestAccepted;
                    game.ProjectileBlastAccepted -= OnProjectileBlastAccepted;
                }
                game = null;
                combatSfx?.ResetVoices();
            }
            finally
            {
                pass = invite = null;
                busy = false;
            }
        }

        async void SignOut()
        {
            if (busy)
                return;
            string preservedRefusal = game != null && game.RefusalProblem != AccountServerProblem.None
                ? accounts.Message : null;
            view?.RetireOwnSkillFeedback(); outsideMatchMenu=false;
            RetireAcceptedEffects();
            deathSpectator.Clear(); spectatorPhysicalReleased = false;
            humanBoards.Close();
            nearbyEngines?.RetireAll();
            feedback.Forget(); // browser logout replaces the page: never carry draft into another account
            flightManifest.Clear(); // never retain a prior pilot's receipt/manifest on sign-out
            RetireMenuFleet();
            stayInMenuOnNextHubMatch = false; menu = false; pilotError = null; pilotWasFocused = false;
            pilotEdit = pilotSynced = pilotSent = null; hiddenGoalPilot = null; hiddenGoalText = null;
            devNotesOpen = false; projectsMenuOpen = false; ResetLeaveArm();
            bool forgetFailed = false;
            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var signedOutRoot))
                forgetFailed = !secureSignIn.Forget(signedOutRoot);
            accounts.RememberedUser = "";
            accounts.Remember = false;
            busy = true;
            accounts.ClearSecrets();
            bool canLogout = session != null && game != null;
            bool logoutFailed = false;
            // Hide the game before awaiting HTTP: no flight controls during sign-out.
            hapticOutput?.Stop();
            game?.Haptics.DropPending();
            if (game != null) { game.CombatSoundAccepted -= OnCombatSound; game.RemoteEventAccepted -= OnRemoteEventForSkills; }
            if (game != null && sourceNotices != null) game.OwnRegistrationAccepted -= sourceNotices.OwnRegistration;
            if (game != null) { game.NoticeAccepted -= OnNoticeAccepted; game.RaceMessageAccepted -= OnRaceMessageAccepted; game.LeftAccepted -= OnLeftAccepted; }
            sourceNotices?.Retire();
            sourceNotices = null;
            if (game != null)
            {
                game.CombatImpactAccepted -= OnCombatImpact;
                game.OwnDeathSpectatorAccepted -= OnDeathSpectatorAccepted;
                game.MiningHarvestAccepted -= OnMiningHarvestAccepted;
                game.ProjectileBlastAccepted -= OnProjectileBlastAccepted;
            }
            socialPanel?.Retire();
            if (game != null) { game.PilotNameAccepted -= OnPilotNameAccepted; game.PilotRenameRefused -= OnPilotRenameRefused; game.MatchResultActionAccepted -= OnMatchResultActionAccepted; game.AccountRefusalAccepted -= OnAccountRefusalAccepted; }
            game = null;
            combatSfx?.ResetVoices();
            UnbindFishingPresentation();
            view.Clear();
            sound.SetFlight(0, false);
            ResetInput();
            riskPanel?.Reset();
            stationUI?.Close();
            try
            {
                if (canLogout)
                    await session.SignOut();
                else
                    session?.Dispose();
            }
            catch (Exception)
            {
                logoutFailed = true;
                session?.Dispose();
            }
            if (network != null)
            {
                try
                {
                    await network;
                }
                catch (Exception)
                { /* Transport is already stopped; never strand the form. */
                }
            }
            network = null;
            session = null;
            targetAdapter?.Dispose();
            targetAdapter = null;
            game = null;
            view.Clear();
            Loading.Clear();
            loadingGeneration = -1;
            loadingMid = null;
            presentationReadyMarked = false;
            builtWorld = null;
            worldBuilt = hostFailed = false;
            sound.SetFlight(0, false);
            password = "";
            accountNeedsNaming = namingBusy = false;
            accounts.ClearSecrets();
            accounts.Switch(NativeAccountUI.Form.SignIn);
            if (!string.IsNullOrEmpty(preservedRefusal) && !logoutFailed)
                accounts.Message = preservedRefusal;
            if (logoutFailed)
                accounts.Message =
                    "Server sign-out could not be confirmed. Local session closed; another session may remain active.";
            if (forgetFailed)
                accounts.Message += " Secure storage could not confirm the remembered sign-in was removed.";
            ResetInput();
            engineOff = gearDown = false;
            busy = false;
        }
    }
}
