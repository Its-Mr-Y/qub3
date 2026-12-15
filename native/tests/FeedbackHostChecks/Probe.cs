using System;

// The second source is extracted byte-for-byte from installed NativeApp.Update. These
// disposable stubs replace Unity devices; NONE of these methods is an authority/server.
public partial class FeedbackProbe
{
    public bool menu = true, settingsAtFrameStart, servicesAtFrameStart, riskInput;
    public bool hostFailed, focused = true, appPaused, busy;
    public bool overlayOpen, socialOpen;
    public int leakedActions, clearedSkills, resets, suspended, muted;
    public FakeFeedback feedback = new FakeFeedback();
    public FakeSalvage salvageView = new FakeSalvage();
    public FakeSocial socialPanel = new FakeSocial();
    public FakeGame game = new FakeGame();
    public FakeInput flightInput = new FakeInput();
    public FakeAdapter targetAdapter = new FakeAdapter();
    public FakeSound sound = new FakeSound();
    public FakeSession session = new FakeSession { Connected = true };
    public FakeKeyboard k = new FakeKeyboard();
    public FakePad pad = new FakePad();
    public FakeMenuPad MenuPad = new FakeMenuPad();
    public bool InvalidateOnMenuClose;
    public void ResetInput() { resets++; }
    public void Tick()
    {
        // BEGIN extracted actual NativeApp feedback gate (separate generated file)
        ExtractedFeedbackGate();
    }
    partial void ExtractedFeedbackGate();
    public void ObserveFallthrough()
    {
        // The actions are intentionally hostile: if the source return/guard goes missing,
        // every flight/menu/freecam/fire lane becomes reachable and the test MUST fail.
        leakedActions += 5;
    }
    public void CheckNeutral() => Check(resets > 0 && game.SkillEdges.ClearCount > 0 &&
        targetAdapter.SuspendCount > 0 && sound.Mutes > 0 && leakedActions == 0,
        "feedback owner must neutralize before any menu/freecam/fire/flight lane");
    public static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
public class FakeFeedback { public FakeDraft Draft = new FakeDraft(); public int Navigations; public bool LastAvailable; public void Close(){Draft.Open=false;} public void Navigate(FakePad pad,FakeMenuPad move,bool cancel,bool ready,FakeSession session,Func<FakeSession> current,bool available){Navigations++;LastAvailable=available;if(cancel) Close();} }
public class FakeMenuPad { public bool Up, Down, Left, Right; }
public class FakeDraft { public bool Open = true; }
public class FakeSalvage { public bool Open; }
public class FakeSocial { public bool OwnsInput; }
public class FakeGame { public bool Fatal, Playing = true; public string Sector = "hub"; public FakeStation Station = new FakeStation(); public FakeSkills SkillEdges = new FakeSkills(); public FakeMatches Matches = new FakeMatches(); }
public class FakeStation { public object GuideProfile; }
public class FakeMatches { public object Finished; }
public class FakeSkills { public int ClearCount; public void Clear(){ClearCount++;} }
public class FakeInput { public bool PadInputReady = true; public bool PhysicalStartPressed(FakePad pad) => pad.Start; }
public class FakeAdapter { public int SuspendCount; public void Suspend(){SuspendCount++;} }
public class FakeSound { public int Mutes; public void SetFlight(int value,bool active){Mutes++;} }
public class FakeSession { public bool Connected; }
public class FakeKeyboard { public FakeButton escapeKey = new FakeButton(); public FakeButton enterKey = new FakeButton(); public FakeButton upArrowKey = new FakeButton(); public FakeButton downArrowKey = new FakeButton(); }
public class FakeButton { public bool wasPressedThisFrame, isPressed; }
public class FakePad { public bool Start; public FakeButton buttonSouth = new FakeButton(); public FakeButton buttonEast = new FakeButton(); public FakeButton selectButton = new FakeButton(); }
public class Program
{
    static void Main()
    {
        var open = new FeedbackProbe();
        open.k.escapeKey.wasPressedThisFrame = false;
        open.Tick(); open.CheckNeutral();
        FeedbackProbe.Check(open.feedback.Draft.Open && open.feedback.Navigations == 1,
            "form stays open and controller navigation is called");
        var close = new FeedbackProbe(); close.k.escapeKey.wasPressedThisFrame = true;
        close.Tick(); close.CheckNeutral();
        FeedbackProbe.Check(!close.feedback.Draft.Open && close.leakedActions == 0,
            "Escape closes the form without toggling menu/freecam/fire/flight");
        var risk = new FeedbackProbe(); risk.riskInput = true; risk.menu = false;
        risk.Tick(); risk.CheckNeutral();
        FeedbackProbe.Check(!risk.feedback.Draft.Open && risk.feedback.Navigations == 0,
            "risk overlay retires feedback before subsequent UI dispatch");
        var settings = new FeedbackProbe(); settings.settingsAtFrameStart = true;
        settings.Tick(); settings.CheckNeutral();
        FeedbackProbe.Check(!settings.feedback.Draft.Open, "settings overlay retires form");
        var gone = new FeedbackProbe(); gone.session.Connected = false;
        gone.Tick(); gone.CheckNeutral();
        FeedbackProbe.Check(gone.feedback.Navigations == 1 && !gone.feedback.LastAvailable,
            "disconnected form cannot send; still owns flight input");
        var blur = new FeedbackProbe(); blur.focused = false;
        blur.Tick(); blur.CheckNeutral();
        FeedbackProbe.Check(blur.feedback.Draft.Open && !blur.feedback.LastAvailable,
            "unfocused form cannot submit or leak controls");
        var paused = new FeedbackProbe(); paused.appPaused = true;
        paused.Tick(); paused.CheckNeutral();
        FeedbackProbe.Check(!paused.feedback.LastAvailable, "paused form cannot submit");
        var station = new FeedbackProbe(); station.servicesAtFrameStart = true;
        station.Tick(); station.CheckNeutral();
        FeedbackProbe.Check(!station.feedback.Draft.Open, "station overlay retires feedback");
        var social = new FeedbackProbe(); social.socialPanel.OwnsInput = true;
        social.Tick(); social.CheckNeutral();
        FeedbackProbe.Check(!social.feedback.Draft.Open, "social overlay retires feedback");
        var padClose = new FeedbackProbe(); padClose.pad.Start = true;
        padClose.Tick(); padClose.CheckNeutral();
        FeedbackProbe.Check(!padClose.feedback.Draft.Open && padClose.leakedActions == 0,
            "physically admitted pad Start closes without menu toggle");
        var keyboard = new MenuProbe { selected = 2 };
        keyboard.k.enterKey.wasPressedThisFrame = true;
        keyboard.Dispatch(false, true);
        FeedbackProbe.Check(keyboard.opened == 1 && keyboard.resets > 0 && keyboard.selected == 3,
            "keyboard menu down/enter opens feedback through actual host row");
        var padMenu = new MenuProbe { selected = 3 };
        padMenu.pad.buttonSouth.wasPressedThisFrame = true;
        padMenu.Dispatch(false, false);
        FeedbackProbe.Check(padMenu.opened == 1 && padMenu.workshopOpened == 0,
            "pad A opens feedback when no workshop row exists");
        var workshop = new MenuProbe { selected = 3 };
        workshop.firstOuting.Workshop = true;
        workshop.pad.buttonSouth.wasPressedThisFrame = true;
        workshop.Dispatch(false, false);
        FeedbackProbe.Check(workshop.opened == 0 && workshop.workshopOpened == 1,
            "workshop remains at its original row in the expanded menu");
        workshop.selected = 4;
        workshop.Dispatch(false, false);
        FeedbackProbe.Check(workshop.opened == 1, "feedback shifts behind workshop, not on top of it");
        var disconnected = new MenuProbe { selected = 3 };
        disconnected.session.Connected = false;
        disconnected.pad.buttonSouth.wasPressedThisFrame = true;
        disconnected.Dispatch(false, false);
        FeedbackProbe.Check(disconnected.opened == 0 && disconnected.selected == 0,
            "disconnected menu excludes feedback action");
        var passwordMenu = new MenuProbe { selected = 3 };
        passwordMenu.accounts.Current = NativeAccountUI.Form.Password;
        passwordMenu.pad.buttonSouth.wasPressedThisFrame = true;
        passwordMenu.Dispatch(false, false);
        FeedbackProbe.Check(passwordMenu.opened == 0,
            "pad A does not activate menu row while Password form is active");
        var closeByPad = new MenuProbe();
        closeByPad.pad.buttonEast.wasPressedThisFrame = true;
        closeByPad.Dispatch(false, false);
        FeedbackProbe.Check(!closeByPad.menu && closeByPad.resets > 0,
            "pad B closes menu while playing and match unfinished");
        var stayInLobby = new MenuProbe();
        stayInLobby.game.Playing = false;
        stayInLobby.pad.buttonEast.wasPressedThisFrame = true;
        stayInLobby.Dispatch(false, false);
        FeedbackProbe.Check(stayInLobby.menu,
            "pad B does not close menu when not playing");
        Console.WriteLine("FeedbackHostChecks: extracted host gate/menu neutral and selected-row checks PASS");
    }
}
